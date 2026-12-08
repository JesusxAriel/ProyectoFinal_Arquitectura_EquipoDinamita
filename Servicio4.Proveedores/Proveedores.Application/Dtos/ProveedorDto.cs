namespace Proveedores.Application.Dtos;

public sealed record ProveedorDto(
    string Id,
    string NombreEmpresa,
    string NumeroEmpresa,
    string? CorreoReferencia,
    bool EsAutogestionado,
    bool EstaActivo,
    string IdUsuarioAdmin,
    string? IdUsuarioActualizacion,
    DateTime FechaCreacion,
    DateTime? FechaActualizacion);
