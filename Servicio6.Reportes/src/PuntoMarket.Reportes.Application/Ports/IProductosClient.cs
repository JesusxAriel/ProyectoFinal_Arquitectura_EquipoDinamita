using PuntoMarket.Reportes.Domain;

namespace PuntoMarket.Reportes.Application.Ports;

public interface IProductosClient
{
    Task<Result<IReadOnlyDictionary<int, string>>> CategoriasDeAsync(
        IReadOnlyCollection<int> productoIds, CancellationToken ct);
}
