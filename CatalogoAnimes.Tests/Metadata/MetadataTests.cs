using System.Net;
using System.Net.Http.Headers;
using System.Text;
using CatalogoAnimes.Web.Data;
using CatalogoAnimes.Web.Metadata;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SkiaSharp;

namespace CatalogoAnimes.Tests.Metadata;

public sealed class MetadataTests : IAsyncLifetime
{
    private const string Result = """
        {"data":[{"id":"51","type":"anime","attributes":{"canonicalTitle":"A Star","titles":{"pt_br":"Uma Estrela","ja_jp":"星"},"subtype":"TV","startDate":"2021-07-17"}}]}
        """;
    private const string Poster = "https://media.kitsu.app/anime/poster_images/51/medium.jpg";
    private const string Cover = "https://media.kitsu.app/anime/cover_images/51/small.jpg";
    private readonly string directory = Path.Combine(Path.GetTempPath(), $"catalog-metadata-{Guid.NewGuid():N}");
    private readonly TestClock clock = new();
    private TestFactory factory = null!;
    private int animeId;

    public async Task InitializeAsync()
    {
        Directory.CreateDirectory(directory);
        factory = new(Path.Combine(directory, "catalog.db"));
        await using var db = factory.CreateDbContext();
        await db.Database.MigrateAsync();
        var anime = new Anime { Title = "[Grupo] Uma Estrela [1080p]", NormalizedTitle = "UMA ESTRELA",
            Kind = AnimeKind.Tv, Year = 2021, ManualDescription = "Descrição escrita por mim." };
        db.MetadataJobs.Add(new MetadataJob { Anime = anime, NextAttemptAt = clock.GetUtcNow().UtcDateTime });
        await db.SaveChangesAsync();
        animeId = anime.Id;
    }

    public Task DisposeAsync()
    {
        Directory.Delete(directory, recursive: true);
        return Task.CompletedTask;
    }

