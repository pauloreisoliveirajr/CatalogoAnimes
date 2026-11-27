using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using CatalogoAnimes.Web.Data;

namespace CatalogoAnimes.Web.Inventory;

public static partial class TitleRules
{
    public static string Normalize(string title)
    {
        var normalized = new StringBuilder();
        var needsSpace = false;
        foreach (var character in title.Normalize(NormalizationForm.FormD).EnumerateRunes())
        {
            if (Rune.GetUnicodeCategory(character) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark)
                continue;
            if (!Rune.IsLetterOrDigit(character))
            {
                needsSpace = normalized.Length > 0;
                continue;
            }

            if (needsSpace)
                normalized.Append(' ');
            normalized.Append(Rune.ToUpperInvariant(character));
            needsSpace = false;
        }

        return normalized.ToString();
    }

    public static string Clean(string title) => ParseTitle(title).Title;

    internal static (string Title, int? Year, AnimeKind Kind) ParseTitle(string folderName)
    {
        var yearTag = YearTag().Match(folderName);
        var year = yearTag.Success ? ParseNumber(yearTag.Groups["year"]) : null;
        var tagsRemoved = LeadingRelease().Replace(YearTag().Replace(folderName, " "), "");
        var kind = WorkKind().Match(tagsRemoved).Groups["kind"].Value;
        tagsRemoved = WorkKind().Replace(tagsRemoved, " ");
        tagsRemoved = TechnicalTag().Replace(tagsRemoved, " ");
        tagsRemoved = SeasonSuffix().Replace(tagsRemoved, " ");
        tagsRemoved = tagsRemoved.Replace('_', ' ');
        var clean = Spaces().Replace(tagsRemoved, " ").Trim(' ', '-', '.', '_');
        return (string.IsNullOrWhiteSpace(clean) ? folderName : clean, year, kind.ToUpperInvariant() switch
        {
            "MOVIE" or "FILME" => AnimeKind.Movie,
            "TV" or "SÉRIE" or "SERIE" => AnimeKind.Tv,
            _ => AnimeKind.Unknown
        });
    }

    public static (int? Season, int? Episode) ParseEpisode(string relativeToFolder)
    {
        var file = Path.GetFileNameWithoutExtension(relativeToFolder);
        var tagged = TaggedEpisode().Matches(file);
        if (tagged.Count > 1 || AmbiguousEpisode().IsMatch(file))
            return (null, null);
        if (tagged.Count == 1)
            return (ParseNumber(tagged[0].Groups["season"]), ParseNumber(tagged[0].Groups["episode"]));

        var directory = Path.GetDirectoryName(relativeToFolder) ?? "";
        var seasons = directory.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries)
            .Select(part => SeasonFolder().Match(part)).Where(match => match.Success)
            .Select(match => ParseNumber(match.Groups["season"])).Distinct().ToArray();
        if (seasons.Length != 1)
            return (null, null);

        var episode = NumberedEpisode().Match(file);
        return (seasons[0], episode.Success ? ParseNumber(episode.Groups["episode"]) : null);
    }

    private static int? ParseNumber(Group group) => int.TryParse(group.Value, CultureInfo.InvariantCulture, out var value)
        ? value
        : null;

    [GeneratedRegex(@"[\[(](?<year>19\d{2}|20\d{2})[\])]", RegexOptions.CultureInvariant)]
    private static partial Regex YearTag();

    [GeneratedRegex(@"^\s*(?:\[[^\]]+\]\s*)+(?=[\p{L}\p{N}])", RegexOptions.CultureInvariant)]
    private static partial Regex LeadingRelease();

    [GeneratedRegex(@"[\[(]\s*(?<kind>movie|filme|tv|série|serie)\s*[\])]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex WorkKind();

    [GeneratedRegex(@"[\[(][^\])]*(?:\d{3,4}p|\b4k\b|blu[ .-]?ray|web[ .-]?dl|x26[45]|hevc|av1|\bdual\b|\bbatch\b)[^\])]*[\])]|(?<!\w)(?:\d{3,4}p|4k|blu[ .-]?ray|web[ .-]?dl|x26[45]|hevc)(?!\w)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TechnicalTag();

    [GeneratedRegex(@"(?:[ ._-]+|[\[(])(?:S\d{1,3}|(?:temporada|season)[ ._-]+\d{1,3})[\])]?\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SeasonSuffix();

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex Spaces();

    [GeneratedRegex(@"(?<![\p{L}\p{N}])S(?<season>[0-9]{1,3})[ ._-]*E(?<episode>[0-9]{1,4})(?![0-9])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TaggedEpisode();

    [GeneratedRegex(@"(?:S[0-9]+[ ._-]*E[0-9]+(?:E[0-9]+|\s*[-–+&]\s*(?:E\s*[0-9]+|[0-9]{1,4}(?![\p{L}\p{N}]))|\.[0-9]+)|^\s*(?:\[[^\]]+\]\s*)?(?:E|EP|episódio|episodio)?\s*[0-9]+\s*[-–+&.]\s*[0-9]+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AmbiguousEpisode();

    [GeneratedRegex(@"^\s*(?:temporada[ ._-]+|season[ ._-]+|s)(?<season>[0-9]{1,3})\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SeasonFolder();

    [GeneratedRegex(@"^\s*(?:\[[^\]]+\]\s*)?(?:(?:e|ep|episódio|episodio)\s*)?(?<episode>[0-9]{1,4})(?=$|\s|[_.\-\[])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NumberedEpisode();
}
