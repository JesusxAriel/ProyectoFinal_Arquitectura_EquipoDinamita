using PuntoMarket.Ventas.Application.Eventos;
using PuntoMarket.Ventas.Application.Ports;
using PuntoMarket.Ventas.Application.Ports.Comunes;
using PuntoMarket.Ventas.Domain;

namespace PuntoMarket.Ventas.Application.UseCases;

public sealed class AnularVenta(
    IVentaRepository repositorio,
    IBitacoraSagaRepository bitacora,
    IEventPublisher publicador,
    IReloj reloj) : IAnularVenta
{
    public async Task<Result> EjecutarAsync(int ventaId, string motivo, string usuario, CancellationToken ct)
    {
        var venta = await repositorio.ObtenerAsync(ventaId, ct);
        if (venta is null)
            return Result.Fail(MensajesDeVenta.VentaNoEncontrada, ErrorType.NoEncontrado);

        var anulacion = venta.Anular(motivo, usuario, reloj.Ahora);
        if (anulacion.IsFail)
            return anulacion;

        var motivoRegistrado = venta.MotivoAnulacion ?? "";

        await repositorio.CambiarEstadoAsync(venta.Id, venta.Estado, usuario, motivoRegistrado, ct);

        await bitacora.RegistrarAsync(venta.Id, PasosDeLaSaga.VentaAnulada, EstadosDelPaso.Exitoso,
            usuario, motivoRegistrado, ct);

        await publicador.PublicarAsync(
            RoutingKeysDeVentas.VentaAnulada,
            new VentaAnuladaEvento(
                IdentificadorDeMensaje.Nuevo(), venta.Id, usuario, motivoRegistrado, LineasParaProductos.De(venta)),
            ct);

        return Result.Ok();
    }
}