    [Fact]
    public async Task MatchesLocalizedAliasAndUsesConfirmedIdOnRefreshWithoutCredentials()
    {
        using var handler = new Responses(Result, """
            {"data":{"id":"51","type":"anime","attributes":{"slug":"a-star","subtype":"TV","startDate":"2021-07-17",
                "synopsis":"English synopsis","posterImage":{"medium":"https://media.kitsu.app/anime/poster_images/51/medium.jpg"},
                "coverImage":{"small":"https://media.kitsu.app/anime/cover_images/51/small.jpg"}}},
             "included":[{"id":"7","type":"genres","attributes":{"name":"Adventure"}}]}
            """, """
            {"data":{"id":"51","attributes":{"slug":"a-star","subtype":"TV","synopsis":"English synopsis",
                "posterImage":{"medium":"https://external.invalid/poster.jpg"},
                "coverImage":{"small":"https://media.kitsu.app/anime/cover_images/51/small.jpg"}}}}
            """, Details("Updated synopsis"));
        using var http = NewClient(handler);
        using var translations = new Responses(Translation("Sinopse traduzida"));
        using var translationHttp = NewClient(translations);
        var processor = NewProcessor(http);
        Assert.True(await processor.ProcessNextAsync(default));
        Assert.True(await NewTranslationWorker(translationHttp, processor).TranslateNextAsync(default));
        await using (var db = factory.CreateDbContext())
        {
            var metadata = await db.Metadata.SingleAsync();
            Assert.Equal(51, metadata.ExternalId);
            Assert.Equal("Kitsu", metadata.Provider);
            Assert.Equal("en", metadata.Language);
            Assert.Equal("English synopsis", metadata.Synopsis);
            Assert.Equal("Sinopse traduzida", metadata.SynopsisPtBr);
            Assert.Null(metadata.NextTranslationAttemptAt);
            Assert.Equal("Adventure", metadata.Genres);
            Assert.Equal(2021, metadata.Year);
            Assert.Equal(AnimeKind.Tv, metadata.ExternalCategory);
            Assert.Equal("https://kitsu.app/anime/a-star", metadata.SourceUrl);
            Assert.Equal(Poster, metadata.PosterUrl);
            var anime = await db.Animes.SingleAsync();
            Assert.Equal("Descrição escrita por mim.", anime.ManualDescription);
            anime.ManuallyReviewedAt = clock.GetUtcNow().UtcDateTime;
            db.MetadataJobs.Add(new MetadataJob { AnimeId = animeId, NextAttemptAt = clock.GetUtcNow().UtcDateTime });
            await db.SaveChangesAsync();
        }

        Assert.True(await processor.ProcessNextAsync(default));
        await using (var db = factory.CreateDbContext())
        {
            var metadata = await db.Metadata.SingleAsync();
            Assert.Equal("Sinopse traduzida", metadata.SynopsisPtBr);
            Assert.Null(metadata.NextTranslationAttemptAt);
            Assert.Equal(Cover, metadata.PosterUrl);
            db.MetadataJobs.Add(new MetadataJob { AnimeId = animeId, NextAttemptAt = clock.GetUtcNow().UtcDateTime });
            await db.SaveChangesAsync();
        }
        Assert.True(await processor.ProcessNextAsync(default));
        Assert.Equal(4, handler.Paths.Count);
        Assert.Contains("/anime?filter%5Btext%5D=Uma%20Estrela&", handler.Paths[0]);
        Assert.EndsWith("/anime/51?include=genres", handler.Paths[1]);
        Assert.Equal(handler.Paths[1], handler.Paths[2]);
        await using var refreshed = factory.CreateDbContext();
        var changed = await refreshed.Metadata.SingleAsync();
        Assert.Equal(clock.GetUtcNow().UtcDateTime, (await refreshed.Animes.SingleAsync()).ManuallyReviewedAt);
        Assert.Equal("Updated synopsis", changed.Synopsis);
        Assert.Null(changed.SynopsisPtBr);
        Assert.Null(changed.PosterUrl);
        Assert.Equal(clock.GetUtcNow().UtcDateTime, changed.NextTranslationAttemptAt);
        Assert.Equal(3, await refreshed.MetadataJobs.CountAsync(job => job.Status == MetadataJobStatus.Completed));
    }

    [Fact]
    public async Task SavesAmbiguousCandidatesForReview()
    {
        using var handler = new Responses("""
            {"data":[{"id":"51","attributes":{"canonicalTitle":"Uma Estrela","subtype":"TV","startDate":"2021-01-01"}},
                     {"id":"52","attributes":{"canonicalTitle":"Uma Estrela","subtype":"TV","startDate":"2021-04-01"}}]}
            """);
        using var http = NewClient(handler);
        Assert.True(await NewProcessor(http).ProcessNextAsync(default));
        await using var db = factory.CreateDbContext();
        Assert.Equal(2, await db.MetadataCandidates.CountAsync());
        var metadata = await db.Metadata.SingleAsync();
        Assert.Null(metadata.ExternalId);
        Assert.Equal(MetadataStatus.NeedsReview, metadata.Status);
    }

    [Fact]
    public async Task StoresNoSynopsisStatusWhenBothDescriptionFieldsAreBlank()
    {
        using var handler = new Responses(Result, """
            {"data":{"id":"51","attributes":{"slug":"a-star","subtype":"TV","synopsis":"","description":" "}}}
            """);
        using var http = NewClient(handler);
        Assert.True(await NewProcessor(http).ProcessNextAsync(default));
        await using var db = factory.CreateDbContext();
        var metadata = await db.Metadata.SingleAsync();
        Assert.Null(metadata.Synopsis);
        Assert.Null(metadata.Language);
        Assert.Equal(MetadataStatus.NoSynopsis, metadata.Status);
    }

