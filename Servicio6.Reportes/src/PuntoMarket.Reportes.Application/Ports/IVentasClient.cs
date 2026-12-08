using PuntoMarket.Reportes.Application.ListaVentas;
using PuntoMarket.Reportes.Domain;

namespace PuntoMarket.Reportes.Application.Ports;

public interface IVentasClient
{
    Task<Result<PaginaResultado<VentaListadoDto>>> ListarAsync(int pagina, int tamanoPagina, CancellationToken ct);
}

public interface IAutorizacionActual
{
    string? Encabezado { get; }
}
