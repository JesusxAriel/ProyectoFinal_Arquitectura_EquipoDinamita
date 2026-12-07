using PuntoMarket.Reportes.Application.Ports;

namespace PuntoMarket.Reportes.Api.Security;

/// <summary>Entrega el encabezado Authorization de la solicitud en curso para reenviarlo a Ventas.</summary>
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
