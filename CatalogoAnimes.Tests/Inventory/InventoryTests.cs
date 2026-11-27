using CatalogoAnimes.Web.Data;
using CatalogoAnimes.Web.Inventory;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace CatalogoAnimes.Tests.Inventory;

public sealed class InventoryTests : IAsyncLifetime
{
    private readonly DirectoryInfo sandbox = Directory.CreateTempSubdirectory("catalogo-animes-");
    private readonly ScanProbe interceptor = new();
    private IDbContextFactory<CatalogDbContext> factory = null!;
    private InventoryScanner scanner = null!;
    private SourceService origins = null!;

    public async Task InitializeAsync()
    {
        var connection = new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(sandbox.FullName, "catalogo.db"), Pooling = false, ForeignKeys = true
        }.ToString();
        factory = new ContextFactory(new DbContextOptionsBuilder<CatalogDbContext>().UseSqlite(connection)
            .AddInterceptors(interceptor).Options);
        scanner = CreateScanner(new InventoryOptions());
        origins = new SourceService(factory, new ScanQueue());
        await using var db = factory.CreateDbContext();
        await db.Database.MigrateAsync();
    }

    public Task DisposeAsync()
    {
        sandbox.Delete(recursive: true);
        return Task.CompletedTask;
    }

    [Fact]
    public async Task ReadsBothEpisodePatternsAndPreservesUnnumberedFilesAcrossScans()
    {
        var root = CreateRoot("acervo");
        Write(root, "Séries", "[Fansub] Céu [1080p] (2024)", "Temporada 02", "03.mkv");
        Write(root, "Séries", "[Fansub] Céu [1080p] (2024)", "Céu S01E01.mp4");
        Write(root, "Séries", "[Fansub] Céu [1080p] (2024)", "Especial.webm");
        Write(root, "Séries", "[Fansub] Céu [1080p] (2024)", "S01E02-E03.avi");
        Write(root, "Séries", "[Fansub] Céu [1080p] (2024)", "legenda.srt");
        Write(root, "arquivo solto.mkv");
        Directory.CreateDirectory(Path.Combine(root, "Sem organização"));
        var id = await SaveRoot(root, depth: 2);

        await scanner.ScanAsync(id);
        await scanner.ScanAsync(id);

        await using var db = factory.CreateDbContext();
        var videos = await db.Videos.ToListAsync();
        Assert.Equal(4, videos.Count);
        Assert.All(videos, video => Assert.True(video.IsPresent));
        Assert.Equal((2, 3), Episode("03.mkv"));
        Assert.Equal((1, 1), Episode("Céu S01E01.mp4"));
        Assert.Equal((null, null), Episode("Especial.webm"));
        Assert.Equal((null, null), Episode("S01E02-E03.avi"));
        var anime = await db.Animes.SingleAsync();
        Assert.Equal("Céu", anime.Title);
        Assert.Equal("CEU", anime.NormalizedTitle);
        Assert.Equal(2024, anime.Year);
        Assert.Equal(2, await db.ReviewItems.CountAsync(item => item.IsPresent));
        Assert.Equal(2, await db.MetadataJobs.CountAsync(job => job.AnimeId == anime.Id));
        Assert.Equal(2, await db.Scans.CountAsync(scan => scan.Status == ScanStatus.Succeeded && scan.FilesFound == 4));

        (int?, int?) Episode(string name)
        {
            var video = Assert.Single(videos, video => Path.GetFileName(video.RelativePath) == name);
            return (video.Season, video.Episode);
        }
    }

    [Fact]
    public async Task RootChangeRemovalAndReappearanceKeepPathIdentityAndManualEdits()
    {
        var oldRoot = CreateRoot("drive-original");
        var original = Write(oldRoot, "Anime", "S01E01.MKV");
        var source = await SaveRoot(oldRoot);
        await scanner.ScanAsync(source);
        int videoId;
        await using (var db = factory.CreateDbContext())
        {
            videoId = (await db.Videos.SingleAsync()).Id;
            var anime = await db.Animes.SingleAsync();
            anime.Title = "Título corrigido";
            anime.NormalizedTitle = TitleRules.Normalize(anime.Title);
            anime.ManualDescription = "Texto da coleção";
            await db.SaveChangesAsync();
        }

        var movedRoot = Path.Combine(sandbox.FullName, "novo-drive");
        Directory.Move(oldRoot, movedRoot);
        var saved = await origins.SaveAsync(source, "Outra letra", movedRoot, 1, false);
        Assert.True(saved.Success, saved.Error);
        var movedVideo = Path.Combine(movedRoot, Path.GetRelativePath(oldRoot, original));
        File.Delete(movedVideo);
        await scanner.ScanAsync(source);
        await using (var db = factory.CreateDbContext())
        {
            Assert.False((await db.Videos.SingleAsync()).IsPresent);
            Assert.Equal(1, (await db.Scans.OrderByDescending(scan => scan.Id).FirstAsync()).MissingFiles);
        }

        var newName = Write(movedRoot, "Anime", "s01e01.mkv");
        await scanner.ScanAsync(source);
        await using (var db = factory.CreateDbContext())
        {
            var video = await db.Videos.SingleAsync();
            var anime = await db.Animes.SingleAsync();
            Assert.True(video.IsPresent);
            Assert.Equal(videoId, video.Id);
            Assert.Equal(Path.GetRelativePath(movedRoot, newName), video.RelativePath);
            Assert.Equal("Título corrigido", anime.Title);
            Assert.Equal("Texto da coleção", anime.ManualDescription);
        }
    }

    [Fact]
    public async Task DuplicateTitlesStayIndependentUntilAssociatedAndJobsAreDeduplicatedAcrossBatches()
    {
        var one = CreateRoot("primeiro");
        var two = CreateRoot("segundo");
        Write(one, "Mesmo título", "01.mkv");
        Write(one, "Mesmo título [1080p]", "01.mkv");
        Write(two, "Mesmo título", "03.mkv");
        var first = await SaveRoot(one);
        var second = await SaveRoot(two);
        await scanner.ScanAsync(first);
        await scanner.ScanAsync(second);

        int canonicalAnimeId;
        await using (var db = factory.CreateDbContext())
        {
            var folders = await db.Folders.OrderBy(folder => folder.Id).ToListAsync();
            Assert.Equal(3, folders.Select(folder => folder.AnimeId).Distinct().Count());
            Assert.All(folders, folder => Assert.True(folder.NeedsReview));
            canonicalAnimeId = folders[0].AnimeId;
            foreach (var folder in folders)
            {
                folder.AnimeId = canonicalAnimeId;
                folder.NeedsReview = false;
            }
            await db.SaveChangesAsync();
        }

        for (var index = 2; index < 135; index++)
            Write(one, "Mesmo título", $"{index:D3}.mkv");
        await scanner.ScanAsync(first);
        await using (var db = factory.CreateDbContext())
        {
            var folders = await db.Folders.ToListAsync();
            Assert.Equal(3, folders.Count);
            Assert.All(folders, folder =>
            {
                Assert.Equal(canonicalAnimeId, folder.AnimeId);
                Assert.False(folder.NeedsReview);
            });
            var lastScan = await db.Scans.OrderByDescending(scan => scan.Id).FirstAsync();
            var job = await db.MetadataJobs.SingleAsync(job => job.ScanRunId == lastScan.Id);
            Assert.Equal(canonicalAnimeId, job.AnimeId);
            Assert.Equal(135, lastScan.FilesFound);
        }
    }

    [Fact]
    public async Task MissingSourceDoesNotChangeKnownPresence()
    {
        var root = CreateRoot("removivel");
        Write(root, "Anime", "Primeiro.mkv");
        var source = await SaveRoot(root);
        await scanner.ScanAsync(source);
        Directory.Delete(root, recursive: true);

        await scanner.ScanAsync(source);
        await using var db = factory.CreateDbContext();
        var origin = await db.Sources.SingleAsync();
        Assert.True((await db.Videos.SingleAsync()).IsPresent);
        Assert.Equal(SourceStatus.Unavailable, origin.Status);
        Assert.NotNull(origin.LastSuccessfulScanAt);
        Assert.Equal(ScanStatus.Unavailable, (await db.Scans.OrderByDescending(scan => scan.Id).FirstAsync()).Status);
    }

    [Fact]
    public async Task LossOfSubfolderDuringScanKeepsUnvisitedVideosPresent()
    {
        var root = CreateRoot("parcial");
        Write(root, "Pasta A", "antigo.mkv");
        Write(root, "Pasta B", "antigo.mkv");
        var source = await SaveRoot(root);
        await scanner.ScanAsync(source);
        for (var index = 0; index < 70; index++)
        {
            Write(root, "Pasta A", $"{index}.mkv");
            Write(root, "Pasta B", $"{index}.mkv");
        }
        interceptor.AfterBatch = progress =>
        {
            var pending = progress.StartsWith("Pasta A", StringComparison.Ordinal) ? "Pasta B" : "Pasta A";
            Directory.Delete(Path.Combine(root, pending), recursive: true);
        };

        await scanner.ScanAsync(source);
        await using var db = factory.CreateDbContext();
        Assert.Equal(SourceStatus.Partial, (await db.Sources.SingleAsync()).Status);
        Assert.Equal(ScanStatus.Partial, (await db.Scans.OrderByDescending(scan => scan.Id).FirstAsync()).Status);
        Assert.Equal(2, await db.Videos.CountAsync(video => video.IsPresent && video.RelativePath.EndsWith("antigo.mkv")));
    }

    [Fact]
    public async Task CancellationAfterBatchKeepsUnseenFilesAndCommittedMetadataWork()
    {
        var root = CreateRoot("cancelado");
        var old = Write(root, "Anime", "antigo.mkv");
        var source = await SaveRoot(root);
        await scanner.ScanAsync(source);
        File.Delete(old);
        for (var index = 0; index < 100; index++)
            Write(root, "Anime", $"novo-{index}.mkv");
        using var cancellation = new CancellationTokenSource();
        interceptor.AfterBatch = _ => cancellation.Cancel();

        await scanner.ScanAsync(source, cancellation.Token);
        await using var db = factory.CreateDbContext();
        var run = await db.Scans.OrderByDescending(scan => scan.Id).FirstAsync();
        Assert.Equal(ScanStatus.Cancelled, run.Status);
        Assert.Equal(64, run.FilesFound);
        Assert.True((await db.Videos.SingleAsync(video => video.RelativePath.EndsWith("antigo.mkv"))).IsPresent);
        Assert.True(await db.MetadataJobs.AnyAsync(job => job.ScanRunId == run.Id));
    }

    [Fact]
    public async Task OriginProbeWarnsAboutOverlapAndSupportsExtensionConfiguration()
    {
        var root = CreateRoot("teste");
        Write(root, "Grupo", "Anime", "amostra.mov");
        Write(root, "Grupo", "Anime", "ignorar.mp4");
        var source = await SaveRoot(root, depth: 2);
        var nested = await origins.SaveAsync(null, "Outra origem", Path.Combine(root, "Grupo"), 1, false);
        Assert.True(nested.Success);
        Assert.Contains("teste", nested.Warning);
        var probe = await origins.TestSourceAsync(source);
        Assert.Equal(SourceStatus.Available, probe.Status);
        Assert.Equal(Path.Combine("Grupo", "Anime"), Assert.Single(probe.SampleFolders));

        await CreateScanner(new InventoryOptions { Extensions = ["MOV"] }).ScanAsync(source);
        await using var db = factory.CreateDbContext();
        Assert.EndsWith("amostra.mov", (await db.Videos.SingleAsync()).RelativePath);
    }

    [Fact]
    public async Task StartupClosesInterruptedScanWithoutReconcilingUnseenFiles()
    {
        var root = CreateRoot("reinicio");
        var video = Write(root, "Anime", "antigo.mkv");
        var source = await SaveRoot(root);
        await scanner.ScanAsync(source);
        File.Delete(video);
        await using (var db = factory.CreateDbContext())
        {
            db.Scans.Add(new ScanRun { SourceId = source, StartedAt = DateTime.UtcNow, Status = ScanStatus.Running });
            await db.SaveChangesAsync();
        }

        var queue = new ScanQueue();
        using var worker = new ScanWorker(factory, queue, scanner, NullLogger<ScanWorker>.Instance);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await worker.StartAsync(timeout.Token);
        await using var checkDb = factory.CreateDbContext();
        try
        {
            while (await checkDb.Scans.AnyAsync(scan => scan.Status == ScanStatus.Running, timeout.Token))
                await Task.Delay(20, timeout.Token);

            var scan = await checkDb.Scans.OrderByDescending(item => item.Id).FirstAsync(timeout.Token);
            Assert.Equal(ScanStatus.Interrupted, scan.Status);
            Assert.NotNull(scan.FinishedAt);
            Assert.True((await checkDb.Videos.SingleAsync(timeout.Token)).IsPresent);
        }
        finally
        {
            await worker.StopAsync(timeout.Token);
        }
    }

    [Fact]
    public void QueueRejectsAnotherRequestForTheSameSource()
    {
        var queue = new ScanQueue();
        Assert.True(queue.TryEnqueue(1));
        Assert.False(queue.TryEnqueue(1));
        Assert.True(queue.TryEnqueue(2));
        Assert.True(queue.Cancel(1));
        Assert.True(queue.IsQueuedOrRunning(1));
        Assert.False(queue.Cancel(3));
    }

    private InventoryScanner CreateScanner(InventoryOptions options) => new(factory, Options.Create(options),
        NullLogger<InventoryScanner>.Instance);

    private string CreateRoot(string name) => Directory.CreateDirectory(Path.Combine(sandbox.FullName, name)).FullName;

    private static string Write(string root, params string[] parts)
    {
        var path = Path.Combine(root, Path.Combine(parts));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "vídeo sintético");
        return path;
    }

    private async Task<int> SaveRoot(string path, int depth = 1)
    {
        var result = await origins.SaveAsync(null, Path.GetFileName(path), path, depth, false);
        Assert.True(result.Success, result.Error);
        return result.SourceId!.Value;
    }

    private sealed class ContextFactory(DbContextOptions<CatalogDbContext> options) : IDbContextFactory<CatalogDbContext>
    {
        public CatalogDbContext CreateDbContext() => new(options);
    }

    private sealed class ScanProbe : SaveChangesInterceptor
    {
        public Action<string>? AfterBatch { get; set; }

        public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result,
            CancellationToken cancellationToken = default)
        {
            var scan = eventData.Context?.ChangeTracker.Entries<ScanRun>().Select(entry => entry.Entity)
                .SingleOrDefault(scan => scan.Status == ScanStatus.Running && scan.FilesFound > 0);
            if (scan?.Progress is { } progress && AfterBatch is { } act)
            {
                AfterBatch = null;
                act(progress);
            }
            return ValueTask.FromResult(result);
        }
    }
}
