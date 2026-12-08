using PuntoMarket.Ventas.Application.Eventos;
using PuntoMarket.Ventas.Application.Ports;
using PuntoMarket.Ventas.Application.Ports.Comunes;
using PuntoMarket.Ventas.Domain;

namespace PuntoMarket.Ventas.Application.UseCases;

public sealed class ProcesarStockDescontado(
    IVentaRepository repositorio,
    IBitacoraSagaRepository bitacora,
    IEventPublisher publicador,
    IMensajesProcesadosRepository mensajesProcesados,
    IReloj reloj) : IProcesarStockDescontado
{
    public async Task EjecutarAsync(StockDescontadoEvento evento, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(evento);

        if (await mensajesProcesados.YaProcesadoAsync(evento.MensajeId, ct))
            return;

        var venta = await repositorio.ObtenerAsync(evento.VentaId, ct);
        if (venta is null)
        {
            await bitacora.RegistrarAsync(evento.VentaId, PasosDeLaSaga.StockDescontado, EstadosDelPaso.Fallido,
                evento.Usuario, MensajesDeVenta.VentaNoEncontrada, ct);
            await mensajesProcesados.MarcarAsync(evento.MensajeId, ct);
            return;
        }

        if (venta.Estado == EstadoVenta.Pendiente)
        {
            if (venta.Confirmar(evento.Usuario, reloj.Ahora).IsFail)
            {
                await mensajesProcesados.MarcarAsync(evento.MensajeId, ct);
                return;
            }

            await repositorio.CambiarEstadoAsync(venta.Id, venta.Estado, evento.Usuario, motivo: null, ct);

            await bitacora.RegistrarAsync(venta.Id, PasosDeLaSaga.StockDescontado, EstadosDelPaso.Exitoso,
                evento.Usuario, detalle: null, ct);
            await bitacora.RegistrarAsync(venta.Id, PasosDeLaSaga.VentaConfirmada, EstadosDelPaso.Exitoso,
                evento.Usuario, venta.NroComprobante, ct);
        }
        else if (venta.Estado != EstadoVenta.Confirmada)
        {
            await mensajesProcesados.MarcarAsync(evento.MensajeId, ct);
            return;
        }

        await publicador.PublicarAsync(RoutingKeysDeVentas.VentaConfirmada, Confirmada(venta, evento), ct);

        await mensajesProcesados.MarcarAsync(evento.MensajeId, ct);
    }

    private static VentaConfirmadaEvento Confirmada(Venta venta, StockDescontadoEvento evento) =>
        new(IdentificadorDeMensaje.Derivado(evento.MensajeId, RoutingKeysDeVentas.VentaConfirmada),
            venta.Id,
            evento.Usuario,
            venta.NroComprobante,
            venta.Fecha,
            new ClienteEvento(venta.IdCliente, venta.NitCiCliente, venta.RazonSocialCliente),
            venta.Lineas.Select(linea => new LineaConfirmadaEvento(
                linea.ProductoId, linea.Descripcion, linea.Cantidad, linea.PrecioUnitario, linea.Subtotal)).ToArray(),
            venta.Subtotal,
            venta.Descuento,
            venta.Total);
}
