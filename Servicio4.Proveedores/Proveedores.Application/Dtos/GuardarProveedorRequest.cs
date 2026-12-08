namespace Proveedores.Application.Dtos;

public sealed record GuardarProveedorRequest(
    string? NombreEmpresa,
    string? NumeroEmpresa,
    string? CorreoReferencia,
    bool EsAutogestionado);
