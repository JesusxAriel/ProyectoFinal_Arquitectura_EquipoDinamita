using Microsoft.Extensions.Options;
using Proveedores.Application.Abstractions;

namespace Proveedores.API.Security;

// =====================================================
// Implementa ICurrentUser leyendo el claim configurado en AuthSettings.UserIdClaim.
// Proveedores usa preferred_username para guardar un nombre legible en la auditoría.
// =====================================================
public sealed class HttpContextCurrentUser(IHttpContextAccessor accesor, IOptions<AuthSettings> opciones) : ICurrentUser
{
    public string? UserId
    {
        get
        {
            var usuario = accesor.HttpContext?.User;
            if (usuario?.Identity?.IsAuthenticated != true) return null;
            var valor = usuario.FindFirst(opciones.Value.UserIdClaim)?.Value;
            return string.IsNullOrWhiteSpace(valor) ? null : valor;
        }
    }
}
