using Microsoft.AspNetCore.Mvc;
using PuntoMarket.Frontend.Catalogos;
using PuntoMarket.Frontend.Reportes;

namespace PuntoMarket.Frontend.Pages.Reportes;

public sealed class ComprobanteModel(IReportesApiClient api) : PaginaCatalogo
{
    [BindProperty(SupportsGet = true)] public int VentaId { get; set; }
    public string? HtmlComprobante { get; private set; }
    public string? ErrorComprobante { get; private set; }

    public async Task OnGetAsync(CancellationToken ct)
    {
        if (VentaId <= 0)
        {
            ErrorComprobante = "El identificador de venta no es válido.";
            return;
        }

        var r = await api.ObtenerComprobanteHtmlAsync(VentaId, ct);
        if (!r.Ok || string.IsNullOrWhiteSpace(r.Data))
        {
            ErrorComprobante = MensajeApi(r) ?? "No se pudo cargar el comprobante.";
            return;
        }

        HtmlComprobante = r.Data;
    }

    public async Task<IActionResult> OnPostRegenerarAsync(CancellationToken ct)
    {
        var r = await api.GenerarComprobanteAsync(VentaId, ct);
        if (r.Ok) return RedirectToPage(new { ventaId = VentaId });

        ErrorComprobante = MensajeApi(r) ?? "No se pudo regenerar el comprobante.";
        return Page();
    }
}