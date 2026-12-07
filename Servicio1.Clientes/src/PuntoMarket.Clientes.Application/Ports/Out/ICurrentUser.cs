namespace PuntoMarket.Clientes.Application.Ports.Out;

/// <summary>
/// PUERTO DE SALIDA: identidad del usuario autenticado, usada para la auditoría.
/// La implementación vive en el adaptador de entrada (Adapters.In.Api/Security) y lee preferred_username del JWT.
/// </summary>
public interface ICurrentUser
{
    /// <summary>Nombre de usuario del token (claim preferred_username). Null si no se pudo determinar.</summary>
    string? UserId { get; }
}
