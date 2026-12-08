using PuntoMarket.Reportes.Application.Ports;
using PuntoMarket.Reportes.Domain;

namespace PuntoMarket.Reportes.Tests.Fakes;

public sealed class FakeProductosClient : IProductosClient
{
    public Dictionary<int, string> Categorias { get; } = [];
    public string? Error { get; set; }
    public List<string> Nombres { get; } = [];

    public Task<Result<IReadOnlyList<string>>> NombresDeCategoriasAsync(CancellationToken ct) =>
        Task.FromResult(Error is null
            ? Result<IReadOnlyList<string>>.Ok(Nombres)
            : Result<IReadOnlyList<string>>.Fail(Error, TipoError.NoDisponible));

    public Task<Result<IReadOnlyDictionary<int, string>>> CategoriasDeAsync(
        IReadOnlyCollection<int> productoIds, CancellationToken ct) =>
        Task.FromResult(Error is null
            ? Result<IReadOnlyDictionary<int, string>>.Ok(Categorias)
            : Result<IReadOnlyDictionary<int, string>>.Fail(Error, TipoError.NoDisponible));
}
