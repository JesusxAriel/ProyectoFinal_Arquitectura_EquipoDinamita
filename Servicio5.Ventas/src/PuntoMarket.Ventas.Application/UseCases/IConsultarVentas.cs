using PuntoMarket.Ventas.Application.Dtos;
using PuntoMarket.Ventas.Domain;

namespace PuntoMarket.Ventas.Application.UseCases;

public interface IConsultarVentas
{
    Task<Result<PaginaResultado<VentaResumenDto>>> ListarAsync(ListarVentasQuery consulta, CancellationToken ct);
    Task<Result<VentaDetalleDto>> ObtenerAsync(int ventaId, CancellationToken ct);
}
