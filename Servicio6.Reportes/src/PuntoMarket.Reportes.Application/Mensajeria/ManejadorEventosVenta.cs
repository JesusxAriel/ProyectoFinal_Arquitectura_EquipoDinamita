using PuntoMarket.Reportes.Application.Ports;
using PuntoMarket.Reportes.Domain;

namespace PuntoMarket.Reportes.Application.Mensajeria;

public enum ResultadoMensaje
{
    Procesado,

    Duplicado,

    Invalido,

    Pendiente
}

public interface IManejadorEventosVenta
{
    Task<ResultadoMensaje> ManejarAsync(VentaConfirmadaEvento evento, CancellationToken ct);
    Task<ResultadoMensaje> ManejarAsync(VentaAnuladaEvento evento, CancellationToken ct);
}

public sealed class ManejadorEventosVenta(IComprobanteRepository comprobantes, IMensajesProcesadosRepository procesados,
    TimeProvider? reloj = null) : IManejadorEventosVenta
{
    private readonly TimeProvider reloj = reloj ?? TimeProvider.System;

    public async Task<ResultadoMensaje> ManejarAsync(VentaConfirmadaEvento evento, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(evento.MensajeId)) return ResultadoMensaje.Invalido;
        if (await procesados.YaProcesadoAsync(evento.MensajeId, ct)) return ResultadoMensaje.Duplicado;

        var lineas = evento.Lineas?.Select(l => new LineaComprobante(l.ProductoId, l.Descripcion, l.Cantidad, l.PrecioUnitario, l.Subtotal)).ToList();
        var cliente = evento.Cliente is null ? null : new ClienteComprobante(evento.Cliente.Id, evento.Cliente.NitCi, evento.Cliente.RazonSocial);
        var creado = Comprobante.Crear(evento.VentaId, evento.NroComprobante, evento.Fecha, evento.Usuario, cliente,
            lineas, evento.Subtotal, evento.Descuento, evento.Total);
        if (creado.IsFail) return ResultadoMensaje.Invalido;

        creado.Value.RegistrarGeneracion(creado.Value.Usuario, reloj.GetUtcNow().UtcDateTime);
        await comprobantes.GuardarAsync(creado.Value, ct);
        await procesados.MarcarAsync(evento.MensajeId, ct);
        return ResultadoMensaje.Procesado;
    }

    public async Task<ResultadoMensaje> ManejarAsync(VentaAnuladaEvento evento, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(evento.MensajeId) || string.IsNullOrWhiteSpace(evento.Motivo)) return ResultadoMensaje.Invalido;
        if (await procesados.YaProcesadoAsync(evento.MensajeId, ct)) return ResultadoMensaje.Duplicado;

        if (!await comprobantes.MarcarAnuladoAsync(evento.VentaId, evento.Motivo.Trim(), evento.Usuario ?? string.Empty,
                reloj.GetUtcNow().UtcDateTime, ct))
            return ResultadoMensaje.Pendiente;

        await procesados.MarcarAsync(evento.MensajeId, ct);
        return ResultadoMensaje.Procesado;
    }
}
