using PuntoMarket.Productos.Domain;

namespace PuntoMarket.Productos.Application.Ports.Out;

public interface IStockRepository
{
    Task<Result> DescontarAsync(IReadOnlyList<LineaStock> lineas, string usuario, CancellationToken ct);
    Task RestaurarAsync(IReadOnlyList<LineaStock> lineas, string usuario, CancellationToken ct);
}
