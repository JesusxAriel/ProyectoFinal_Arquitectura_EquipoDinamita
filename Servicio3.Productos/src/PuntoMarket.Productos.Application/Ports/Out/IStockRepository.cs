using PuntoMarket.Productos.Domain;

namespace PuntoMarket.Productos.Application.Ports.Out;

public interface IStockRepository
{
    Task<Result> DescontarAsync(IReadOnlyList<LineaStock> lineas, CancellationToken ct);
    Task RestaurarAsync(IReadOnlyList<LineaStock> lineas, CancellationToken ct);
}
