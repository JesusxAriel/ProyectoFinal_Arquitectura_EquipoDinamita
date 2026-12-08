using Microsoft.Extensions.Options;
using PuntoMarket.Productos.Application.Ports.Out;

namespace PuntoMarket.Productos.Adapters.In.Api.Security;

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
