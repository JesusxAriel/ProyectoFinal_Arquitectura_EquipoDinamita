using PuntoMarket.Reportes.Application.Ports;
using PuntoMarket.Reportes.Domain;

namespace PuntoMarket.Reportes.Application.Comprobantes;

/// <summary>
/// Arma el comprobante únicamente con la copia local (Comprobante y ComprobanteLinea): no consulta
/// otra base ni llama a otro servicio.
/// </summary>
public sealed class ComprobanteService(IComprobanteRepository repositorio) : IComprobanteService
{
    // Bolivia está en UTC-4 todo el año (sin horario de verano). Las fechas se guardan en UTC.
    private static readonly TimeSpan DesfaseBolivia = TimeSpan.FromHours(-4);

    public async Task<ComprobanteDto?> ObtenerAsync(int ventaId, CancellationToken cancellationToken = default)
    {
        if (ventaId <= 0) return null;

        var comprobante = await repositorio.ObtenerAsync(ventaId, cancellationToken);
        return comprobante is null ? null : Armar(comprobante);
    }

    public async Task<ComprobanteGeneradoDto?> GenerarAsync(int ventaId, CancellationToken cancellationToken = default)
    {
        var comprobante = await ObtenerAsync(ventaId, cancellationToken);
        return comprobante is null ? null : new ComprobanteGeneradoDto(comprobante.VentaId, comprobante.NroComprobante);
    }

    private static ComprobanteDto Armar(Comprobante c) => new(
        c.VentaId,
        c.NroComprobante,
        ABolivia(c.Fecha),
        c.Cliente.NitCi,
        c.Cliente.RazonSocial,
        c.Estado == EstadoComprobante.Anulada,
        c.MotivoAnulacion,
        AgruparPorProducto(c.Lineas),
        c.Subtotal,
        c.Descuento,
        c.Total,
        c.Total <= MontoEnLetras.MontoMaximo ? MontoEnLetras.Convertir(c.Total) : string.Empty,
        c.Usuario);

    private static DateTime ABolivia(DateTime fecha)
    {
        var utc = fecha.Kind == DateTimeKind.Local ? fecha.ToUniversalTime() : DateTime.SpecifyKind(fecha, DateTimeKind.Utc);
        return DateTime.SpecifyKind(utc + DesfaseBolivia, DateTimeKind.Unspecified);
    }

    private static IReadOnlyList<LineaComprobanteDto> AgruparPorProducto(IReadOnlyList<LineaComprobante> lineas) =>
        lineas
            .GroupBy(fila => (fila.ProductoId, fila.PrecioUnitario))
            .Select(grupo => new LineaComprobanteDto(
                grupo.Sum(fila => fila.Cantidad),
                grupo.First().Descripcion,
                grupo.Key.PrecioUnitario,
                grupo.Sum(fila => fila.Subtotal)))
            .ToList();
}
