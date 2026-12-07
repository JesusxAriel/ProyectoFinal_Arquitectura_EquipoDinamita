using PuntoMarket.Productos.Application.Eventos;
using PuntoMarket.Productos.Application.Ports.In;
using PuntoMarket.Productos.Application.Ports.Out;
using PuntoMarket.Productos.Domain;

namespace PuntoMarket.Productos.Application.UseCases;

/// <summary>Restaura stock antes de marcar el mensaje; ambas operaciones no son atómicas entre sí.</summary>
public sealed class ProcesarVentaAnulada : IProcesarVentaAnulada
{
    private readonly IStockRepository stock;
    private readonly IMensajesProcesadosRepository mensajes;

    public ProcesarVentaAnulada(IStockRepository stock, IMensajesProcesadosRepository mensajes)
    {
        ArgumentNullException.ThrowIfNull(stock);
        ArgumentNullException.ThrowIfNull(mensajes);
        this.stock = stock;
        this.mensajes = mensajes;
    }

    public async Task<Result> EjecutarAsync(VentaAnuladaEvento evento, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var validacion = ValidacionEventosVenta.Validar(evento);
        if (validacion.IsFailure) return validacion;
        var procesado = await mensajes.YaProcesadoAsync(evento.MensajeId, ct);
        ct.ThrowIfCancellationRequested();
        if (procesado) return Result.Success();
        var lineas = evento.Lineas.Select(linea => new LineaStock(linea.ProductoId, linea.Cantidad)).ToArray();
        await stock.RestaurarAsync(lineas, ct);
        ct.ThrowIfCancellationRequested();
        await mensajes.MarcarAsync(evento.MensajeId, ct);
        ct.ThrowIfCancellationRequested();
        return Result.Success();
    }
}
