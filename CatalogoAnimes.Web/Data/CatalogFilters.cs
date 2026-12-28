using System.Linq.Expressions;

namespace CatalogoAnimes.Web.Data;

public static class CatalogFilters
{
    public static readonly Expression<Func<Anime, bool>> PendingReview = anime =>
        anime.ManuallyReviewedAt == null && (anime.Folders.Any(folder => folder.NeedsReview) ||
            (anime.Metadata != null && (anime.Metadata.Status == MetadataStatus.NeedsReview ||
                anime.Metadata.Status == MetadataStatus.NoMatch || anime.Metadata.Status == MetadataStatus.NoSynopsis)));

    public static IQueryable<Anime> Apply(IQueryable<Anime> titles, string genre, int year, string review,
        bool favoritesOnly, DateTime cutoff)
    {
        if (!string.IsNullOrWhiteSpace(genre))
        {
            // Delimit each name so that selecting Action does not match Live Action or another longer name.
            var token = "," + genre.Replace(" ", "").ToLowerInvariant() + ",";
            titles = titles.Where(anime => anime.Metadata != null && anime.Metadata.LastSuccessfulLookupAt >= cutoff &&
                anime.Metadata.Genres != null && ("," + anime.Metadata.Genres.Replace(" ", "").ToLower() + ",").Contains(token));
        }

        if (year != 0)
            titles = titles.Where(anime => anime.Year == year || (anime.Year == null && anime.Metadata != null &&
                anime.Metadata.LastSuccessfulLookupAt >= cutoff && anime.Metadata.Year == year));

        titles = review switch
        {
            "reviewed" => titles.Where(anime => anime.ManuallyReviewedAt != null),
            "pending" => titles.Where(PendingReview),
            _ => titles
        };

        return favoritesOnly ? titles.Where(anime => anime.IsFavorite) : titles;
    }
}
