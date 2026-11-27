using CatalogoAnimes.Web.Inventory;
using Microsoft.EntityFrameworkCore;

namespace CatalogoAnimes.Web.Data;

public static class DemoCatalog
{
    public static async Task SeedAsync(CatalogDbContext db, string demoRoot)
    {
        if (await db.Sources.AnyAsync())
            return;

        var primary = new Source { Name = "HD Aurora", RootPath = Path.Combine(demoRoot, "Aurora"), IsDemo = true };
        var secondary = new Source { Name = "HD Horizonte", RootPath = Path.Combine(demoRoot, "Horizonte"), IsDemo = true };
        var backup = new Source { Name = "HD Reserva", RootPath = Path.Combine(demoRoot, "Reserva"), IsDemo = true };
        var now = DateTime.UtcNow;
        foreach (var source in new[] { primary, secondary, backup })
        {
            source.Status = source == backup ? SourceStatus.Unavailable : SourceStatus.Available;
            source.LastSuccessfulScanAt = source.LastCheckedAt = now;
            db.Sources.Add(source);
        }

        AddTitle("A Cidade das Lanternas", AnimeKind.Tv, 2024,
            "Uma aprendiz de cartógrafa segue a trilha de lanternas que aparecem toda noite sobre uma cidade à beira-mar.",
            (primary, "S01E01.mkv"), (primary, "S01E02.mkv"), (secondary, "S02E01.mkv"));
        AddTitle("Atlas do Céu", AnimeKind.Tv, 2023,
            "Após descobrir um mapa do céu que muda a cada madrugada, dois amigos decidem seguir as constelações desaparecidas.",
            (primary, "S01E01.mp4"), (primary, "S01E02.mp4"));
        AddTitle("Depois da Última Estação", AnimeKind.Movie, 2022,
            "Uma estação desativada recebe um último trem. A única passageira precisa decidir em qual lembrança descer.",
            (secondary, "Filme.mkv"));
        AddTitle("Marés de Vidro", AnimeKind.Tv, 2025,
            "Em um arquipélago que muda de forma com a maré, uma mergulhadora procura as ilhas que saíram dos mapas.",
            (primary, "S01E01.mkv"), (primary, "Especial.webm"));
        AddTitle("O Jardim de Inverno", AnimeKind.Movie, 2021,
            "Uma jardineira descobre sementes que germinam sob a neve e volta à vila onde aprendeu a cultivá-las.",
            (backup, "Filme.mp4"));
        AddTitle("Quando a Lua Floresce", AnimeKind.Tv, 2024,
            "No interior, uma estudante registra as flores que só abrem ao luar e descobre quem as plantou.",
            (secondary, "S01E01.mkv"), (secondary, "S01E02.mkv"), (secondary, "S01E03.mkv"));
        await db.SaveChangesAsync();

        void AddTitle(string title, AnimeKind kind, int year, string synopsis, params (Source Source, string File)[] files)
        {
            var anime = new Anime { Title = title, NormalizedTitle = TitleRules.Normalize(title),
                Kind = kind, Year = year, ManualDescription = synopsis };
            foreach (var group in files.GroupBy(item => item.Source))
            {
                var folder = new AnimeFolder { Source = group.Key, Anime = anime, RelativePath = title,
                    PathKey = title.ToUpperInvariant() };
                anime.Folders.Add(folder);
                foreach (var item in group)
                {
                    var relative = Path.Combine(title, item.File);
                    if (item.Source != backup)
                    {
                        Directory.CreateDirectory(Path.Combine(item.Source.RootPath, title));
                        var path = Path.Combine(item.Source.RootPath, relative);
                        using var file = File.Open(path, FileMode.OpenOrCreate, FileAccess.Write);
                        file.SetLength(2048);
                    }
                    var episodic = item.File.StartsWith("S0", StringComparison.Ordinal);
                    folder.Videos.Add(new VideoFile { Source = item.Source, Folder = folder, RelativePath = relative,
                        PathKey = relative.ToUpperInvariant(), SizeBytes = 2048, ModifiedAt = now, IsPresent = true,
                        Season = episodic ? item.File[2] - '0' : null, Episode = episodic ? item.File[5] - '0' : null });
                }
            }
            db.Animes.Add(anime);
        }
    }
}
