using PuntoMarket.Frontend.Catalogos;

namespace PuntoMarket.Frontend.Reportes;

public interface IReportesApiClient
{
    Task<ResultadoOperacion<ComprobanteGeneradoVm>> GenerarComprobanteAsync(int ventaId, CancellationToken ct);
    Task<ResultadoOperacion<string>> ObtenerComprobanteHtmlAsync(int ventaId, CancellationToken ct);
    Task<ResultadoOperacion<ListaVentasReporteVm>> ListarVentasAsync(
        FiltroListaVentas filtro, int pagina, int tamanoPagina, CancellationToken ct);
    Task<ResultadoOperacion<VentasPorCategoriaVm>> VentasPorCategoriaAsync(FiltroVentasPorCategoria filtro, CancellationToken ct);
    Task<ResultadoOperacion<PdfReporte>> PdfListaVentasAsync(FiltroListaVentas filtro, CancellationToken ct);
    Task<ResultadoOperacion<PdfReporte>> PdfVentasPorCategoriaAsync(FiltroVentasPorCategoria filtro, CancellationToken ct);
    string UrlComprobante(int ventaId);
}