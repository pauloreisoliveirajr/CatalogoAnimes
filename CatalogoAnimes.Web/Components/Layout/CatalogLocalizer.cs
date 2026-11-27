using System.Globalization;
using Microsoft.Extensions.Localization;
using MudBlazor;

namespace CatalogoAnimes.Web.Components.Layout;

public sealed class CatalogLocalizer : MudLocalizer
{
    public override LocalizedString this[string key] => this[key, []];

    public override LocalizedString this[string key, params object[] arguments]
    {
        get
        {
            var translation = key switch
            {
                "MudPagination_CurrentPage" => "Página atual {0}",
                "MudPagination_FirstPage" => "Primeira página",
                "MudPagination_LastPage" => "Última página",
                "MudPagination_NextPage" => "Próxima página",
                "MudPagination_PageIndex" => "Página {0}",
                "MudPagination_PreviousPage" => "Página anterior",
                _ => null
            };

            return translation is null
                ? new LocalizedString(key, key, resourceNotFound: true)
                : new LocalizedString(key, arguments.Length == 0 ? translation : string.Format(CultureInfo.CurrentCulture, translation, arguments));
        }
    }
}
