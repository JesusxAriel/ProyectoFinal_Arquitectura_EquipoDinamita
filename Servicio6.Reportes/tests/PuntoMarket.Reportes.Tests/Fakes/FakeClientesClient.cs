using PuntoMarket.Reportes.Application.Ports;
using PuntoMarket.Reportes.Domain;

namespace PuntoMarket.Reportes.Tests.Fakes;

public sealed class FakeClientesClient : IClientesClient
{
    public Dictionary<int, ClienteActual> Clientes { get; } = [];
    public string? Error { get; set; }

    public Task<Result<IReadOnlyDictionary<int, ClienteActual>>> ObtenerAsync(
        IReadOnlyCollection<int> clienteIds, CancellationToken ct) =>
        Task.FromResult(Error is null
            ? Result<IReadOnlyDictionary<int, ClienteActual>>.Ok(Clientes)
            : Result<IReadOnlyDictionary<int, ClienteActual>>.Fail(Error, TipoError.NoDisponible));
}
