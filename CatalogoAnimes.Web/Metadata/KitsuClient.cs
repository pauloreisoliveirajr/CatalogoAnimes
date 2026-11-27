using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using CatalogoAnimes.Web.Data;

namespace CatalogoAnimes.Web.Metadata;

public sealed class MetadataOptions
{
    public int CacheDays { get; set; } = 150;
    public string? MyMemoryContactEmail { get; set; }
}

public sealed record KitsuMatch(int Id, AnimeKind Kind, string Title, string? OriginalTitle, int? Year, string[] Aliases);
public sealed record KitsuDetails(string Url, string? Synopsis, string? Language, int? Year, string? Genres,
    AnimeKind Kind, string? PosterUrl);

public sealed class KitsuClient(HttpClient http)
{
    public const string ProviderName = "Kitsu";

    public async Task<IReadOnlyList<KitsuMatch>> SearchAsync(string title, CancellationToken ct)
    {
        var endpoint = $"anime?filter%5Btext%5D={Uri.EscapeDataString(title)}&page%5Blimit%5D=20";
        var result = await ReadAsync<Resource<AnimeAttributes>[]>(endpoint, ct);
        return (result.Data ?? [])
            .Where(item => ParseId(item.Id) > 0 && !string.IsNullOrWhiteSpace(item.Attributes?.CanonicalTitle))
            .Select(item =>
            {
                var attributes = item.Attributes!;
                var titles = attributes.Titles ?? [];
                var original = titles.GetValueOrDefault("ja_jp") ?? titles.GetValueOrDefault("en_jp");
                var aliases = titles.Values.OfType<string>().Where(value => !string.IsNullOrWhiteSpace(value)).ToArray();
                return new KitsuMatch(ParseId(item.Id), GetKind(attributes.Subtype), attributes.CanonicalTitle!,
                    original, GetYear(attributes), aliases);
            }).ToArray();
    }

    public async Task<KitsuDetails> GetDetailsAsync(int id, CancellationToken ct)
    {
        var result = await ReadAsync<Resource<AnimeAttributes>>($"anime/{id}?include=genres", ct);
        var anime = result.Data;
        if (anime?.Attributes is not { } attributes || ParseId(anime.Id) != id)
            throw new JsonException("O Kitsu retornou uma ficha inválida.");

        var synopsis = CleanDescription(attributes.Synopsis) ?? CleanDescription(attributes.Description);
        var genres = string.Join(", ", (result.Included ?? [])
            .Where(item => item.Type == "genres")
            .Select(item => item.Attributes?.Name)
            .Where(name => !string.IsNullOrWhiteSpace(name)).Distinct());
        var slug = string.IsNullOrWhiteSpace(attributes.Slug) ? id.ToString(CultureInfo.InvariantCulture) : attributes.Slug;
        return new($"https://kitsu.app/anime/{Uri.EscapeDataString(slug)}", synopsis,
            synopsis is null ? null : "en", GetYear(attributes), genres.Length == 0 ? null : genres,
            GetKind(attributes.Subtype), GetImageUrl(attributes.PosterImage) ?? GetImageUrl(attributes.CoverImage));
    }

    private static string? GetImageUrl(Artwork? artwork)
    {
        if (artwork is null)
            return null;

        foreach (var candidate in new[] { artwork.Medium, artwork.Small, artwork.Large, artwork.Tiny, artwork.Original })
        {
            if (Uri.TryCreate(candidate, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps &&
                uri.IsDefaultPort && uri.UserInfo.Length == 0 && uri.Host is "media.kitsu.app" or "media.kitsu.io")
                return uri.AbsoluteUri;
        }

        return null;
    }

    private async Task<Document<T>> ReadAsync<T>(string endpoint, CancellationToken ct)
    {
        using var response = await http.GetAsync(endpoint, ct);
        if (!response.IsSuccessStatusCode)
        {
            var retry = response.Headers.RetryAfter;
            throw new KitsuRequestException(response.StatusCode,
                retry?.Delta ?? (retry?.Date - DateTimeOffset.UtcNow));
        }

        return await response.Content.ReadFromJsonAsync<Document<T>>(ct)
            ?? throw new JsonException("Resposta vazia do Kitsu.");
    }

    private static string? CleanDescription(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static int ParseId(string? id) =>
        int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : 0;

    private static int? GetYear(AnimeAttributes attributes) =>
        DateOnly.TryParseExact(attributes.StartDate, "yyyy-MM-dd", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var date) ? date.Year : null;

    private static AnimeKind GetKind(string? subtype) => subtype?.ToLowerInvariant() switch
    {
        "movie" => AnimeKind.Movie,
        "tv" => AnimeKind.Tv,
        _ => AnimeKind.Unknown
    };

    private sealed record Document<T>(T? Data, Resource<GenreAttributes>[]? Included);
    private sealed record Resource<T>(string? Id, string? Type, T? Attributes);
    private sealed record GenreAttributes(string? Name);
    private sealed record Artwork(string? Tiny, string? Small, string? Medium, string? Large, string? Original);
    private sealed record AnimeAttributes(string? CanonicalTitle, Dictionary<string, string?>? Titles,
        string? Slug, string? Subtype, string? StartDate, string? Synopsis, string? Description,
        Artwork? PosterImage, Artwork? CoverImage);
}

public sealed class KitsuRequestException(HttpStatusCode statusCode, TimeSpan? retryAfter)
    : HttpRequestException($"O Kitsu respondeu HTTP {(int)statusCode}.", null, statusCode)
{
    public TimeSpan? RetryAfter { get; } = retryAfter;
}
