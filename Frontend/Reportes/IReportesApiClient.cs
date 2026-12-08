using PuntoMarket.Frontend.Catalogos;

namespace PuntoMarket.Frontend.Reportes;

public interface IReportesApiClient
{
    Task<ResultadoOperacion<ComprobanteGeneradoVm>> GenerarComprobanteAsync(int ventaId, CancellationToken ct);
    Task<ResultadoOperacion<string>> ObtenerComprobanteHtmlAsync(int ventaId, CancellationToken ct);
    Task<ResultadoOperacion<ListaVentasReporteVm>> ListarVentasAsync(
        int pagina, int tamanoPagina, string ordenarPor, bool descendente, CancellationToken ct);
    Task<ResultadoOperacion<ResumenReportesVm>> ObtenerResumenAsync(CancellationToken ct);
    string UrlComprobante(int ventaId);
}