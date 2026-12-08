using PuntoMarket.Frontend.Catalogos;

namespace PuntoMarket.Frontend.Ventas;

public interface IVentasApiClient
{
    Task<ResultadoOperacion<VentaCreadaVm>> CrearAsync(CrearVentaVm venta, CancellationToken ct);
    Task<ResultadoOperacion<PaginaVentasVm>> ListarAsync(int pagina, int tamanoPagina, string? estado, CancellationToken ct);
    Task<ResultadoOperacion<VentaDetalleVm>> ObtenerAsync(int id, CancellationToken ct);
    Task<ResultadoOperacion<DescuentoEstimadoVm>> DescuentoEstimadoAsync(decimal subtotal, CancellationToken ct);
    Task<ResultadoOperacion<VentaAnuladaVm>> AnularAsync(int id, string motivo, CancellationToken ct);
}