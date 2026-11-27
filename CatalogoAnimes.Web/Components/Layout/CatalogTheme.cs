using MudBlazor;

namespace CatalogoAnimes.Web.Components.Layout;

public static class CatalogTheme
{
    public static MudTheme Dark { get; } = new()
    {
        PaletteDark = new PaletteDark
        {
            Background = "#111019",
            Surface = "#1B1927",
            DrawerBackground = "#171622",
            DrawerText = "#C9C5D8",
            DrawerIcon = "#ACA5C3",
            TextPrimary = "#F7F3FF",
            TextSecondary = "#C1BBD1",
            Primary = "#C9B5FF",
            PrimaryContrastText = "#271746",
            Secondary = "#D3BDD9",
            Info = "#BDD0FF",
            InfoContrastText = "#172549",
            Success = "#95E3B7",
            SuccessContrastText = "#102D21",
            Warning = "#F5CC88",
            WarningContrastText = "#372609",
            Error = "#FFB4AB",
            ErrorContrastText = "#461815",
            LinesDefault = "#363247",
            Divider = "#363247"
        },
        LayoutProperties = new LayoutProperties
        {
            DrawerWidthLeft = "16.5rem",
            DefaultBorderRadius = "0.8rem"
        },
        Typography = new Typography
        {
            Default = new DefaultTypography
            {
                FontFamily = ["Segoe UI Variable", "Segoe UI", "system-ui", "sans-serif"],
                FontSize = "1rem"
            }
        }
    };
}
