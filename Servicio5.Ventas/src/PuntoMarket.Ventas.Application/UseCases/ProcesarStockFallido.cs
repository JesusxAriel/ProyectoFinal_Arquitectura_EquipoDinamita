using PuntoMarket.Ventas.Application.Eventos;
using PuntoMarket.Ventas.Application.Ports;
using PuntoMarket.Ventas.Application.Ports.Comunes;
using PuntoMarket.Ventas.Domain;

namespace PuntoMarket.Ventas.Application.UseCases;

public sealed class ProcesarStockFallido(
    IVentaRepository repositorio,
    IBitacoraSagaRepository bitacora,
    IMensajesProcesadosRepository mensajesProcesados,
    IReloj reloj) : IProcesarStockFallido
{
    public async Task EjecutarAsync(StockFallidoEvento evento, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(evento);

        if (await mensajesProcesados.YaProcesadoAsync(evento.MensajeId, ct))
            return;

        var venta = await repositorio.ObtenerAsync(evento.VentaId, ct);
        if (venta is null)
        {
            await bitacora.RegistrarAsync(evento.VentaId, PasosDeLaSaga.StockFallido, EstadosDelPaso.Fallido,
                evento.Usuario, MensajesDeVenta.VentaNoEncontrada, ct);
            await mensajesProcesados.MarcarAsync(evento.MensajeId, ct);
            return;
        }

        if (venta.Cancelar(evento.Usuario, reloj.Ahora).IsFail)
        {
            await mensajesProcesados.MarcarAsync(evento.MensajeId, ct);
            return;
        }

        await repositorio.CambiarEstadoAsync(venta.Id, venta.Estado, evento.Usuario, MotivoDeCancelacion(evento.Motivo), ct);

        await bitacora.RegistrarAsync(venta.Id, PasosDeLaSaga.StockFallido, EstadosDelPaso.Fallido,
            evento.Usuario, evento.Motivo, ct);
        await bitacora.RegistrarAsync(venta.Id, PasosDeLaSaga.VentaCancelada, EstadosDelPaso.Compensado,
            evento.Usuario, detalle: null, ct);

        await mensajesProcesados.MarcarAsync(evento.MensajeId, ct);
    }

    private static string MotivoDeCancelacion(string motivo)
    {
        var texto = ValidacionesVenta.Normalizar(motivo);
        return texto.Length > ValidacionesVenta.LongitudMaximaMotivo
            ? texto[..ValidacionesVenta.LongitudMaximaMotivo]
            : texto;
    }
}
