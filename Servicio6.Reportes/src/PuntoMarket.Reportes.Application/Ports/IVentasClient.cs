using PuntoMarket.Reportes.Application.ListaVentas;
using PuntoMarket.Reportes.Domain;

namespace PuntoMarket.Reportes.Application.Ports;

/// <summary>Puerto hacia el servicio de Ventas (el adaptador HTTP está en Infrastructure).</summary>
public interface IVentasClient
{
    /// <summary>Pide una página del listado de ventas. Si Ventas no responde, devuelve un Result de tipo NoDisponible.</summary>
    Task<Result<PaginaResultado<VentaListadoDto>>> ListarAsync(int pagina, int tamanoPagina, CancellationToken ct);
}

/// <summary>El encabezado Authorization de la solicitud en curso (nunca se guarda ni se fija un token).</summary>
public interface IAutorizacionActual
{
    /// <summary>Valor completo del encabezado (por ejemplo "Bearer ..."), o null si la solicitud no lo trae.</summary>
    string? Encabezado { get; }
}
