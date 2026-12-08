using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using PuntoMarket.Frontend.Catalogos;
using PuntoMarket.Frontend.Compartido;
using PuntoMarket.Frontend.Reportes;

namespace PuntoMarket.Frontend.Pages.Reportes;

public sealed class VentasPorCategoriaModel(IReportesApiClient api) : PaginaCatalogo
{
    private const string ErrorPredeterminado = "El servicio de reportes no está disponible en este momento.";

    [BindProperty(SupportsGet = true)] public string? Desde { get; set; }
    [BindProperty(SupportsGet = true)] public string? Hasta { get; set; }
    [BindProperty(SupportsGet = true)] public string? Categoria { get; set; }
    [BindProperty(SupportsGet = true)] public string? Primeras { get; set; }

    public VentasPorCategoriaVm? Reporte { get; private set; }
    public string? ErrorReporte { get; private set; }

    public string DatosDeGraficosJson => JsonSerializer.Serialize(new
    {
        categorias = Reporte?.Categorias.Select(c => c.Categoria) ?? [],
        montos = Reporte?.Categorias.Select(c => c.Monto) ?? [],
        semanas = Reporte?.Semanas.Select(s => s.Semana.ToString("dd/MM", CultureInfo.InvariantCulture)) ?? [],
        montosSemanales = Reporte?.Semanas.Select(s => s.Monto) ?? [],
        productos = Reporte?.TopProductos.Select(p => p.Producto) ?? [],
        unidades = Reporte?.TopProductos.Select(p => p.Unidades) ?? []
    });

    public async Task OnGetAsync(CancellationToken ct)
    {
        Normalizar();
        var r = await api.VentasPorCategoriaAsync(Filtro(), ct);
        if (!r.Ok || r.Data is null)
        {
            ErrorReporte = MensajeApi(r) ?? ErrorPredeterminado;
            return;
        }

        Reporte = r.Data;
    }

    public Task<IActionResult> OnGetPdfAsync(CancellationToken ct) => PdfAsync(descargar: false, ct);

    public Task<IActionResult> OnGetDescargarAsync(CancellationToken ct) => PdfAsync(descargar: true, ct);

    private async Task<IActionResult> PdfAsync(bool descargar, CancellationToken ct)
    {
        Normalizar();
        var r = await api.PdfVentasPorCategoriaAsync(Filtro(), ct);
        if (r.Ok && r.Data is not null)
        {
            if (descargar) return File(r.Data.Contenido, "application/pdf", r.Data.Nombre);
            Response.Headers.ContentDisposition = $"inline; filename=\"{r.Data.Nombre}\"";
            return File(r.Data.Contenido, "application/pdf");
        }

        var mensaje = MensajeApi(r) ?? ErrorPredeterminado;
        await OnGetAsync(ct);
        ErrorReporte = mensaje;
        return Page();
    }

    private FiltroVentasPorCategoria Filtro() => new(Desde, Hasta, Categoria, Primeras);

    private void Normalizar()
    {
        if (Desde is null && Hasta is null && PageContext.HttpContext?.Request.Query.ContainsKey("Desde") != true)
            (Desde, Hasta) = FormatoBolivia.MesActual(DateTime.UtcNow);
        Categoria = string.IsNullOrWhiteSpace(Categoria) ? "Todas" : Categoria;
    }
}
