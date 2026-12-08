using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using PuntoMarket.Frontend.Catalogos;
using PuntoMarket.Frontend.Ventas;

namespace PuntoMarket.Frontend.Pages.Ventas;

[AutoValidateAntiforgeryToken]
public sealed class HistorialModel(IVentasApiClient ventasApi) : PaginaCatalogo
{
    private const int TamanoPagina = 10;
    private const string ErrorListadoPredeterminado = "No se pudo cargar el historial de ventas. Inténtelo de nuevo.";
    private const string ErrorDetallePredeterminado = "No se pudo cargar el detalle de la venta. Inténtelo de nuevo.";
    private static readonly string[] EstadosValidos = ["Pendiente", "Confirmada", "Anulada", "Cancelada"];

    [BindProperty(SupportsGet = true)]
    public string Estado { get; set; } = "Todos";

    [BindProperty(SupportsGet = true)]
    public int Pagina { get; set; } = 1;

    [BindProperty]
    public string? Motivo { get; set; }

    [TempData]
    public string? Mensaje { get; set; }

    public PaginaVentasVm? Resultado { get; private set; }
    public VentaDetalleVm? Detalle { get; private set; }
    public VentaDetalleVm? Anulacion { get; private set; }
    public string? MensajeError { get; private set; }
    public string? MensajeMotivoError { get; private set; }
    public static IReadOnlyList<string> EstadosDisponibles { get; } =
        ["Todos", "Pendiente", "Confirmada", "Anulada", "Cancelada"];

    public IEnumerable<int> PaginasVisibles => Enumerable.Range(
        Math.Max(1, Pagina - 2),
        Math.Max(0, Math.Min(Resultado?.TotalPaginas ?? 0, Pagina + 2) - Math.Max(1, Pagina - 2) + 1));

    public async Task OnGetAsync(CancellationToken ct)
    {
        await CargarAsync(ct);
    }

    // Consulta ligera para el detalle abierto de una venta todavía pendiente.
    public async Task<IActionResult> OnGetEstadoVentaAsync(int id, CancellationToken ct)
    {
        if (id <= 0)
            return BadRequest("El identificador de la venta no es válido.");

        var detalle = await ventasApi.ObtenerAsync(id, ct);
        return detalle.Ok && detalle.Data is not null
            ? new JsonResult(new { ok = true, estado = detalle.Data.Estado, motivo = detalle.Data.MotivoAnulacion })
            : new JsonResult(new { ok = false });
    }

    public async Task<IActionResult> OnPostDetalleAsync(int id, CancellationToken ct)
    {
        if (id <= 0)
            return BadRequest("El identificador de la venta no es válido.");

        var detalle = await ventasApi.ObtenerAsync(id, ct);
        if (detalle.Ok && detalle.Data is not null)
            Detalle = detalle.Data;
        else
            MensajeError = MensajeApi(detalle) ?? ErrorDetallePredeterminado;

        await CargarAsync(ct);
        return Page();
    }

    public async Task<IActionResult> OnPostPrepararAnulacionAsync(int id, CancellationToken ct)
    {
        if (!EsAdministrador)
            return DenegarAnulacion();

        if (id <= 0)
            return BadRequest("El identificador de la venta no es válido.");

        await RestaurarVistaAnulacionAsync(id, ct);
        return Page();
    }

    public async Task<IActionResult> OnPostAnularAsync(int id, CancellationToken ct)
    {
        if (!EsAdministrador)
            return DenegarAnulacion();

        if (id <= 0)
        {
            MensajeError = "El identificador de la venta no es válido.";
            return Page();
        }

        Motivo = (Motivo ?? string.Empty).Trim();
        if (Motivo.Length == 0)
        {
            MensajeMotivoError = "El motivo es obligatorio.";
            await RestaurarVistaAnulacionAsync(id, ct);
            return Page();
        }

        if (Motivo.Length > 255)
        {
            MensajeMotivoError = "El motivo admite hasta 255 caracteres.";
            await RestaurarVistaAnulacionAsync(id, ct);
            return Page();
        }

        var detalle = await ventasApi.ObtenerAsync(id, ct);
        if (!detalle.Ok || detalle.Data is null)
        {
            MensajeError = MensajeApi(detalle) ?? ErrorDetallePredeterminado;
            await CargarAsync(ct);
            return Page();
        }

        var venta = detalle.Data;
        var anulacion = await ventasApi.AnularAsync(id, Motivo, ct);
        if (anulacion.Ok && anulacion.Data is not null)
        {
            Mensaje = $"La venta {venta.NroComprobante} fue anulada.";
            return RedirectToPage("/Ventas/Historial", new { Estado, Pagina });
        }

        MensajeError = MensajeApi(anulacion) ?? "No se pudo anular la venta. Inténtelo de nuevo.";
        await RestaurarVistaAnulacionAsync(id, ct);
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

    private PageResult DenegarAnulacion()
    {
        Response.StatusCode = StatusCodes.Status403Forbidden;
        MensajeError = "No tiene permiso para anular ventas.";
        return Page();
    }

    private async Task RestaurarVistaAnulacionAsync(int id, CancellationToken ct)
    {
        var detalle = await ventasApi.ObtenerAsync(id, ct);
        if (detalle.Ok && detalle.Data is not null)
            Anulacion = detalle.Data;
        else
            MensajeError ??= MensajeApi(detalle) ?? ErrorDetallePredeterminado;

        await CargarAsync(ct);
    }
}
