namespace CatalogoAnimes.Web.Metadata;

public sealed class MetadataWorker(MetadataProcessor processor, ILogger<MetadataWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var nextCleanup = DateTime.UtcNow;
        while (!stoppingToken.IsCancellationRequested)
        {
            var delay = TimeSpan.FromSeconds(3);
            try
            {
                if (DateTime.UtcNow >= nextCleanup)
                {
                    await processor.ExpireCacheAsync(stoppingToken);
                    nextCleanup = DateTime.UtcNow.AddHours(1);
                }
                if (await processor.ProcessNextAsync(stoppingToken))
                    delay = TimeSpan.FromSeconds(2);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Falha no processamento da fila de metadados.");
                delay = TimeSpan.FromSeconds(15);
            }
            await Task.Delay(delay, stoppingToken);
        }
    }
}
