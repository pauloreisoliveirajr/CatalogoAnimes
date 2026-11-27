using CatalogoAnimes.Web.Data;
using MudBlazor;

namespace CatalogoAnimes.Web.Components;

public static class Labels
{
    public static Color SourceColor(SourceStatus status) => status switch
    {
        SourceStatus.Available => Color.Success,
        SourceStatus.Unavailable or SourceStatus.PermissionDenied => Color.Error,
        _ => Color.Warning
    };

    public static string Kind(AnimeKind kind) => kind switch
    {
        AnimeKind.Movie => "Filme",
        AnimeKind.Tv => "Série",
        _ => "Tipo indefinido"
    };

    public static string Source(SourceStatus status) => status switch
    {
        SourceStatus.Available => "Disponível",
        SourceStatus.Unavailable => "Indisponível",
        SourceStatus.PermissionDenied => "Acesso negado",
        SourceStatus.Partial => "Leitura parcial",
        _ => "A verificar"
    };

    public static string Scan(ScanStatus status) => status switch
    {
        ScanStatus.Running => "Em andamento",
        ScanStatus.Succeeded => "Concluída",
        ScanStatus.Unavailable => "Origem indisponível",
        ScanStatus.PermissionDenied => "Acesso negado",
        ScanStatus.Partial => "Leitura parcial",
        ScanStatus.Cancelled => "Cancelada",
        ScanStatus.Interrupted => "Interrompida",
        _ => status.ToString()
    };

    public static string Metadata(MetadataStatus status) => status switch
    {
        MetadataStatus.Matched => "Sinopse atualizada",
        MetadataStatus.NeedsReview => "Revisão necessária",
        MetadataStatus.NoMatch => "Sem correspondência",
        MetadataStatus.NoSynopsis => "Sem sinopse no Kitsu",
        MetadataStatus.Retrying => "Nova tentativa programada",
        MetadataStatus.Unavailable => "Consulta indisponível",
        _ => "Consulta pendente"
    };

    public static string Language(string? code) => code switch
    {
        "pt-BR" => "Português do Brasil",
        "en" or "en-US" => "Inglês",
        _ => code ?? "Idioma não informado"
    };

    public static string Date(DateTime? utc) =>
        utc is DateTime value ? DateTime.SpecifyKind(value, DateTimeKind.Utc).ToLocalTime().ToString("dd/MM/yyyy HH:mm") : "—";
}
