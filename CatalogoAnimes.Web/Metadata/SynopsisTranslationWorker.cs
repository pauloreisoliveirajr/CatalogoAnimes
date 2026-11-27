using System.Text.Json;
using CatalogoAnimes.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace CatalogoAnimes.Web.Metadata;

public sealed class SynopsisTranslationWorker(IDbContextFactory<CatalogDbContext> factory, MyMemoryClient translator,
    MetadataProcessor metadataProcessor, TimeProvider time, ILogger<SynopsisTranslationWorker> logger) : BackgroundService
{
    private long nextServiceRequestTicks;
    public DateTime NextServiceRequestAt => new(Interlocked.Read(ref nextServiceRequestTicks), DateTimeKind.Utc);

    internal static IQueryable<OnlineMetadata> PendingTranslations(CatalogDbContext db, DateTime cutoff) =>
        db.Metadata.Where(item => item.Provider == KitsuClient.ProviderName && item.Synopsis != null &&
            item.NextTranslationAttemptAt != null && item.LastSuccessfulLookupAt >= cutoff);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var delay = TimeSpan.FromSeconds(3);
            try
            {
                if (await TranslateNextAsync(stoppingToken))
                    delay = TimeSpan.FromSeconds(1);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Falha ao processar a fila de tradução de sinopses.");
                delay = TimeSpan.FromSeconds(15);
            }
            await Task.Delay(delay, stoppingToken);
        }
    }

    public async Task<bool> TranslateNextAsync(CancellationToken ct)
    {
        var now = time.GetUtcNow().UtcDateTime;
        if (now < NextServiceRequestAt)
            return false;

        var cutoff = metadataProcessor.CacheCutoff;
        await using var db = await factory.CreateDbContextAsync(ct);
        var metadata = await PendingTranslations(db, cutoff)
            .Where(item => item.NextTranslationAttemptAt <= now)
            .OrderBy(item => item.NextTranslationAttemptAt).ThenBy(item => item.AnimeId).FirstOrDefaultAsync(ct);
        if (metadata is null)
            return false;

        try
        {
            var original = metadata.Synopsis!;
            var segment = await translator.TranslateNextAsync(original, metadata.TranslationOffset, ct);
            metadata.SynopsisPtBr += segment.Text;
            metadata.TranslationOffset = segment.NextOffset;
            metadata.TranslationAttempts = 0;
            if (segment.NextOffset == original.Length)
                metadata.NextTranslationAttemptAt = null;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested &&
            ex is HttpRequestException or JsonException or OperationCanceledException)
        {
            metadata.TranslationAttempts++;
            var delay = TimeSpan.FromSeconds(Math.Min(3600, 30 * Math.Pow(2, Math.Min(metadata.TranslationAttempts - 1, 7))));
            if (ex is TranslationRequestException { RetryAfter: { } retryAfter } && retryAfter > delay)
                delay = retryAfter;

            var nextAttempt = time.GetUtcNow().UtcDateTime + delay;
            metadata.NextTranslationAttemptAt = nextAttempt;
            if (ex is TranslationRequestException { RateLimited: true })
            {
                Interlocked.Exchange(ref nextServiceRequestTicks, nextAttempt.Ticks);
                logger.LogInformation("O MyMemory limitou as traduções. Próxima tentativa da fila em {NextAttempt:u}.", nextAttempt);
            }
        }

        // An association or synopsis change invalidates any in-flight translation.
        metadata.Revision++;
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            // The current synopsis can be picked up in the next iteration.
        }
        return true;
    }
}
