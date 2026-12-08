using PuntoMarket.Reportes.Domain;

namespace PuntoMarket.Reportes.Application.Ports;

public sealed record ClienteActual(int Id, string NitCi, string RazonSocial);

public interface IClientesClient
{
    Task<Result<IReadOnlyDictionary<int, ClienteActual>>> ObtenerAsync(
        IReadOnlyCollection<int> clienteIds, CancellationToken ct);
}
