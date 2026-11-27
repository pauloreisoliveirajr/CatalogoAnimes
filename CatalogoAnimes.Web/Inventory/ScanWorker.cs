using CatalogoAnimes.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace CatalogoAnimes.Web.Inventory;

public sealed class ScanWorker(IDbContextFactory<CatalogDbContext> factory, ScanQueue queue, InventoryScanner scanner,
    ILogger<ScanWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await using (var db = await factory.CreateDbContextAsync(stoppingToken))
        {
            var now = DateTime.UtcNow;
            await db.Scans.Where(scan => scan.Status == ScanStatus.Running)
                .ExecuteUpdateAsync(update => update.SetProperty(scan => scan.Status, ScanStatus.Interrupted)
                    .SetProperty(scan => scan.FinishedAt, now)
                    .SetProperty(scan => scan.Error, "O servidor foi desligado antes do fim da leitura."), stoppingToken);
        }

        await foreach (var request in queue.ReadAllAsync(stoppingToken))
        {
            using var execution = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken, request.Cancellation.Token);
            try
            {
                await scanner.ScanAsync(request.SourceId, execution.Token);
            }
            catch (Exception error) when (error is not OperationCanceledException || !execution.IsCancellationRequested)
            {
                logger.LogError(error, "Não foi possível processar a origem {SourceId}.", request.SourceId);
            }
            finally
            {
                queue.Complete(request);
            }
        }
    }
}
