using Proveedores.Domain.Common;
using Proveedores.Domain.Entities;

namespace Proveedores.Domain.Creators;

public abstract class ProveedorCreator
{
    public Result<Proveedor> Crear(DatosProveedor datos, string idUsuario, DateTime ahoraUtc)
    {
        var validacion = ProveedorValidador.Validar(datos);
        if (validacion.IsFailure)
            return Result.Failure<Proveedor>(validacion.Error);

        var proveedor = InstanciarProveedor(validacion.Value, idUsuario, ahoraUtc);
        return Result.Success(proveedor);
    }

    protected abstract Proveedor InstanciarProveedor(
        DatosProveedorValidados datos, string idUsuario, DateTime ahoraUtc);
}
