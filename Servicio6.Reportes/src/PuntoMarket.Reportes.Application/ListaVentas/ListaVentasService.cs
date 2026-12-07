using PuntoMarket.Reportes.Application.Ports;
using PuntoMarket.Reportes.Domain;

namespace PuntoMarket.Reportes.Application.ListaVentas;

/// <summary>Una fila del listado de Ventas (contrato: docs/contratos/api-ventas.md).</summary>
public sealed record VentaListadoDto(
    int Id,
    string NroComprobante,
    DateTime Fecha,
    int IdCliente,
    string RazonSocialCliente,
    decimal Total,
    string Estado,
    string Usuario);

/// <summary>Formato de página común de los servicios: items, pagina, tamanoPagina, total, totalPaginas.</summary>
public sealed record PaginaResultado<T>(IReadOnlyList<T> Items, int Pagina, int TamanoPagina, long Total, int TotalPaginas);

public interface IListaVentasService
{
    Task<Result<PaginaResultado<VentaListadoDto>>> ListarAsync(int pagina, int tamanoPagina, CancellationToken ct);
}

/// <summary>
/// Reporte 2: lista de ventas con el nombre del cliente. Los datos no están en la base de Reportes:
/// se piden a Ventas por HTTP (ya traen razonSocialCliente, no hace falta llamar a Clientes).
/// </summary>
public sealed class ListaVentasService(IVentasClient ventas) : IListaVentasService
{
    public const int TamanoPaginaMaximo = 100;
    public const string MensajeVentasNoDisponible = "El servicio de ventas no está disponible. Intente de nuevo en unos segundos.";

    public async Task<Result<PaginaResultado<VentaListadoDto>>> ListarAsync(int pagina, int tamanoPagina, CancellationToken ct)
    {
        if (pagina < 1) return Result<PaginaResultado<VentaListadoDto>>.Fail("La página debe ser mayor o igual a 1.");
        if (tamanoPagina < 1 || tamanoPagina > TamanoPaginaMaximo)
            return Result<PaginaResultado<VentaListadoDto>>.Fail($"El tamaño de página debe estar entre 1 y {TamanoPaginaMaximo}.");

        var resultado = await ventas.ListarAsync(pagina, tamanoPagina, ct);
        if (resultado.IsFail) return resultado;

        // Más reciente primero. OrderByDescending es estable: ventas con la misma fecha conservan el orden de Ventas.
        var recibida = resultado.Value;
        return Result<PaginaResultado<VentaListadoDto>>.Ok(recibida with { Items = recibida.Items.OrderByDescending(v => v.Fecha).ToList() });
    }
}
