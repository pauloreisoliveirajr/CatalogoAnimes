using System.Buffers.Text;
using System.Text;

namespace CatalogoAnimes.Web.Inventory;

public static class SharedFolderLink
{
    public const string Scheme = "acervoanime-pasta";
    private const string Prefix = Scheme + "://abrir/";
    private const int MaxPathLength = 2048;
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public static string? Create(string path) => IsSharedPath(path)
        ? Prefix + Base64Url.EncodeToString(Utf8.GetBytes(path))
        : null;

    public static string? Resolve(string url, IEnumerable<string> allowedRoots, out string? requestedPath)
    {
        requestedPath = null;
        if (!url.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase) || url.Length > Prefix.Length + MaxPathLength * 4)
            return null;

        try
        {
            var encodedPath = url.AsSpan(Prefix.Length);
            if (encodedPath.IsEmpty || !Base64Url.IsValid(encodedPath))
                return null;

            var path = Utf8.GetString(Base64Url.DecodeFromChars(encodedPath));
            if (!IsSharedPath(path))
                return null;

            requestedPath = path;
            return allowedRoots.Any(root => IsSharedPath(root) &&
                (path.Equals(root, StringComparison.OrdinalIgnoreCase) ||
                 path.StartsWith(root + '\\', StringComparison.OrdinalIgnoreCase))) ? path : null;
        }
        catch (DecoderFallbackException)
        {
            return null;
        }
    }

    public static bool IsSharedPath(string path)
    {
        if (!path.StartsWith(@"\\", StringComparison.Ordinal) || path.Length > MaxPathLength)
            return false;

        var parts = path[2..].Split('\\');
        return parts.Length >= 2 && Uri.CheckHostName(parts[0]) is UriHostNameType.Dns or UriHostNameType.IPv4 &&
            !parts[1].EndsWith('$') && parts.All(IsValidPart);
    }

    private static bool IsValidPart(string part) => part.Length is > 0 and <= 255 &&
        !part.EndsWith('.') && !part.EndsWith(' ') && part.AsSpan().IndexOfAny("/:*?\"<>|") < 0 &&
        !part.Any(char.IsControl);
}
