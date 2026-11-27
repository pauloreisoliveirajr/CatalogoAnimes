using CatalogoAnimes.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace CatalogoAnimes.Web.Inventory;

public sealed record SourceSaveResult(bool Success, int? SourceId, string? Error, string? Warning);
public sealed record SourceProbeResult(SourceStatus Status, string? Error, IReadOnlyList<string> SampleFolders);

public sealed class SourceService(IDbContextFactory<CatalogDbContext> factory, ScanQueue queue)
{
    public async Task<SourceSaveResult> SaveAsync(int? sourceId, string name, string rootPath, int folderDepth,
        bool caseSensitive, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(name))
            return Failed("Informe um nome para a origem.");
        if (folderDepth is < 1 or > 12)
            return Failed("Informe uma profundidade entre 1 e 12.");

        try
        {
            rootPath = InventoryPaths.GetFullRoot(rootPath);
        }
        catch (Exception error) when (error is ArgumentException or NotSupportedException or IOException)
        {
            return Failed(error.Message);
        }

        if (sourceId.HasValue && !queue.TryBeginSourceEdit(sourceId.Value))
            return Failed("Aguarde a varredura ou a edição em andamento antes de salvar a origem.");

        try
        {
            await using var db = await factory.CreateDbContextAsync(ct);
            var existing = await db.Sources.OrderBy(source => source.Id).ToListAsync(ct);
            var source = sourceId.HasValue ? existing.SingleOrDefault(item => item.Id == sourceId) : new Source();
            if (source is null)
                return Failed("Origem não encontrada.");

            if (source.Id != 0 && source.CaseSensitive != caseSensitive &&
                (await db.Folders.AnyAsync(folder => folder.SourceId == source.Id, ct) ||
                 await db.ReviewItems.AnyAsync(item => item.SourceId == source.Id, ct)))
            {
                return Failed("A distinção entre maiúsculas e minúsculas já foi usada no inventário desta origem.");
            }

            var overlaps = existing.Where(item => item.Id != source.Id && InventoryPaths.Overlap(
                rootPath, item.RootPath, caseSensitive && item.CaseSensitive)).Select(item => item.Name).ToArray();

            if (source.RootPath != rootPath || source.FolderDepth != folderDepth)
            {
                source.Status = SourceStatus.Unknown;
                source.LastCheckedAt = null;
            }
            if (source.RootPath != rootPath)
                source.IsDemo = false;

            source.Name = name.Trim();
            source.RootPath = rootPath;
            source.FolderDepth = folderDepth;
            source.CaseSensitive = caseSensitive;
            if (!sourceId.HasValue)
                db.Sources.Add(source);
            await db.SaveChangesAsync(ct);

            var warning = overlaps.Length == 0 ? null : $"A raiz se sobrepõe a {string.Join(", ", overlaps)}.";
            return new SourceSaveResult(true, source.Id, null, warning);
        }
        finally
        {
            if (sourceId.HasValue)
                queue.EndSourceEdit(sourceId.Value);
        }
    }

    public Task<SourceProbeResult> TestAsync(string rootPath, int folderDepth, CancellationToken ct = default) =>
        Task.Run(() => Probe(rootPath, folderDepth, ct), ct);

    public async Task<SourceProbeResult> TestSourceAsync(int sourceId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var source = await db.Sources.AsNoTracking().SingleOrDefaultAsync(item => item.Id == sourceId, ct);
        if (source is null)
            return new SourceProbeResult(SourceStatus.Unknown, "Origem não encontrada.", []);

        var result = await TestAsync(source.RootPath, source.FolderDepth, ct);
        if (queue.TryBeginSourceEdit(sourceId))
        {
            try
            {
                var checkedAt = DateTime.UtcNow;
                var status = source.Status == SourceStatus.Partial && result.Status == SourceStatus.Available
                    ? SourceStatus.Partial
                    : result.Status;
                await db.Sources.Where(item => item.Id == sourceId && item.RootPath == source.RootPath &&
                    item.FolderDepth == source.FolderDepth && item.LastCheckedAt == source.LastCheckedAt)
                    .ExecuteUpdateAsync(update => update.SetProperty(item => item.Status, status)
                        .SetProperty(item => item.LastCheckedAt, checkedAt), ct);
            }
            finally
            {
                queue.EndSourceEdit(sourceId);
            }
        }

        return result;
    }

    private static SourceProbeResult Probe(string rootPath, int folderDepth, CancellationToken ct)
    {
        var samples = new List<string>();
        var rootListed = false;
        try
        {
            if (folderDepth is < 1 or > 12)
                throw new ArgumentOutOfRangeException(nameof(folderDepth), "Informe uma profundidade entre 1 e 12.");

            var root = InventoryPaths.GetRoot(rootPath);
            Read(root, 0);
            return new SourceProbeResult(SourceStatus.Available, null, samples);

            void Read(DirectoryInfo directory, int depth)
            {
                foreach (var entry in directory.EnumerateFileSystemInfos())
                {
                    ct.ThrowIfCancellationRequested();
                    rootListed = true;
                    if (samples.Count >= 8)
                        return;
                    if (!InventoryPaths.IsTraversableDirectory(entry))
                        continue;
                    if (depth + 1 == folderDepth)
                        samples.Add(Path.GetRelativePath(root.FullName, entry.FullName));
                    else
                        Read((DirectoryInfo)entry, depth + 1);
                }
            }
        }
        catch (Exception error) when (InventoryPaths.IsReadError(error) || error is ArgumentException)
        {
            return new SourceProbeResult(rootListed ? SourceStatus.Partial : InventoryPaths.GetSourceFailure(error),
                error.Message, samples);
        }
    }

    private static SourceSaveResult Failed(string error) => new(false, null, error, null);
}
