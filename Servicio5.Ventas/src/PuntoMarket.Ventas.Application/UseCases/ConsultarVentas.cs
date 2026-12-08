using PuntoMarket.Ventas.Application.Dtos;
using PuntoMarket.Ventas.Application.Ports;
using PuntoMarket.Ventas.Domain;
using PuntoMarket.Ventas.Domain.Descuentos;

namespace PuntoMarket.Ventas.Application.UseCases;

public sealed class ConsultarVentas(IVentaRepository repositorio) : IConsultarVentas
{
    public async Task<Result<PaginaResultado<VentaResumenDto>>> ListarAsync(
        ListarVentasQuery consulta,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(consulta);

        var pagina = await repositorio.ListarAsync(consulta, ct);

        return Result<PaginaResultado<VentaResumenDto>>.Ok(pagina);
    }

    public async Task<Result<VentaDetalleDto>> ObtenerAsync(int ventaId, CancellationToken ct)
    {
        var venta = await repositorio.ObtenerAsync(ventaId, ct);

        return venta is null
            ? Result<VentaDetalleDto>.Fail(MensajesDeVenta.VentaNoEncontrada, ErrorType.NoEncontrado)
            : Result<VentaDetalleDto>.Ok(Detalle(venta));
    }

    private static VentaDetalleDto Detalle(Venta venta) =>
        new(venta.Id,
            venta.NroComprobante,
            venta.Fecha,
            venta.IdCliente,
            venta.RazonSocialCliente,
            venta.Subtotal,
            venta.Descuento,
            venta.Total,
            venta.Estado.ToString(),
            venta.UsuarioCreacion,
            venta.MotivoAnulacion,
            venta.Lineas.Select(linea => new LineaVentaDto(
                linea.ProductoId, linea.Descripcion, linea.Cantidad, linea.PrecioUnitario, linea.Subtotal)).ToArray(),
            venta.NitCiCliente,
            venta.UsuarioAnulacion,
            venta.FechaAnulacion,
            TextoDeDescuento.DeVenta(venta.Subtotal, venta.Descuento));
}
