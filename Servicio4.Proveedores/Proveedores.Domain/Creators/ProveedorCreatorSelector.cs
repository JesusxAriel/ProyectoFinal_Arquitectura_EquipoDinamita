namespace Proveedores.Domain.Creators;

public static class ProveedorCreatorSelector
{
    private static readonly ProveedorCreator Estandar = new ProveedorEstandarCreator();
    private static readonly ProveedorCreator Autogestionado = new ProveedorAutogestionadoCreator();

    public static ProveedorCreator Para(bool esAutogestionado) =>
        esAutogestionado ? Autogestionado : Estandar;
}
