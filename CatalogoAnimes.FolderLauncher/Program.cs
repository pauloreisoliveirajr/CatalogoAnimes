using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using CatalogoAnimes.Web.Inventory;
using Microsoft.Win32;

if (OperatingSystem.IsWindows())
    FolderLauncher.Run(args);

[SupportedOSPlatform("windows")]
internal static class FolderLauncher
{
    private const string SettingsFile = "pastas-autorizadas.txt";
    private static readonly string InstallDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AcervoAnime", "AbrirPasta");

    public static void Run(string[] args)
    {
        if (args is ["instalar", .. var roots] && roots.Length > 0 && roots.All(SharedFolderLink.IsSharedPath))
        {
            try
            {
                Install(roots);
                ShowMessage("O botão Abrir pasta já pode ser usado neste PC.", warning: false);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                ShowMessage("Não foi possível instalar o iniciador nesta conta do Windows.");
            }

            return;
        }

        if (args is not [var url])
        {
            ShowMessage(@"Para instalar, use o argumento instalar seguido dos caminhos de rede autorizados, como \\PC-MIDIA\Animes-HD1.");
            return;
        }

        try
        {
            var settings = Path.Combine(InstallDirectory, SettingsFile);
            var path = SharedFolderLink.Resolve(url, File.ReadLines(settings), out var requestedPath);
            if (path is null)
            {
                ShowMessage(requestedPath is null ? "O link para a pasta é inválido. Abra a ficha do anime e tente de novo."
                    : $"Compartilhamento não autorizado neste PC: {Path.GetPathRoot(requestedPath)}\n\n" +
                      "Autorize no iniciador a raiz indicada na ficha do anime ou use Copiar caminho.");
                return;
            }

            var parts = path[2..].Split('\\');
            var directory = $@"\\{parts[0]}\{parts[1]}";
            EnsureDirectory(directory);
            foreach (var part in parts.Skip(2))
            {
                directory = Path.Combine(directory, part);
                EnsureDirectory(directory);
            }

            var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            using var explorer = Process.Start(new ProcessStartInfo(Path.Combine(windows, "explorer.exe"))
            {
                UseShellExecute = false,
                ArgumentList = { path }
            });
        }
        catch (UnauthorizedAccessException)
        {
            ShowMessage("Acesso negado. Confira se sua conta do Windows tem permissão de leitura no compartilhamento.");
        }
        catch (IOException)
        {
            ShowMessage("Não foi possível ler a configuração ou acessar a pasta. Confira se o compartilhamento está online e se a pasta pode ser aberta pelo caminho copiado.");
        }
        catch (Win32Exception)
        {
            ShowMessage("O Explorador de Arquivos não pôde ser iniciado. Use Copiar caminho para abrir a pasta manualmente.");
        }
    }

    private static void Install(string[] roots)
    {
        Directory.CreateDirectory(InstallDirectory);
        var runningFile = Environment.ProcessPath ?? throw new IOException("Executável indisponível.");
        var installedFile = Path.Combine(InstallDirectory, "CatalogoAnimes.FolderLauncher.exe");
        if (!runningFile.Equals(installedFile, StringComparison.OrdinalIgnoreCase))
            File.Copy(runningFile, installedFile, overwrite: true);

        File.WriteAllLines(Path.Combine(InstallDirectory, SettingsFile), roots.Distinct(StringComparer.OrdinalIgnoreCase));
        using var protocol = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{SharedFolderLink.Scheme}");
        protocol.SetValue("", "URL:Acervo Anime - Abrir pasta");
        protocol.SetValue("URL Protocol", "");
        using var command = protocol.CreateSubKey(@"shell\open\command");
        command.SetValue("", $"\"{installedFile}\" \"%1\"");
    }

    private static void EnsureDirectory(string path)
    {
        if ((File.GetAttributes(path) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != FileAttributes.Directory)
            throw new IOException("Pasta indisponível ou redirecionada.");
    }

    private static void ShowMessage(string text, bool warning = true) =>
        MessageBoxW(nint.Zero, text, "Acervo Anime", warning ? 0x30u : 0x40u);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int MessageBoxW(nint window, string text, string caption, uint type);
}
