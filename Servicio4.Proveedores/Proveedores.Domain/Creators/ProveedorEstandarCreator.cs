using Proveedores.Domain.Entities;

namespace Proveedores.Domain.Creators;

public sealed class ProveedorEstandarCreator : ProveedorCreator
{
    protected override Proveedor InstanciarProveedor(DatosProveedorValidados datos, string idUsuario, DateTime ahoraUtc) =>
        new(datos with { EsAutogestionado = false }, idUsuario, ahoraUtc);
}
