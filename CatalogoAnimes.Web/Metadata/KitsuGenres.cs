namespace CatalogoAnimes.Web.Metadata;

public static class KitsuGenres
{
    private static readonly Dictionary<string, string> PortugueseNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Action"] = "Ação",
        ["Adventure"] = "Aventura",
        ["Anime Influenced"] = "Influência de anime",
        ["Cars"] = "Automobilismo",
        ["Comedy"] = "Comédia",
        ["Cooking"] = "Culinária",
        ["Crime"] = "Crime",
        ["Dementia"] = "Demência",
        ["Demons"] = "Demônios",
        ["Documentary"] = "Documentário",
        ["Doujinshi"] = "Doujinshi",
        ["Drama"] = "Drama",
        ["Ecchi"] = "Ecchi",
        ["Family"] = "Família",
        ["Fantasy"] = "Fantasia",
        ["Food"] = "Gastronomia",
        ["Friendship"] = "Amizade",
        ["Game"] = "Jogos",
        ["Gender Bender"] = "Troca de gênero",
        ["Gore"] = "Violência gráfica",
        ["Harem"] = "Harém",
        ["Hentai"] = "Hentai",
        ["Historical"] = "Histórico",
        ["Horror"] = "Terror",
        ["Isekai"] = "Isekai",
        ["Kids"] = "Infantil",
        ["Law"] = "Direito",
        ["Magic"] = "Magia",
        ["Mahou Shoujo"] = "Garotas mágicas",
        ["Mahou Shounen"] = "Garotos mágicos",
        ["Martial Arts"] = "Artes marciais",
        ["Mature"] = "Adulto",
        ["Mecha"] = "Mecha",
        ["Medical"] = "Medicina",
        ["Military"] = "Militar",
        ["Music"] = "Música",
        ["Mystery"] = "Mistério",
        ["Parody"] = "Paródia",
        ["Police"] = "Policial",
        ["Political"] = "Política",
        ["Psychological"] = "Psicológico",
        ["Racing"] = "Corridas",
        ["Romance"] = "Romance",
        ["Samurai"] = "Samurai",
        ["School"] = "Escolar",
        ["Sci-Fi"] = "Ficção científica",
        ["Shoujo Ai"] = "Shoujo ai",
        ["Shounen Ai"] = "Shounen ai",
        ["Slice of Life"] = "Cotidiano",
        ["Space"] = "Espaço",
        ["Sports"] = "Esportes",
        ["Super Power"] = "Superpoderes",
        ["Supernatural"] = "Sobrenatural",
        ["Thriller"] = "Suspense",
        ["Tokusatsu"] = "Tokusatsu",
        ["Tragedy"] = "Tragédia",
        ["Vampire"] = "Vampiros",
        ["Workplace"] = "Ambiente de trabalho",
        ["Yaoi"] = "Yaoi",
        ["Youth"] = "Juventude",
        ["Yuri"] = "Yuri",
        ["Zombies"] = "Zumbis"
    };

    public static string[] Names(string genres) => genres.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    public static string PortugueseName(string name) => PortugueseNames.GetValueOrDefault(name, name);

    public static string ToPortuguese(string genres) => string.Join(", ", Names(genres).Select(PortugueseName));
}
