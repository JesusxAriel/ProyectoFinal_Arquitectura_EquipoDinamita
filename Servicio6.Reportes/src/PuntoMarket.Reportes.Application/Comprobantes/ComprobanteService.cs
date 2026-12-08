using PuntoMarket.Reportes.Application.Ports;
using PuntoMarket.Reportes.Domain;

namespace PuntoMarket.Reportes.Application.Comprobantes;

public sealed class ComprobanteService(IComprobanteRepository repositorio, TimeProvider? reloj = null) : IComprobanteService
{
    private readonly TimeProvider reloj = reloj ?? TimeProvider.System;

    public async Task<ComprobanteDto?> ObtenerAsync(int ventaId, CancellationToken cancellationToken = default)
    {
        if (ventaId <= 0) return null;

        var comprobante = await repositorio.ObtenerAsync(ventaId, cancellationToken);
        return comprobante is null ? null : Armar(comprobante);
    }

    public async Task<ComprobanteGeneradoDto?> GenerarAsync(int ventaId, string usuario,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(usuario);
        var comprobante = await ObtenerAsync(ventaId, cancellationToken);
        if (comprobante is null) return null;

        await repositorio.RegistrarGeneracionAsync(ventaId, usuario, reloj.GetUtcNow().UtcDateTime, cancellationToken);
        return new ComprobanteGeneradoDto(comprobante.VentaId, comprobante.NroComprobante);
    }

    private static ComprobanteDto Armar(Comprobante c) => new(
        c.VentaId,
        c.NroComprobante,
        HoraBolivia.DesdeUtc(c.Fecha),
        c.Cliente.NitCi,
        c.Cliente.RazonSocial,
        c.Estado == EstadoComprobante.Anulada,
        c.MotivoAnulacion,
        AgruparPorProducto(c.Lineas),
        c.Subtotal,
        c.Descuento,
        c.Total,
        c.Total <= MontoEnLetras.MontoMaximo ? MontoEnLetras.Convertir(c.Total) : string.Empty,
        c.Usuario,
        c.GeneradoPor ?? c.Usuario,
        HoraBolivia.DesdeUtc(c.GeneradoEn ?? c.Fecha));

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
