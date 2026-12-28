using CatalogoAnimes.Web.Data;
using CatalogoAnimes.Web.Inventory;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace CatalogoAnimes.Tests.Inventory;

public sealed class CatalogOrganizationTests
{
    [Fact]
    public async Task CatalogFiltersCombineAndRespectReviewAndMetadataPrecedence()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new CatalogDbContext(new DbContextOptionsBuilder<CatalogDbContext>().UseSqlite(connection).Options);
        await db.Database.MigrateAsync();
        var cutoff = new DateTime(2026, 1, 1);
        var matching = Title("A", "Drama,  aCtIoN", 2020, null, cutoff, favorite: true);
        var longerGenre = Title("B", "Live Action", 2020, null, cutoff, favorite: true);
        var oldMetadata = Title("C", "Action", 2020, 2020, cutoff.AddDays(-1), favorite: true);
        var manualYear = Title("D", "Action", 2020, 2021, cutoff, favorite: true);
        var reviewed = Title("E", "Action", 2020, null, cutoff, favorite: true);
        reviewed.ManuallyReviewedAt = cutoff;
        var notFavorite = Title("F", "Action", 2020, null, cutoff, favorite: false);
        db.AddRange(matching, longerGenre, oldMetadata, manualYear, reviewed, notFavorite);
        await db.SaveChangesAsync();

        var pendingFavorites = await CatalogFilters.Apply(db.Animes, "Action", 2020, "pending", true, cutoff)
            .Select(anime => anime.Title).ToListAsync();
        var reviewedFavorites = await CatalogFilters.Apply(db.Animes, "Action", 2020, "reviewed", true, cutoff)
            .Select(anime => anime.Title).ToListAsync();

        Assert.Equal(new[] { "A" }, pendingFavorites);
        Assert.Equal(new[] { "E" }, reviewedFavorites);
    }

    [Fact]
    public async Task FavoriteMigrationPreservesAnExistingTitleAndStartsUnmarked()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new CatalogDbContext(new DbContextOptionsBuilder<CatalogDbContext>().UseSqlite(connection).Options);
        await db.GetService<IMigrator>().MigrateAsync("20261125123038_AddManualReview");
        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO Animes (Title, NormalizedTitle, Kind, ManualDescription, ManuallyReviewedAt)
            VALUES ('Antes da 1.1', 'ANTES DA 1.1', 0, 'Sinopse manual', '2026-11-27 01:00:00');
            """);

        await db.Database.MigrateAsync();
        var anime = await db.Animes.SingleAsync();

        Assert.False(anime.IsFavorite);
        Assert.Equal("Sinopse manual", anime.ManualDescription);
        Assert.NotNull(anime.ManuallyReviewedAt);
    }

    [Fact]
    public void SeasonSummaryCountsUniquePresentEpisodesAndCompactsInteriorGaps()
    {
        var result = SeasonSummary.From([
            Episode(1, 10), Episode(1, 10), Episode(1, 14), Episode(1, 16), Episode(1, 11, false),
            Episode(1, 20, false), Episode(0, 1), Episode(2, 3), Episode(null, 2), Episode(3, null)
        ]);

        Assert.Equal(new[] { 0, 1, 2 }, result.Select(season => season.Season));
        Assert.Equal(new SeasonSummary(1, 3, 10, 16, "11–13, 15"), result[1]);
        Assert.Empty(result[2].Gaps);
    }

    private static Anime Title(string title, string genres, int kitsuYear, int? catalogYear, DateTime fetched, bool favorite) => new()
    {
        Title = title,
        NormalizedTitle = title,
        Year = catalogYear,
        IsFavorite = favorite,
        Metadata = new OnlineMetadata
        {
            Genres = genres, Year = kitsuYear, LastSuccessfulLookupAt = fetched, Status = MetadataStatus.NeedsReview
        }
    };

    private static VideoFile Episode(int? season, int? episode, bool present = true) =>
        new() { Season = season, Episode = episode, IsPresent = present };
}
