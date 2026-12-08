using PuntoMarket.Reportes.Application.Ports;

namespace PuntoMarket.Reportes.Api.Security;

public sealed class AutorizacionActualHttp(IHttpContextAccessor contexto) : IAutorizacionActual
{
    public string? Encabezado
    {
        get
        {
            var valor = contexto.HttpContext?.Request.Headers.Authorization.ToString();
            return string.IsNullOrWhiteSpace(valor) ? null : valor;
        }
    }
}
