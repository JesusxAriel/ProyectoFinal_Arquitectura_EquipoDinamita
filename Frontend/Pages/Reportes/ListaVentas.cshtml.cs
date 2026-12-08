using Microsoft.AspNetCore.Mvc;
using PuntoMarket.Frontend.Catalogos;
using PuntoMarket.Frontend.Reportes;

namespace PuntoMarket.Frontend.Pages.Reportes;

public sealed class ListaVentasModel(IReportesApiClient api) : PaginaCatalogo
{
    [BindProperty(SupportsGet = true)] public int Pagina { get; set; } = 1;
    [BindProperty(SupportsGet = true)] public int TamanoPagina { get; set; } = 10;
    [BindProperty(SupportsGet = true)] public string OrdenarPor { get; set; } = "fecha";
    [BindProperty(SupportsGet = true)] public bool Descendente { get; set; } = true;

    public ListaVentasReporteVm? Reporte { get; private set; }
    public string? ErrorReporte { get; private set; }
    public static string EstadoVisible(string? estado) => (estado ?? string.Empty).Trim().ToUpperInvariant() switch
    {
        "PENDIENTE" => "Pendiente",
        "CONFIRMADA" => "Confirmada",
        "ANULADA" => "Anulada",
        "CANCELADA" => "Cancelada",
        _ => "Estado no reconocido"
    };

    public bool SentidoAlOrdenarPor(string columna) => OrdenarPor == columna ? !Descendente : columna != "cliente";

    public string IconoDeOrden(string columna) => OrdenarPor != columna
        ? "bi-arrow-down-up"
        : Descendente ? "bi-sort-down" : "bi-sort-up";

    public string EstadoDeOrden(string columna) => OrdenarPor != columna
        ? "none"
        : Descendente ? "descending" : "ascending";

    public IEnumerable<int> PaginasVisibles => Enumerable.Range(
        Math.Max(1, Pagina - 2),
        Math.Max(0, Math.Min(Reporte?.TotalPaginas ?? 0, Pagina + 2) - Math.Max(1, Pagina - 2) + 1));

    public async Task OnGetAsync(CancellationToken ct)
    {
        TamanoPagina = TamanoPagina is 10 or 25 or 50 or 100 ? TamanoPagina : 10;
        Pagina = Math.Clamp(Pagina, 1, int.MaxValue / 100);
        OrdenarPor = OrdenarPor is "fecha" or "total" or "cliente" ? OrdenarPor : "fecha";

        var r = await api.ListarVentasAsync(Pagina, TamanoPagina, OrdenarPor, Descendente, ct);
        if (!r.Ok || r.Data is null)
        {
            ErrorReporte = MensajeApi(r) ?? "El servicio de reportes no está disponible en este momento.";
            return;
        }

        if (Pagina > Math.Max(1, r.Data.TotalPaginas))
        {
            Pagina = Math.Max(1, r.Data.TotalPaginas);
            r = await api.ListarVentasAsync(Pagina, TamanoPagina, OrdenarPor, Descendente, ct);
            if (!r.Ok || r.Data is null)
            {
                ErrorReporte = MensajeApi(r) ?? "El servicio de reportes no está disponible en este momento.";
                return;
            }
        }

        Reporte = r.Data;
    }
}