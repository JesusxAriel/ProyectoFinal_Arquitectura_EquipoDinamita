using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using PuntoMarket.Frontend.Catalogos;
using PuntoMarket.Frontend.Ventas;

namespace PuntoMarket.Frontend.Pages.Ventas;

public sealed class HistorialModel(IVentasApiClient ventasApi) : PaginaCatalogo
{
    private const int TamanoPagina = 10;
    private const string ErrorListadoPredeterminado = "No se pudo cargar el historial de ventas. Inténtelo de nuevo.";
    private static readonly string[] EstadosValidos = ["Pendiente", "Confirmada", "Anulada", "Cancelada"];

    [BindProperty(SupportsGet = true)]
    public string Estado { get; set; } = "Todos";

    [BindProperty(SupportsGet = true)]
    public int Pagina { get; set; } = 1;

    [TempData]
    public string? Mensaje { get; set; }

    public PaginaVentasVm? Resultado { get; private set; }
    public VentaDetalleVm? Detalle { get; private set; }
    public string? MensajeError { get; private set; }
    public static IReadOnlyList<string> EstadosDisponibles { get; } =
        ["Todos", "Pendiente", "Confirmada", "Anulada", "Cancelada"];

    public IEnumerable<int> PaginasVisibles => Enumerable.Range(
        Math.Max(1, Pagina - 2),
        Math.Max(0, Math.Min(Resultado?.TotalPaginas ?? 0, Pagina + 2) - Math.Max(1, Pagina - 2) + 1));

    public async Task OnGetAsync(CancellationToken ct)
    {
        await CargarAsync(ct);
    }

    public async Task<IActionResult> OnPostDetalleAsync(int id, CancellationToken ct)
    {
        if (id <= 0)
            return BadRequest("El identificador de la venta no es válido.");

        var detalle = await ventasApi.ObtenerAsync(id, ct);
        if (detalle.Ok && detalle.Data is not null)
            Detalle = detalle.Data;
        else
            MensajeError = MensajeApi(detalle) ?? "No se pudo cargar el detalle de la venta. Inténtelo de nuevo.";

        await CargarAsync(ct);
        return Page();
    }

    public static string FormatearMoneda(decimal monto) =>
        $"Bs. {monto.ToString("N2", CultureInfo.GetCultureInfo("es-BO"))}";

    private async Task CargarAsync(CancellationToken ct)
    {
        if (!EstadosValidos.Contains(Estado, StringComparer.Ordinal))
            Estado = "Todos";

        Pagina = Math.Max(1, Pagina);
        var estadoFiltro = Estado == "Todos" ? null : Estado;
        var resultado = await ventasApi.ListarAsync(Pagina, TamanoPagina, estadoFiltro, ct);

        if (!resultado.Ok || resultado.Data is null)
        {
            MensajeError ??= MensajeApi(resultado) ?? ErrorListadoPredeterminado;
            return;
        }

        var ultimaPagina = Math.Max(1, resultado.Data.TotalPaginas);
        if (Pagina > ultimaPagina)
        {
            Pagina = ultimaPagina;
            resultado = await ventasApi.ListarAsync(Pagina, TamanoPagina, estadoFiltro, ct);
            if (!resultado.Ok || resultado.Data is null)
            {
                MensajeError ??= MensajeApi(resultado) ?? ErrorListadoPredeterminado;
                return;
            }
        }

        Resultado = resultado.Data;
    }
}
