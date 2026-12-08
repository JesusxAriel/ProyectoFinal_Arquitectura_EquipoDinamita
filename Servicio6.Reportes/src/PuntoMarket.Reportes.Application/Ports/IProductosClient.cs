using PuntoMarket.Reportes.Domain;

namespace PuntoMarket.Reportes.Application.Ports;

public interface IProductosClient
{
    Task<Result<IReadOnlyList<string>>> NombresDeCategoriasAsync(CancellationToken ct);

    Task<Result<IReadOnlyDictionary<int, string>>> CategoriasDeAsync(
        IReadOnlyCollection<int> productoIds, CancellationToken ct);
}
