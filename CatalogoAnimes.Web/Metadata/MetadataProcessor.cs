using System.Net;
using System.Text.Json;
using CatalogoAnimes.Web.Data;
using CatalogoAnimes.Web.Inventory;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CatalogoAnimes.Web.Metadata;

public sealed class MetadataProcessor(IDbContextFactory<CatalogDbContext> factory, KitsuClient kitsu,
    TimeProvider time, IOptionsMonitor<MetadataOptions> options)
{
    private DateTime nextProviderRequestAt;

    public async Task<bool> ProcessNextAsync(CancellationToken ct)
    {
        var now = time.GetUtcNow().UtcDateTime;
        if (now < nextProviderRequestAt)
            return false;

        await using var db = await factory.CreateDbContextAsync(ct);
        var job = await db.MetadataJobs.Include(item => item.Anime).ThenInclude(anime => anime.Metadata)
            .Where(item => item.Status != MetadataJobStatus.Completed && item.NextAttemptAt <= now)
            .OrderBy(item => item.NextAttemptAt).ThenBy(item => item.Id).FirstOrDefaultAsync(ct);
        if (job is null)
            return false;

        var anime = job.Anime;
        var metadata = anime.Metadata;
        if (metadata is null)
        {
            metadata = new OnlineMetadata { AnimeId = anime.Id };
            db.Metadata.Add(metadata);
            await db.SaveChangesAsync(ct);
        }

        try
        {
            if (metadata.ExternalId is int linkedId)
            {
                var details = await kitsu.GetDetailsAsync(linkedId, ct);
                SaveDetails(metadata, linkedId, details, now);
            }
            else
            {
                await FindMatchAsync(db, anime, metadata, now, ct);
            }

            job.Status = MetadataJobStatus.Completed;
            job.LastError = null;
            metadata.Error = null;
        }
        catch (KitsuRequestException ex) when (ex.StatusCode == HttpStatusCode.NotFound && metadata.ExternalId is not null)
        {
            job.Status = MetadataJobStatus.Completed;
            job.LastError = metadata.Error = "A associação atual não foi localizada no Kitsu. Revise o resultado.";
            metadata.Status = MetadataStatus.NeedsReview;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested &&
            ex is HttpRequestException or JsonException or OperationCanceledException)
        {
            job.Attempts++;
            var delay = TimeSpan.FromSeconds(Math.Min(3600, 30 * Math.Pow(2, Math.Min(job.Attempts - 1, 7))));
            var failedAt = time.GetUtcNow().UtcDateTime;
            if (ex is KitsuRequestException response)
            {
                if (response.RetryAfter is TimeSpan requested && requested > delay)
                    delay = requested;
                if (response.StatusCode == HttpStatusCode.TooManyRequests || response.RetryAfter is not null)
                    nextProviderRequestAt = failedAt + delay;
            }
            job.NextAttemptAt = failedAt + delay;
            job.Status = MetadataJobStatus.Pending;
            job.LastError = metadata.Error = ex is KitsuRequestException
                ? ex.Message : "Não foi possível consultar o Kitsu.";
            metadata.Status = MetadataStatus.Retrying;
        }

        // A correction made while HTTP was in flight takes precedence over this result.
        metadata.Revision++;
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            // The pending job will run again with the newly saved association.
        }

        return true;
    }

    public DateTime CacheCutoff => time.GetUtcNow().UtcDateTime.AddDays(-Math.Clamp(options.CurrentValue.CacheDays, 1, 180));

    public async Task ExpireCacheAsync(CancellationToken ct)
    {
        var cutoff = CacheCutoff;
        await using var db = await factory.CreateDbContextAsync(ct);
        await db.MetadataCandidates.Where(item => item.FetchedAt < cutoff).ExecuteDeleteAsync(ct);
        await db.Metadata.Where(item => item.LastSuccessfulLookupAt < cutoff &&
            (item.Synopsis != null || item.Genres != null || item.Year != null || item.PosterUrl != null))
            .ExecuteUpdateAsync(update => update
                .SetProperty(item => item.Synopsis, (string?)null)
                .SetProperty(item => item.SynopsisPtBr, (string?)null)
                .SetProperty(item => item.TranslationOffset, 0)
                .SetProperty(item => item.TranslationAttempts, 0)
                .SetProperty(item => item.NextTranslationAttemptAt, (DateTime?)null)
                .SetProperty(item => item.Language, (string?)null)
                .SetProperty(item => item.Genres, (string?)null)
                .SetProperty(item => item.PosterUrl, (string?)null)
                .SetProperty(item => item.Year, (int?)null)
                .SetProperty(item => item.Status, MetadataStatus.Pending)
                .SetProperty(item => item.Revision, item => item.Revision + 1), ct);
    }

    private async Task FindMatchAsync(CatalogDbContext db, Anime anime, OnlineMetadata metadata, DateTime now,
        CancellationToken ct)
    {
        var query = TitleRules.Clean(anime.Title);
        var matches = await kitsu.SearchAsync(query, ct);
        var title = TitleRules.Normalize(query);
        var exact = matches.Where(item => (anime.Year is null || item.Year == anime.Year) &&
            (anime.Kind == AnimeKind.Unknown || item.Kind == anime.Kind) &&
            (TitleRules.Normalize(item.Title) == title ||
             item.Aliases.Any(alias => TitleRules.Normalize(alias) == title))).ToList();

        if (exact.Count == 1)
        {
            var match = exact[0];
            var details = await kitsu.GetDetailsAsync(match.Id, ct);
            await SynchronizeCandidatesAsync(db, anime.Id, [], now, ct);
            SaveDetails(metadata, match.Id, details, now);
            return;
        }

        var review = (exact.Count > 1 ? exact : matches).Take(12).ToList();
        await SynchronizeCandidatesAsync(db, anime.Id, review, now, ct);
        metadata.LastSuccessfulLookupAt = now;
        metadata.Status = review.Count == 0 ? MetadataStatus.NoMatch : MetadataStatus.NeedsReview;
    }

    private static async Task SynchronizeCandidatesAsync(CatalogDbContext db, int animeId,
        IReadOnlyList<KitsuMatch> matches, DateTime now, CancellationToken ct)
    {
        var existing = await db.MetadataCandidates.Where(candidate => candidate.AnimeId == animeId).ToListAsync(ct);
        foreach (var match in matches.DistinctBy(item => (item.Id, item.Kind)))
        {
            var candidate = existing.Find(item => item.ExternalId == match.Id && item.ExternalCategory == match.Kind);
            if (candidate is null)
            {
                candidate = new MetadataCandidate { AnimeId = animeId, ExternalId = match.Id, ExternalCategory = match.Kind };
                db.MetadataCandidates.Add(candidate);
            }
            else
            {
                existing.Remove(candidate);
            }
            candidate.Title = match.Title;
            candidate.OriginalTitle = match.OriginalTitle;
            candidate.Year = match.Year;
            candidate.FetchedAt = now;
        }
        db.MetadataCandidates.RemoveRange(existing);
    }

    private static void SaveDetails(OnlineMetadata metadata, int id, KitsuDetails details, DateTime now)
    {
        if (metadata.ExternalId != id || metadata.Synopsis != details.Synopsis)
        {
            metadata.SynopsisPtBr = null;
            metadata.TranslationOffset = 0;
            metadata.TranslationAttempts = 0;
            metadata.NextTranslationAttemptAt = details.Synopsis is null ? null : now;
        }
        metadata.ExternalId = id;
        metadata.ExternalCategory = details.Kind;
        metadata.SourceUrl = details.Url;
        metadata.PosterUrl = details.PosterUrl;
        metadata.Synopsis = details.Synopsis;
        metadata.Language = details.Language;
        metadata.Genres = details.Genres;
        metadata.Year = details.Year;
        metadata.LastSuccessfulLookupAt = now;
        metadata.Status = details.Synopsis is null ? MetadataStatus.NoSynopsis : MetadataStatus.Matched;
    }
}
