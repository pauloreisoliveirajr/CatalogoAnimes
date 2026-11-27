using CatalogoAnimes.Web.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CatalogoAnimes.Web.Inventory;

public sealed class InventoryScanner(IDbContextFactory<CatalogDbContext> factory, IOptions<InventoryOptions> options,
    ILogger<InventoryScanner> logger)
{
    private const int BatchSize = 64;

    public async Task ScanAsync(int sourceId, CancellationToken ct = default)
    {
        await using var initialDb = await factory.CreateDbContextAsync(CancellationToken.None);
        var source = await initialDb.Sources.AsNoTracking().SingleOrDefaultAsync(item => item.Id == sourceId);
        if (source is null)
            return;

        var scan = new ScanRun
        {
            SourceId = sourceId, Status = ScanStatus.Running, StartedAt = DateTime.UtcNow,
            Progress = "Verificando a origem"
        };
        initialDb.Scans.Add(scan);
        await initialDb.SaveChangesAsync();

        var extensions = options.Value.Extensions.Where(extension => !string.IsNullOrWhiteSpace(extension))
            .Select(extension => "." + extension.Trim().TrimStart('.')).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var reader = new InventoryReader(source, extensions);
        var seenFolders = new HashSet<string>(StringComparer.Ordinal);
        var queuedAnimes = new HashSet<int>();
        var filesFound = 0;
        var status = ScanStatus.Interrupted;
        string? errorSummary = null;

        try
        {
            foreach (var batch in reader.Read(ct).Chunk(BatchSize))
            {
                ct.ThrowIfCancellationRequested();
                await SaveBatchAsync(source, scan.Id, batch, seenFolders, queuedAnimes, filesFound, ct);
                filesFound += batch.Count(entry => entry.Folder is not null);
            }

            ct.ThrowIfCancellationRequested();
            status = reader.FailureStatus;
            errorSummary = reader.ErrorSummary;
            if (status == ScanStatus.Succeeded)
            {
                await FinishAsync(source.Id, scan.Id, status, errorSummary, ct);
                return;
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            status = ScanStatus.Cancelled;
            errorSummary = reader.ErrorSummary;
        }
        catch (Exception error)
        {
            status = ScanStatus.Interrupted;
            errorSummary = "A leitura foi interrompida. Consulte os logs do servidor para detalhes.";
            logger.LogError(error, "Falha na varredura {ScanId} da origem {SourceId}.", scan.Id, source.Id);
        }

        await FinishAsync(source.Id, scan.Id, status, errorSummary, CancellationToken.None);
    }

    private async Task SaveBatchAsync(Source source, int scanId, InventoryEntry[] batch, HashSet<string> seenFolders,
        HashSet<int> queuedAnimes, int filesFound, CancellationToken ct)
    {
        var matched = batch.Where(entry => entry.Folder is not null).ToArray();
        var reviews = batch.Where(entry => entry.Folder is null).ToArray();
        await using var db = await factory.CreateDbContextAsync(ct);
        var folderKeys = matched.Select(entry => Key(entry.Folder!)).Distinct().ToArray();
        var folders = await db.Folders.Include(folder => folder.Anime)
            .Where(folder => folder.SourceId == source.Id && folderKeys.Contains(folder.PathKey))
            .ToDictionaryAsync(folder => folder.PathKey, ct);
        var unseen = matched.GroupBy(entry => Key(entry.Folder!)).Where(group => !folders.ContainsKey(group.Key))
            .Select(group => (Key: group.Key, Path: group.First().Folder!, Title: TitleRules.ParseTitle(Path.GetFileName(group.First().Folder!))))
            .ToArray();
        var newTitles = unseen.Select(item => TitleRules.Normalize(item.Title.Title)).Distinct().ToArray();
        var similarFolders = (await db.Folders.Where(folder => newTitles.Contains(folder.Anime.NormalizedTitle))
            .Include(folder => folder.Anime).ToListAsync(ct)).ToLookup(folder => folder.Anime.NormalizedTitle);
        var newTitleCounts = unseen.ToLookup(item => TitleRules.Normalize(item.Title.Title));

        foreach (var item in unseen)
        {
            var normalizedTitle = TitleRules.Normalize(item.Title.Title);
            var possibleMatches = similarFolders[normalizedTitle];
            var folder = new AnimeFolder
            {
                SourceId = source.Id, RelativePath = item.Path, PathKey = item.Key,
                NeedsReview = normalizedTitle.Length == 0 || possibleMatches.Any() || newTitleCounts[normalizedTitle].Count() > 1,
                Anime = new Anime
                {
                    Title = item.Title.Title, NormalizedTitle = normalizedTitle, Kind = item.Title.Kind, Year = item.Title.Year
                }
            };
            foreach (var possibleMatch in possibleMatches)
                possibleMatch.NeedsReview = true;
            db.Folders.Add(folder);
            folders.Add(item.Key, folder);
        }

        await UpdateVideosAsync(db, source, scanId, matched, folders, ct);
        await UpdateReviewItemsAsync(db, source, scanId, reviews, ct);

        var needsJobs = folders.Values.Select(folder => folder.Anime).Distinct()
            .Where(anime => !source.IsDemo && !queuedAnimes.Contains(anime.Id)).ToArray();
        db.MetadataJobs.AddRange(needsJobs.Select(anime => new MetadataJob
        {
            Anime = anime, ScanRunId = scanId, Status = MetadataJobStatus.Pending, NextAttemptAt = DateTime.UtcNow
        }));

        var scan = await db.Scans.SingleAsync(item => item.Id == scanId, ct);
        seenFolders.UnionWith(folderKeys);
        scan.FilesFound = filesFound + matched.Length;
        scan.FoldersFound = seenFolders.Count;
        scan.Progress = batch[^1].Path;
        await db.SaveChangesAsync(ct);
        queuedAnimes.UnionWith(needsJobs.Select(anime => anime.Id));

        string Key(string value) => InventoryPaths.Key(value, source.CaseSensitive);
    }

    private static async Task UpdateVideosAsync(CatalogDbContext db, Source source, int scanId, InventoryEntry[] entries,
        Dictionary<string, AnimeFolder> folders, CancellationToken ct)
    {
        var keys = entries.Select(entry => InventoryPaths.Key(entry.Path, source.CaseSensitive)).ToArray();
        var videos = await db.Videos.Where(video => video.SourceId == source.Id && keys.Contains(video.PathKey))
            .ToDictionaryAsync(video => video.PathKey, ct);
        foreach (var entry in entries)
        {
            var key = InventoryPaths.Key(entry.Path, source.CaseSensitive);
            if (!videos.TryGetValue(key, out var video))
            {
                video = new VideoFile { SourceId = source.Id, PathKey = key };
                db.Videos.Add(video);
                videos.Add(key, video);
            }

            var folder = folders[InventoryPaths.Key(entry.Folder!, source.CaseSensitive)];
            folder.RelativePath = entry.Folder!;
            video.Folder = folder;
            video.RelativePath = entry.Path;
            video.SizeBytes = entry.SizeBytes;
            video.ModifiedAt = entry.ModifiedAt;
            video.Season = entry.Season;
            video.Episode = entry.Episode;
            video.IsPresent = true;
            video.LastSeenScanId = scanId;
        }
    }

    private static async Task UpdateReviewItemsAsync(CatalogDbContext db, Source source, int scanId, InventoryEntry[] entries,
        CancellationToken ct)
    {
        var keys = entries.Select(entry => InventoryPaths.Key(entry.Path, source.CaseSensitive)).ToArray();
        var items = await db.ReviewItems.Where(item => item.SourceId == source.Id && keys.Contains(item.PathKey))
            .ToDictionaryAsync(item => item.PathKey, ct);
        foreach (var entry in entries)
        {
            var key = InventoryPaths.Key(entry.Path, source.CaseSensitive);
            if (!items.TryGetValue(key, out var item))
            {
                item = new ReviewItem { SourceId = source.Id, PathKey = key };
                db.ReviewItems.Add(item);
                items.Add(key, item);
            }

            item.RelativePath = entry.Path;
            item.Reason = entry.ReviewReason!;
            item.IsPresent = true;
            item.LastSeenScanId = scanId;
        }
    }

    private async Task FinishAsync(int sourceId, int scanId, ScanStatus status, string? error, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var scan = await db.Scans.Include(item => item.Source).SingleAsync(item => item.Id == scanId, ct);
        var now = DateTime.UtcNow;
        if (status == ScanStatus.Succeeded)
        {
            scan.MissingFiles = await db.Videos.Where(video => video.SourceId == sourceId && video.IsPresent && video.LastSeenScanId != scanId)
                .ExecuteUpdateAsync(update => update.SetProperty(video => video.IsPresent, false), ct);
            await db.ReviewItems.Where(item => item.SourceId == sourceId && item.IsPresent && item.LastSeenScanId != scanId)
                .ExecuteUpdateAsync(update => update.SetProperty(item => item.IsPresent, false), ct);
            scan.Source.LastSuccessfulScanAt = now;
        }

        var sourceStatus = status switch
        {
            ScanStatus.Succeeded => SourceStatus.Available,
            ScanStatus.Unavailable => SourceStatus.Unavailable,
            ScanStatus.PermissionDenied => SourceStatus.PermissionDenied,
            ScanStatus.Partial => SourceStatus.Partial,
            _ => (SourceStatus?)null
        };
        if (sourceStatus.HasValue)
        {
            scan.Source.Status = sourceStatus.Value;
            scan.Source.LastCheckedAt = now;
        }

        scan.Status = status;
        scan.FinishedAt = now;
        scan.Error = error;
        if (status == ScanStatus.Succeeded)
            scan.Progress = "Leitura concluída";

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }
}
