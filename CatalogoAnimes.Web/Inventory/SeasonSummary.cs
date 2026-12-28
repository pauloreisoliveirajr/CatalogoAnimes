using System.Globalization;
using CatalogoAnimes.Web.Data;

namespace CatalogoAnimes.Web.Inventory;

public sealed record SeasonSummary(int Season, int EpisodeCount, int FirstEpisode, int LastEpisode, string Gaps)
{
    public static SeasonSummary[] From(IEnumerable<VideoFile> videos) => videos
        .Where(video => video.IsPresent && video.Season >= 0 && video.Episode >= 0)
        .GroupBy(video => video.Season!.Value, video => video.Episode!.Value)
        .OrderBy(group => group.Key).Select(group =>
        {
            var episodes = group.Distinct().Order().ToArray();
            var gaps = new List<string>();
            for (var index = 1; index < episodes.Length; index++)
            {
                if (episodes[index] - episodes[index - 1] > 1)
                    gaps.Add(Range(episodes[index - 1] + 1, episodes[index] - 1));
            }

            return new SeasonSummary(group.Key, episodes.Length, episodes[0], episodes[^1], string.Join(", ", gaps));
        }).ToArray();

    public static string Range(int first, int last) => first == last
        ? first.ToString(CultureInfo.InvariantCulture)
        : FormattableString.Invariant($"{first}–{last}");
}
