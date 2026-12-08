using PuntoMarket.Ventas.Application.Eventos;
using PuntoMarket.Ventas.Application.Ports;
using PuntoMarket.Ventas.Application.Ports.Comunes;
using PuntoMarket.Ventas.Domain;
using PuntoMarket.Ventas.Domain.Descuentos;

namespace PuntoMarket.Ventas.Application.UseCases;

public sealed class CrearVenta(
    IVentaRepository repositorio,
    IClientesClient clientes,
    IBitacoraSagaRepository bitacora,
    IEventPublisher publicador,
    IReloj reloj) : ICrearVenta
{
    public async Task<Result<VentaCreadaDto>> EjecutarAsync(
        CrearVentaCommand comando,
        string usuario,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(comando);

        var cliente = await clientes.ObtenerActivoAsync(comando.IdCliente, ct);
        if (cliente.IsFail)
            return Result<VentaCreadaDto>.Fail(cliente.Error, cliente.ErrorType);

        var lineas = Convertir(comando.Lineas);
        var estrategia = SelectorDeEstrategia.Para(Venta.CalcularSubtotal(lineas));

        var creacion = Venta.Crear(
            comando.IdCliente,
            cliente.Value.NitCi,
            cliente.Value.RazonSocial,
            lineas,
            estrategia,
            usuario,
            reloj.Ahora);

        if (creacion.IsFail)
            return Result<VentaCreadaDto>.Fail(creacion.Error);

        var venta = creacion.Value;
        var ventaId = await repositorio.CrearPendienteAsync(venta, ct);
        if (ventaId <= 0)
            return Result<VentaCreadaDto>.Fail(MensajesDeVenta.VentaNoGuardada);

        await bitacora.RegistrarAsync(
            ventaId, PasosDeLaSaga.VentaRegistrada, EstadosDelPaso.Exitoso, usuario, venta.NroComprobante, ct);
        await bitacora.RegistrarAsync(
            ventaId, PasosDeLaSaga.StockSolicitado, EstadosDelPaso.Iniciado, usuario, detalle: null, ct);

        await publicador.PublicarAsync(
            RoutingKeysDeVentas.VentaCreada,
            new VentaCreadaEvento(IdentificadorDeMensaje.Nuevo(), ventaId, usuario, LineasParaProductos.De(venta)),
            ct);

        return Result<VentaCreadaDto>.Ok(
            new VentaCreadaDto(ventaId, venta.NroComprobante, venta.Estado.ToString()));
    }

    private static IReadOnlyList<NuevaLineaVenta>? Convertir(IReadOnlyList<LineaVentaCommand>? lineas) =>
        lineas?.Select(linea => linea is null
                ? new NuevaLineaVenta(0, null, 0, decimal.Zero)
                : new NuevaLineaVenta(linea.ProductoId, linea.Descripcion, linea.Cantidad, linea.PrecioUnitario))
            .ToArray();
}
