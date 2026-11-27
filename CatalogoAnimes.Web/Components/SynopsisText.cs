using System.Net;
using System.Text.RegularExpressions;

namespace CatalogoAnimes.Web.Components;

public static partial class SynopsisText
{
    public static string[] Paragraphs(string? synopsis, bool manual)
    {
        if (string.IsNullOrWhiteSpace(synopsis))
            return [];

        var text = synopsis.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        if (!manual)
        {
            text = WebUtility.HtmlDecode(HtmlBreaks().Replace(text, match =>
                match.Value.StartsWith("<br", StringComparison.OrdinalIgnoreCase) ? "\n" : "\n\n"));
        }

        return ParagraphBreaks().Split(text).Select(paragraph => paragraph.Trim())
            .Where(paragraph => paragraph.Length > 0).ToArray();
    }

    [GeneratedRegex(@"<br\s*/?>|</?(?:p|div)\b[^>]*>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex HtmlBreaks();

    [GeneratedRegex(@"\n(?:[^\S\n]*\n)+")]
    private static partial Regex ParagraphBreaks();
}
