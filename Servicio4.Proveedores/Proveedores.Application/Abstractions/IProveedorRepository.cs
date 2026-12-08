using Proveedores.Application.Dtos;
using Proveedores.Domain.Common;
using Proveedores.Domain.Entities;

namespace Proveedores.Application.Abstractions;

public sealed record PaginaProveedores(IReadOnlyList<Proveedor> Items, long Total);

public interface IProveedorRepository
{
    Task<Proveedor?> ObtenerPorIdAsync(string id, CancellationToken cancellationToken);

    Task<PaginaProveedores> ListarAsync(ListarProveedoresQuery consulta, CancellationToken cancellationToken);

    Task<bool> ExisteActivoConNombreAsync(string nombreNormalizado, string? excluirId, CancellationToken cancellationToken);

    Task<Result<Proveedor>> AgregarAsync(Proveedor proveedor, CancellationToken cancellationToken);

    Task<Result> ActualizarAsync(Proveedor proveedor, CancellationToken cancellationToken);
}
