namespace Proveedores.Application.Abstractions;

/// <summary>
/// Identidad del usuario autenticado, usada para la auditoría.
/// La implementación vive en Proveedores.API/Security/HttpContextCurrentUser.cs y lee preferred_username del JWT.
/// </summary>
public interface ICurrentUser
{
    /// <summary>Nombre de usuario del token. Null si no se pudo determinar.</summary>
    string? UserId { get; }
}
