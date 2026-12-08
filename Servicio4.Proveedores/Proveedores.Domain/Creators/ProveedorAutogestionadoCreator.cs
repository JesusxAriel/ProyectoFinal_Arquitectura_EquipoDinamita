using Proveedores.Domain.Entities;

namespace Proveedores.Domain.Creators;

public sealed class ProveedorAutogestionadoCreator : ProveedorCreator
{
    protected override Proveedor InstanciarProveedor(DatosProveedorValidados datos, string idUsuario, DateTime ahoraUtc) =>
        new(datos with { EsAutogestionado = true }, idUsuario, ahoraUtc);
}