    [Fact]
    public async Task PersistsRetryAfterAndKeepsLastValidSynopsis()
    {
        await using (var db = factory.CreateDbContext())
        {
            db.Metadata.Add(new OnlineMetadata { AnimeId = animeId, ExternalId = 51, ExternalCategory = AnimeKind.Tv,
                Synopsis = "Sinopse disponível", PosterUrl = Poster, Status = MetadataStatus.Matched,
                LastSuccessfulLookupAt = clock.GetUtcNow().UtcDateTime });
            await db.SaveChangesAsync();
        }
        using var handler = new Responses(new HttpResponseMessage(HttpStatusCode.TooManyRequests)
        {
            Headers = { RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromMinutes(4)) }
        }, Details("Sinopse recuperada"));
        using var http = NewClient(handler);

        Assert.True(await NewProcessor(http).ProcessNextAsync(default));
        await using (var db = factory.CreateDbContext())
        {
            var job = await db.MetadataJobs.SingleAsync();
            Assert.Equal(clock.GetUtcNow().UtcDateTime.AddMinutes(4), job.NextAttemptAt);
            Assert.Equal(1, job.Attempts);
            var metadata = await db.Metadata.SingleAsync();
            Assert.Equal("Sinopse disponível", metadata.Synopsis);
            Assert.Equal(Poster, metadata.PosterUrl);
        }
        Assert.False(await NewProcessor(http).ProcessNextAsync(default));
        clock.Now = clock.Now.AddMinutes(4);
        Assert.True(await NewProcessor(http).ProcessNextAsync(default));
        await using var refreshed = factory.CreateDbContext();
        Assert.Equal("Sinopse recuperada", (await refreshed.Metadata.SingleAsync()).Synopsis);
    }

    [Fact]
    public async Task RestoresInventoryManualCorrectionsAndPendingQueueFromSqliteBackup()
    {
        await using var writer = factory.CreateDbContext();
        await writer.Database.OpenConnectionAsync();
        await writer.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;");
        var origin = new Source { Name = "Disco de teste", RootPath = Path.Combine(directory, "origem") };
        writer.Folders.Add(new AnimeFolder { Source = origin, AnimeId = animeId, RelativePath = "Pasta", PathKey = "PASTA" });
        writer.Metadata.Add(new OnlineMetadata { AnimeId = animeId, ExternalId = 51, ExternalCategory = AnimeKind.Tv });
        await writer.SaveChangesAsync();
        var restorePath = Path.Combine(directory, "restaurado.db");

        SqliteBackup.Create(Path.Combine(directory, "catalog.db"), restorePath);

        await using var restored = new TestFactory(restorePath).CreateDbContext();
        await restored.Database.MigrateAsync();
        Assert.Equal("Disco de teste", (await restored.Sources.SingleAsync()).Name);
        Assert.Equal(animeId, (await restored.Folders.SingleAsync()).AnimeId);
        Assert.Equal("Descrição escrita por mim.", (await restored.Animes.SingleAsync()).ManualDescription);
        Assert.Equal(51, (await restored.Metadata.SingleAsync()).ExternalId);
        Assert.Equal(MetadataJobStatus.Pending, (await restored.MetadataJobs.SingleAsync()).Status);
    }

    [Fact]
    public async Task MigratesLegacyMetadataAndQueuesExistingTitlesWithoutOverwritingManualData()
    {
        var legacy = new TestFactory(Path.Combine(directory, "legado.db"));
        await using (var db = legacy.CreateDbContext())
        {
            await db.GetService<IMigrator>().MigrateAsync("20261124183519_InitialCatalog");
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO Sources (Id, Name, RootPath, FolderDepth, CaseSensitive, Status, IsDemo)
                    VALUES (1, 'Disco de teste', {Path.Combine(directory, "origem")}, 1, 0, 0, 0),
                        (2, 'Amostra', {Path.Combine(directory, "amostra")}, 1, 0, 0, 1);
                INSERT INTO Animes (Id, Title, NormalizedTitle, Kind, ManualDescription)
                    VALUES (1, 'Título editado', 'TITULO EDITADO', 0, 'Sinopse manual'),
                        (2, 'Título pendente', 'TITULO PENDENTE', 0, NULL),
                        (3, 'Título sintético', 'TITULO SINTETICO', 0, NULL);
                INSERT INTO Folders (SourceId, AnimeId, RelativePath, PathKey, NeedsReview)
                    VALUES (1, 1, 'Primeiro', 'PRIMEIRO', 0), (1, 2, 'Segundo', 'SEGUNDO', 0), (2, 3, 'Amostra', 'AMOSTRA', 0);
                INSERT INTO MetadataCandidates (AnimeId, ExternalId, ExternalCategory, Title, FetchedAt)
                    VALUES (1, 52, 0, 'Candidato antigo', CURRENT_TIMESTAMP);
                INSERT INTO MetadataJobs (AnimeId, Status, Attempts, NextAttemptAt, LastError)
                    VALUES (1, 2, 0, CURRENT_TIMESTAMP, NULL), (2, 0, 3, datetime('now', '+1 day'), 'Erro antigo');
                INSERT INTO Metadata (AnimeId, Provider, ExternalId, ExternalCategory, Synopsis, Status, Revision)
                    VALUES (1, 'TMDB', 51, 2, 'Sinopse antiga', 1, 0);
                """);
        }

        await using var updated = legacy.CreateDbContext();
        await updated.Database.MigrateAsync();
        await updated.Database.MigrateAsync();
        Assert.Empty(await updated.Metadata.ToListAsync());
        Assert.Empty(await updated.MetadataCandidates.ToListAsync());
        var pending = await updated.MetadataJobs.Include(job => job.Anime)
            .Where(job => job.Status == MetadataJobStatus.Pending).OrderBy(job => job.Anime.Title).ToListAsync();
        Assert.Collection(pending,
            job =>
            {
                Assert.Equal("Título editado", job.Anime.Title);
                Assert.Equal("Sinopse manual", job.Anime.ManualDescription);
                Assert.Null(job.Anime.ManuallyReviewedAt);
            },
            job =>
            {
                Assert.Equal("Título pendente", job.Anime.Title);
                Assert.Equal(0, job.Attempts);
                Assert.Null(job.LastError);
                Assert.True(job.NextAttemptAt <= DateTime.UtcNow);
            });
        Assert.Equal(3, await updated.Folders.CountAsync());
    }

    [Fact]
    public async Task BackfillsCurrentKitsuSynopsesWithoutNewKitsuRequests()
    {
        var legacy = new TestFactory(Path.Combine(directory, "kitsu.db"));
        await using (var db = legacy.CreateDbContext())
        {
            await db.GetService<IMigrator>().MigrateAsync("20261124191000_UseKitsuMetadata");
            await db.Database.ExecuteSqlRawAsync("""
                INSERT INTO Animes (Id, Title, NormalizedTitle, Kind) VALUES (1, 'A Star', 'A STAR', 2);
                INSERT INTO Metadata (AnimeId, Provider, ExternalId, ExternalCategory, Synopsis, Language,
                    LastSuccessfulLookupAt, Status, Revision)
                VALUES (1, 'Kitsu', 51, 2, 'English synopsis', 'en', CURRENT_TIMESTAMP, 1, 0);
                """);
        }

        await using var upgraded = legacy.CreateDbContext();
        await upgraded.Database.MigrateAsync();
        var metadata = await upgraded.Metadata.SingleAsync();
        Assert.Equal("English synopsis", metadata.Synopsis);
        Assert.Null(metadata.SynopsisPtBr);
        Assert.NotNull(metadata.NextTranslationAttemptAt);
        Assert.Empty(await upgraded.MetadataJobs.ToListAsync());
    }

    [Fact]
    public async Task SavesAndReplacesManualPhotoAndKeepsItSeparateFromKitsu()
    {
        var posters = new ManualPosterStore(factory);
        using var first = CreatePhoto(SKColors.Turquoise);
        var firstVersion = Assert.IsType<Guid>(await posters.SaveAsync(animeId, first));
        using var second = CreatePhoto(SKColors.OrangeRed);
        var secondVersion = Assert.IsType<Guid>(await posters.SaveAsync(animeId, second));
        Assert.NotEqual(firstVersion, secondVersion);
        Assert.Null(await posters.ReadAsync(animeId, firstVersion, default));

        await posters.RemoveAsync(animeId, firstVersion);
        var contents = Assert.IsType<byte[]>(await posters.ReadAsync(animeId, secondVersion, default));
        using var codec = SKCodec.Create(new MemoryStream(contents));
        Assert.Equal(SKEncodedImageFormat.Webp, codec.EncodedFormat);
        Assert.Equal(1080, codec.Info.Height);
        Assert.Equal(540, codec.Info.Width);

        using var kitsu = new Responses(Result, """
            {"data":{"id":"51","attributes":{"posterImage":{"medium":"https://media.kitsu.app/anime/poster_images/51/medium.jpg"},"slug":"a-star","subtype":"TV"}}}
            """);
        using var http = NewClient(kitsu);
        Assert.True(await NewProcessor(http).ProcessNextAsync(default));
        Assert.Equal(secondVersion, await posters.GetVersionAsync(animeId));
        await posters.RemoveAsync(animeId, secondVersion);
        Assert.Null(await posters.GetVersionAsync(animeId));
        await using var db = factory.CreateDbContext();
        Assert.Equal(Poster, (await db.Metadata.SingleAsync()).PosterUrl);
    }

    [Fact]
    public async Task RejectsInvalidAndOversizePhotosWithoutReplacingTheSavedOne()
    {
        var posters = new ManualPosterStore(factory);
        using var photo = CreatePhoto(SKColors.Purple);
        var version = await posters.SaveAsync(animeId, photo);
        using var invalid = new MemoryStream("<svg xmlns=\"http://www.w3.org/2000/svg\"/>"u8.ToArray());
        await Assert.ThrowsAsync<InvalidDataException>(() => posters.SaveAsync(animeId, invalid));
        using var oversize = new MemoryStream(new byte[ManualPosterStore.UploadLimit + 1]);
        await Assert.ThrowsAsync<InvalidDataException>(() => posters.SaveAsync(animeId, oversize));
        Assert.NotNull(version);
        Assert.Equal(version, await posters.GetVersionAsync(animeId));
    }

    private static MemoryStream CreatePhoto(SKColor color)
    {
        using var bitmap = new SKBitmap(600, 1200);
        bitmap.Erase(color);
        using var image = SKImage.FromBitmap(bitmap);
        using var png = image.Encode(SKEncodedImageFormat.Png, 100);
        return new MemoryStream(png.ToArray());
    }

    [Fact]
    public async Task SchedulesExistingKitsuAssociationsForPostersWithoutDuplicatingPendingJobs()
    {
        var legacy = new TestFactory(Path.Combine(directory, "before-posters.db"));
        await using (var db = legacy.CreateDbContext())
        {
            await db.GetService<IMigrator>().MigrateAsync("20261124192624_TranslateKitsuSynopses");
            await db.Database.ExecuteSqlRawAsync("""
                INSERT INTO Sources (Id, Name, RootPath, FolderDepth, CaseSensitive, Status, IsDemo)
                    VALUES (1, 'Origem', '.', 1, 0, 1, 0);
                INSERT INTO Animes (Id, Title, NormalizedTitle, Kind, ManualDescription)
                    VALUES (1, 'A Star', 'A STAR', 2, 'Manual'), (2, 'Sky', 'SKY', 2, NULL),
                        (3, 'Unknown', 'UNKNOWN', 0, NULL);
                INSERT INTO Folders (SourceId, AnimeId, RelativePath, PathKey, NeedsReview)
                    VALUES (1, 1, 'A Star', 'A STAR', 0), (1, 2, 'Sky', 'SKY', 0), (1, 3, 'Unknown', 'UNKNOWN', 0);
                INSERT INTO Metadata (AnimeId, Provider, ExternalId, ExternalCategory, SynopsisPtBr, Status,
                    Revision, TranslationOffset, TranslationAttempts)
                    VALUES (1, 'Kitsu', 51, 2, 'Traduzida', 1, 0, 0, 0), (2, 'Kitsu', 52, 2, NULL, 1, 0, 0, 0),
                        (3, 'Kitsu', NULL, 0, NULL, 3, 0, 0, 0);
                INSERT INTO MetadataJobs (AnimeId, Status, Attempts, NextAttemptAt)
                    VALUES (1, 2, 0, CURRENT_TIMESTAMP), (2, 0, 0, CURRENT_TIMESTAMP);
                """);
        }

        await using var updated = legacy.CreateDbContext();
        await updated.Database.MigrateAsync();
        await updated.Database.MigrateAsync();
        var pending = await updated.MetadataJobs.Where(job => job.Status == MetadataJobStatus.Pending)
            .OrderBy(job => job.AnimeId).Select(job => job.AnimeId).ToListAsync();
        Assert.Equal([1, 2], pending);
        var metadata = await updated.Metadata.Include(item => item.Anime).SingleAsync(item => item.AnimeId == 1);
        Assert.Equal("Traduzida", metadata.SynopsisPtBr);
        Assert.Equal("Manual", metadata.Anime.ManualDescription);
        Assert.Null(metadata.PosterUrl);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ResumesAtSavedSegmentAfterPublicQuotaIsExhausted(bool useHttpRetryAfter)
    {
        var first = string.Concat(Enumerable.Repeat("A star shines. ", 20)).Trim();
        var second = string.Concat(Enumerable.Repeat("The sky glows. ", 20)).Trim();
        var original = first + "\n\n" + second;
        using var kitsu = new Responses(Result, Details(original));
        using var kitsuHttp = NewClient(kitsu);
        var quotaResponse = new HttpResponseMessage(useHttpRetryAfter ? HttpStatusCode.TooManyRequests : HttpStatusCode.OK)
        {
            Content = new StringContent("""
                {"responseStatus":429,"quotaFinished":null,"responseData":{"translatedText":"MYMEMORY WARNING: quota finished"}}
                """, Encoding.UTF8, "application/json")
        };
        if (useHttpRetryAfter)
            quotaResponse.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromDays(1));
        using var translator = new Responses(Translation("Uma estrela brilha."), quotaResponse, Translation("O céu brilha."));
        using var translationHttp = NewClient(translator);
        var processor = NewProcessor(kitsuHttp);
        Assert.True(await processor.ProcessNextAsync(default));

        using (var worker = NewTranslationWorker(translationHttp, processor))
        {
            Assert.True(await worker.TranslateNextAsync(default));
            Assert.True(await worker.TranslateNextAsync(default));
            Assert.False(await worker.TranslateNextAsync(default));
            Assert.Equal(clock.GetUtcNow().UtcDateTime.AddDays(1), worker.NextServiceRequestAt);
        }

        await using (var db = factory.CreateDbContext())
        {
            var saved = await db.Metadata.SingleAsync();
            Assert.Equal("Uma estrela brilha.", saved.SynopsisPtBr);
            Assert.Equal(first.Length, saved.TranslationOffset);
            Assert.Equal(clock.GetUtcNow().UtcDateTime.AddDays(1), saved.NextTranslationAttemptAt);
            Assert.Equal(original, saved.Synopsis);
        }
        clock.Now = clock.Now.AddDays(1);
        using var restarted = NewTranslationWorker(translationHttp, processor);
        Assert.True(await restarted.TranslateNextAsync(default));
        await using var completed = factory.CreateDbContext();
        Assert.Equal(translator.Paths[1], translator.Paths[2]);
        Assert.Contains("langpair=en%7Cpt-BR", translator.Paths[2]);
        var result = await completed.Metadata.SingleAsync();
        Assert.Equal("Uma estrela brilha.\n\nO céu brilha.", result.SynopsisPtBr);
        Assert.Null(result.NextTranslationAttemptAt);
        Assert.Equal("Descrição escrita por mim.", (await completed.Animes.SingleAsync()).ManualDescription);
    }

    [Fact]
    public async Task AcceptsNullableQuotaFlagAndSendsOptionalContact()
    {
        using var translator = new Responses("""
            {"responseStatus":200,"quotaFinished":null,"responseData":{"translatedText":"Duas amigas."}}
            """);
        using var http = NewClient(translator);
        var client = new MyMemoryClient(http, Options.Create(new MetadataOptions
        {
            MyMemoryContactEmail = "traducao+catalogo@example.invalid"
        }));

        var result = await client.TranslateNextAsync("Two friends.", 0, default);

        Assert.Equal("Duas amigas.", result.Text);
        Assert.Contains("&de=traducao%2Bcatalogo%40example.invalid", Assert.Single(translator.Paths));
    }

    [Fact]
    public async Task SplitsUtf8TextAtRequestLimitWithoutBreakingUnicode()
    {
        var input = string.Concat(Enumerable.Repeat("🌟", 126));
        using var translator = new Responses(Translation("Parte um"), Translation("Parte dois"));
        using var http = NewClient(translator);
        var client = new MyMemoryClient(http);
        var first = await client.TranslateNextAsync(input, 0, default);
        var second = await client.TranslateNextAsync(input, first.NextOffset, default);

        var requests = translator.Paths.Select(path => Uri.UnescapeDataString(path.Split("&q=")[1])).ToArray();
        Assert.Equal(500, Encoding.UTF8.GetByteCount(requests[0]));
        Assert.Equal(input, string.Concat(requests));
        Assert.Equal(input.Length, second.NextOffset);
        Assert.Equal("Ação, Ficção científica, Cotidiano", KitsuGenres.ToPortuguese("Action, Sci-Fi, Slice of Life"));
    }

    private SynopsisTranslationWorker NewTranslationWorker(HttpClient http, MetadataProcessor processor) =>
        new(factory, new MyMemoryClient(http), processor, clock, NullLogger<SynopsisTranslationWorker>.Instance);

    private static string Translation(string text) => System.Text.Json.JsonSerializer.Serialize(new
    {
        responseStatus = 200, quotaFinished = false, responseData = new { translatedText = text }
    });

    private MetadataProcessor NewProcessor(HttpClient http)
    {
        return new MetadataProcessor(factory, new KitsuClient(http), clock, new TestOptions(new MetadataOptions()));
    }

    private static HttpClient NewClient(HttpMessageHandler handler) => new(handler) { BaseAddress = new Uri("https://kitsu.invalid/api/edge/") };

    private static string Details(string description) => System.Text.Json.JsonSerializer.Serialize(new
    {
        data = new { id = "51", attributes = new { slug = "a-star", subtype = "TV", description } }
    });

    private sealed class TestFactory(string path) : IDbContextFactory<CatalogDbContext>
    {
        public CatalogDbContext CreateDbContext() => new(new DbContextOptionsBuilder<CatalogDbContext>()
            .UseSqlite($"Data Source={path};Pooling=False").Options);
    }

    private sealed class TestClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 11, 24, 15, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class TestOptions(MetadataOptions options) : IOptionsMonitor<MetadataOptions>
    {
        public MetadataOptions CurrentValue => options;
        public MetadataOptions Get(string? name) => options;
        public IDisposable? OnChange(Action<MetadataOptions, string?> listener) => null;
    }

    private sealed class Responses(params object[] payloads) : HttpMessageHandler
    {
        private readonly Queue<object> responses = new(payloads);
        public List<string> Paths { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Null(request.Headers.Authorization);
            Paths.Add(request.RequestUri!.PathAndQuery);
            var result = responses.Dequeue();
            return Task.FromResult(result is HttpResponseMessage response ? response : new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent((string)result, Encoding.UTF8, "application/json")
            });
        }
    }
}
