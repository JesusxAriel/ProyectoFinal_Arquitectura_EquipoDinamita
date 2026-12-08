using PuntoMarket.Clientes.Application.Dtos;
using PuntoMarket.Clientes.Domain.Common;
using PuntoMarket.Clientes.Domain.Entities;

namespace PuntoMarket.Clientes.Application.Ports.Out;

public sealed record PaginaClientes(IReadOnlyList<Cliente> Items, long Total);

public interface IClienteRepository
{
    Task<Cliente?> ObtenerPorIdAsync(int id, CancellationToken cancellationToken);

    Task<PaginaClientes> ListarAsync(ListarClientesQuery consulta, CancellationToken cancellationToken);

    Task<bool> ExisteActivoConNitCiAsync(string nitCi, int? excluirId, CancellationToken cancellationToken);

    Task<Result<Cliente>> AgregarAsync(Cliente cliente, CancellationToken cancellationToken);

    Task<Result> ActualizarAsync(Cliente cliente, CancellationToken cancellationToken);
}
