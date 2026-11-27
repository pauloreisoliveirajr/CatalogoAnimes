using CatalogoAnimes.Web.Data;

namespace CatalogoAnimes.Web.Inventory;

internal static class InventoryPaths
{
    internal static string GetFullRoot(string path)
    {
        path = path.Trim();
        if (!Path.IsPathFullyQualified(path))
            throw new ArgumentException("Informe um caminho absoluto local ou de rede.");
        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
    }

    internal static DirectoryInfo GetRoot(string path)
    {
        var root = new DirectoryInfo(GetFullRoot(path));
        var attributes = File.GetAttributes(root.FullName);
        if (!attributes.HasFlag(FileAttributes.Directory))
            throw new DirectoryNotFoundException("O caminho da origem precisa apontar para uma pasta.");
        if (attributes.HasFlag(FileAttributes.ReparsePoint))
            throw new IOException("O caminho da origem aponta para um link ou uma junção.");
        return root;
    }

    internal static bool IsTraversableDirectory(FileSystemInfo entry) =>
        (entry.Attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) == FileAttributes.Directory;

    internal static string Key(string path, bool caseSensitive) => caseSensitive ? path : path.ToUpperInvariant();

    internal static bool Overlap(string first, string second, bool caseSensitive)
    {
        var comparison = caseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        return first.Equals(second, comparison) || Contains(first, second) || Contains(second, first);

        bool Contains(string parent, string child)
        {
            var prefix = Path.EndsInDirectorySeparator(parent) ? parent : parent + Path.DirectorySeparatorChar;
            return child.StartsWith(prefix, comparison);
        }
    }

    internal static bool IsReadError(Exception error) => error is IOException or UnauthorizedAccessException;

    internal static SourceStatus GetSourceFailure(Exception error) => error is UnauthorizedAccessException
        ? SourceStatus.PermissionDenied
        : SourceStatus.Unavailable;
}
