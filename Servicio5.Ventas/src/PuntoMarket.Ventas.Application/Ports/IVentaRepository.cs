using PuntoMarket.Ventas.Application.Dtos;
using PuntoMarket.Ventas.Domain;

namespace PuntoMarket.Ventas.Application.Ports;

public interface IVentaRepository
{
    Task<int> CrearPendienteAsync(Venta venta, CancellationToken ct);      // guarda cabecera + líneas en una transacción
    Task<Venta?> ObtenerAsync(int id, CancellationToken ct);
    Task<PaginaResultado<VentaResumenDto>> ListarAsync(ListarVentasQuery consulta, CancellationToken ct);
    Task CambiarEstadoAsync(int id, EstadoVenta estado, string usuario, string? motivo, CancellationToken ct);
}
