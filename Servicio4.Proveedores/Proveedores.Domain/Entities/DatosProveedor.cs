namespace Proveedores.Domain.Entities;

public sealed record DatosProveedor(
    string? NombreEmpresa,
    string? NumeroEmpresa,
    string? CorreoReferencia,
    bool EsAutogestionado);

public sealed record DatosProveedorValidados(
    string NombreEmpresa,
    string NumeroEmpresa,
    string? CorreoReferencia,
    bool EsAutogestionado)
{
    public string NombreNormalizado => NombreNormalizador.Normalizar(NombreEmpresa);
}
