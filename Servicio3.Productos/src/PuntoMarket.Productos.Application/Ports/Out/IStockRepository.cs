using PuntoMarket.Productos.Domain;

namespace PuntoMarket.Productos.Application.Ports.Out;

public interface IStockRepository
{
    // El descuento de todas las líneas debe ser todo o nada, en una transacción.
    Task<Result> DescontarAsync(IReadOnlyList<LineaStock> lineas, CancellationToken ct);
    Task RestaurarAsync(IReadOnlyList<LineaStock> lineas, CancellationToken ct);
}
