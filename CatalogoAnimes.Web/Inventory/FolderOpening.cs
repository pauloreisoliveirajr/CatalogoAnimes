using System.ComponentModel;
using System.Diagnostics;
using System.Net;
using CatalogoAnimes.Web.Data;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;

namespace CatalogoAnimes.Web.Inventory;

internal static class FolderOpening
{
    public static bool IsAvailable(HttpContext? context) =>
        context is not null && context.User.IsInRole(CatalogAccess.OwnerRole) &&
        IsLoopback(context.Connection.RemoteIpAddress) && IsLocalHost(context.Request.Host.Host) &&
        OperatingSystem.IsWindows() && Environment.UserInteractive && HasDesktopSession();

    public static void MapFolderOpening(this WebApplication app)
    {
        app.MapPost("/anime/{animeId:int}/pastas/{folderId:int}/abrir", async (
            int animeId, int folderId, HttpContext context, IAntiforgery antiforgery,
            IDbContextFactory<CatalogDbContext> factory, ILoggerFactory loggerFactory) =>
        {
            if (!IsAvailable(context))
                return Results.StatusCode(StatusCodes.Status403Forbidden);
            if (!await antiforgery.IsRequestValidAsync(context))
                return Results.BadRequest();

            await using var db = await factory.CreateDbContextAsync(context.RequestAborted);
            var target = await db.Folders.AsNoTracking()
                .Where(folder => folder.Id == folderId && folder.AnimeId == animeId)
                .Select(folder => new { folder.Source.RootPath, folder.RelativePath })
                .SingleOrDefaultAsync(context.RequestAborted);
            if (target is null)
                return Results.NotFound();

            string path;
            try
            {
                path = ResolveFolder(target.RootPath, target.RelativePath);
            }
            catch (Exception error) when (InventoryPaths.IsReadError(error) || error is ArgumentException or NotSupportedException)
            {
                return Results.Conflict();
            }

            try
            {
                using var explorer = Process.Start(new ProcessStartInfo(path) { UseShellExecute = true, Verb = "explore" });
                return Results.NoContent();
            }
            catch (Exception error) when (error is Win32Exception or InvalidOperationException)
            {
                loggerFactory.CreateLogger(typeof(FolderOpening).FullName!)
                    .LogWarning(error, "Não foi possível abrir a pasta catalogada {FolderId} no Explorador.", folderId);
                return Results.StatusCode(StatusCodes.Status500InternalServerError);
            }
        });
    }

    internal static string ResolveFolder(string rootPath, string relativePath)
    {
        var root = InventoryPaths.GetRoot(rootPath);
        if (Path.IsPathRooted(relativePath))
            throw new ArgumentException("O caminho da pasta deve ser relativo à origem.", nameof(relativePath));

        var path = Path.GetFullPath(relativePath, root.FullName);
        var relative = Path.GetRelativePath(root.FullName, path);
        var parts = relative.Split(Path.DirectorySeparatorChar);
        if (relative == "." || Path.IsPathRooted(relative) || parts[0] == "..")
            throw new ArgumentException("A pasta deve ficar dentro da origem.", nameof(relativePath));

        var current = root.FullName;
        foreach (var part in parts)
        {
            current = Path.Combine(current, part);
            if (!InventoryPaths.IsTraversableDirectory(new DirectoryInfo(current)))
                throw new IOException("A pasta está indisponível ou é um link.");
        }

        return path;
    }

    private static bool IsLoopback(IPAddress? address) =>
        address is not null && IPAddress.IsLoopback(address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address);

    private static bool IsLocalHost(string host) =>
        string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase) ||
        (IPAddress.TryParse(host.Trim('[', ']'), out var address) && IsLoopback(address));

    private static bool HasDesktopSession()
    {
        using var process = Process.GetCurrentProcess();
        return process.SessionId != 0;
    }
}
