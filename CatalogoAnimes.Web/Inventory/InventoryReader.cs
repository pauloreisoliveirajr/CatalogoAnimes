using CatalogoAnimes.Web.Data;

namespace CatalogoAnimes.Web.Inventory;

internal sealed class InventoryReader(Source source, HashSet<string> extensions)
{
    private readonly List<string> errors = [];
    private int errorCount;
    private bool rootListed;

    internal ScanStatus FailureStatus { get; private set; } = ScanStatus.Succeeded;

    internal string? ErrorSummary => errorCount == 0 ? null : string.Join(" | ", errors) +
        (errorCount > errors.Count ? $" | Outros {errorCount - errors.Count} erros ocorreram durante a leitura." : "");

    internal IEnumerable<InventoryEntry> Read(CancellationToken cancellationToken)
    {
        var root = TryReadRoot();
        if (root is null)
            yield break;

        var pending = new Stack<PendingDirectory>();
        pending.Push(new PendingDirectory(root, 0, null));
        while (pending.TryPop(out var current))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var previousErrors = errorCount;
            var hasChildDirectory = false;
            foreach (var entry in Enumerate(current))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var relativePath = Path.GetRelativePath(root.FullName, entry.FullName);
                var attributes = TryReadAttributes(entry, relativePath);
                if (attributes is null || attributes.Value.HasFlag(FileAttributes.ReparsePoint))
                    continue;
                if (attributes.Value.HasFlag(FileAttributes.Directory))
                {
                    hasChildDirectory = true;
                    var depth = current.Depth + 1;
                    var folder = depth == source.FolderDepth ? relativePath : current.Folder;
                    pending.Push(new PendingDirectory((DirectoryInfo)entry, depth, folder));
                    continue;
                }

                if (entry is not FileInfo file || !extensions.Contains(file.Extension))
                    continue;
                if (current.Folder is null)
                {
                    yield return InventoryEntry.ForReview(relativePath, "Vídeo acima do nível configurado para as pastas de anime.");
                    continue;
                }

                if (TryReadVideo(file, relativePath, current.Folder) is { } video)
                    yield return video;
            }

            if (current.Depth > 0 && current.Depth < source.FolderDepth && !hasChildDirectory && errorCount == previousErrors)
            {
                yield return InventoryEntry.ForReview(Path.GetRelativePath(root.FullName, current.Directory.FullName),
                    "Pasta sem subpastas no nível configurado para os animes.");
            }
        }

        if (FailureStatus == ScanStatus.Succeeded)
            TryReadRoot();
    }

    private DirectoryInfo? TryReadRoot()
    {
        try
        {
            return InventoryPaths.GetRoot(source.RootPath);
        }
        catch (Exception error) when (InventoryPaths.IsReadError(error))
        {
            RecordError(source.RootPath, error);
            return null;
        }
    }

    private IEnumerable<FileSystemInfo> Enumerate(PendingDirectory current)
    {
        IEnumerator<FileSystemInfo> enumerator;
        try
        {
            // Recheck before descent in case a listed directory was replaced by a junction.
            var attributes = File.GetAttributes(current.Directory.FullName);
            if ((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != FileAttributes.Directory)
                throw new IOException("A pasta foi substituída por um link ou uma junção durante a leitura.");
            enumerator = current.Directory.EnumerateFileSystemInfos().GetEnumerator();
        }
        catch (Exception error) when (InventoryPaths.IsReadError(error))
        {
            RecordError(current.Directory.FullName, error);
            yield break;
        }

        using (enumerator)
        {
            while (true)
            {
                bool hasNext;
                try
                {
                    hasNext = enumerator.MoveNext();
                    if (current.Depth == 0)
                        rootListed = true;
                }
                catch (Exception error) when (InventoryPaths.IsReadError(error))
                {
                    RecordError(current.Directory.FullName, error);
                    yield break;
                }

                if (!hasNext)
                    yield break;
                yield return enumerator.Current;
            }
        }
    }

    private FileAttributes? TryReadAttributes(FileSystemInfo entry, string path)
    {
        try
        {
            return entry.Attributes;
        }
        catch (Exception error) when (InventoryPaths.IsReadError(error))
        {
            RecordError(path, error);
            return null;
        }
    }

    private InventoryEntry? TryReadVideo(FileInfo file, string path, string folder)
    {
        try
        {
            file.Refresh();
            if (!file.Exists)
                throw new FileNotFoundException("O arquivo deixou de estar acessível durante a leitura.");
            if (file.Attributes.HasFlag(FileAttributes.ReparsePoint))
                return null;
            var relativeToFolder = path[(folder.Length + 1)..];
            var (season, episode) = TitleRules.ParseEpisode(relativeToFolder);
            return new InventoryEntry(path, folder, file.Length, file.LastWriteTimeUtc, season, episode, null);
        }
        catch (Exception error) when (InventoryPaths.IsReadError(error))
        {
            RecordError(path, error);
            return null;
        }
    }

    private void RecordError(string path, Exception error)
    {
        FailureStatus = rootListed
            ? ScanStatus.Partial
            : error is UnauthorizedAccessException ? ScanStatus.PermissionDenied : ScanStatus.Unavailable;
        errorCount++;
        if (errors.Count < 4)
            errors.Add($"{path} — {error.Message}");
    }

    private sealed record PendingDirectory(DirectoryInfo Directory, int Depth, string? Folder);
}

internal sealed record InventoryEntry(string Path, string? Folder, long SizeBytes, DateTime ModifiedAt,
    int? Season, int? Episode, string? ReviewReason)
{
    internal static InventoryEntry ForReview(string path, string reason) => new(path, null, 0, default, null, null, reason);
}
