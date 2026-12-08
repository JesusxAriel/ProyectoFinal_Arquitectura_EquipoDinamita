using PuntoMarket.Ventas.Application.Eventos;
using PuntoMarket.Ventas.Application.UseCases;
using PuntoMarket.Ventas.Domain;
using PuntoMarket.Ventas.Tests.Aplicacion.Dobles;
using Xunit;

namespace PuntoMarket.Ventas.Tests.Aplicacion;

public class ProcesarStockDescontadoTests
{
    private static StockDescontadoEvento Evento() =>
        new(VentasDePrueba.MensajeId, VentasDePrueba.VentaId, VentasDePrueba.Usuario);

    private sealed record Escenario(
        ProcesarStockDescontado Caso,
        RepositorioVentasFalso Repositorio,
        BitacoraFalsa Bitacora,
        PublicadorDeVentasFalso Publicador,
        MensajesProcesadosFalso Mensajes);

    private static Escenario Preparar(EstadoVenta? estado = EstadoVenta.Pendiente)
    {
        var repositorio = new RepositorioVentasFalso
        {
            VentaEncontrada = estado is null ? null : VentasDePrueba.Con(estado.Value)
        };
        var bitacora = new BitacoraFalsa();
        var publicador = new PublicadorDeVentasFalso();
        var mensajes = new MensajesProcesadosFalso();

        return new Escenario(
            new ProcesarStockDescontado(repositorio, bitacora, publicador, mensajes, new RelojFijo()),
            repositorio, bitacora, publicador, mensajes);
    }

    [Fact]
    public async Task Confirma_la_venta_y_la_marca_en_la_base()
    {
        var escenario = Preparar();

        await escenario.Caso.EjecutarAsync(Evento(), CancellationToken.None);

        var cambio = Assert.Single(escenario.Repositorio.Cambios);
        Assert.Equal(VentasDePrueba.VentaId, cambio.Id);
        Assert.Equal(EstadoVenta.Confirmada, cambio.Estado);
        Assert.Equal(VentasDePrueba.Usuario, cambio.Usuario);
        Assert.Null(cambio.Motivo);
    }

    [Fact]
    public async Task Publica_venta_confirmada_con_todo_lo_que_reportes_necesita()
    {
        var escenario = Preparar();

        await escenario.Caso.EjecutarAsync(Evento(), CancellationToken.None);

        Assert.Equal([RoutingKeysDeVentas.VentaConfirmada], escenario.Publicador.RoutingKeys);
        var evento = escenario.Publicador.Unico<VentaConfirmadaEvento>();
        Assert.Equal(VentasDePrueba.VentaId, evento.VentaId);
        Assert.Equal(VentasDePrueba.Usuario, evento.Usuario);
        Assert.Equal(VentasDePrueba.NroComprobante, evento.NroComprobante);
        Assert.Equal(VentasDePrueba.Instante, evento.Fecha);
        Assert.Equal(VentasDePrueba.IdCliente, evento.Cliente.Id);
        Assert.Equal(VentasDePrueba.NitCi, evento.Cliente.NitCi);
        Assert.Equal(VentasDePrueba.RazonSocial, evento.Cliente.RazonSocial);
        Assert.Equal(19.00m, evento.Subtotal);
        Assert.Equal(0.95m, evento.Descuento);
        Assert.Equal(18.05m, evento.Total);

        var linea = Assert.Single(evento.Lineas);
        Assert.Equal(3, linea.ProductoId);
        Assert.Equal("Arroz 1 kg", linea.Descripcion);
        Assert.Equal(2, linea.Cantidad);
        Assert.Equal(9.50m, linea.PrecioUnitario);
        Assert.Equal(19.00m, linea.Subtotal);
    }

    [Fact]
    public async Task El_mensaje_publicado_lleva_un_identificador_propio_y_deterministico()
    {
        var primero = Preparar();
        var segundo = Preparar();

        await primero.Caso.EjecutarAsync(Evento(), CancellationToken.None);
        await segundo.Caso.EjecutarAsync(Evento(), CancellationToken.None);

        var unoDeDos = primero.Publicador.Unico<VentaConfirmadaEvento>().MensajeId;
        Assert.False(string.IsNullOrWhiteSpace(unoDeDos));
        Assert.NotEqual(VentasDePrueba.MensajeId, unoDeDos);
        Assert.Equal(unoDeDos, segundo.Publicador.Unico<VentaConfirmadaEvento>().MensajeId);
    }

    [Fact]
    public async Task Registra_en_la_bitacora_el_descuento_de_stock_y_la_confirmacion()
    {
        var escenario = Preparar();

        await escenario.Caso.EjecutarAsync(Evento(), CancellationToken.None);

        Assert.Equal([PasosDeLaSaga.StockDescontado, PasosDeLaSaga.VentaConfirmada], escenario.Bitacora.Pasos);
        Assert.All(escenario.Bitacora.Registros, registro =>
        {
            Assert.Equal(EstadosDelPaso.Exitoso, registro.Estado);
            Assert.Equal(VentasDePrueba.Usuario, registro.Usuario);
        });
    }

    [Fact]
    public async Task Marca_el_mensaje_como_procesado()
    {
        var escenario = Preparar();

        await escenario.Caso.EjecutarAsync(Evento(), CancellationToken.None);

        Assert.Equal(VentasDePrueba.MensajeId, Assert.Single(escenario.Mensajes.Marcados));
    }

    [Fact]
    public async Task El_mismo_mensaje_dos_veces_no_publica_ni_confirma_dos_veces()
    {
        var escenario = Preparar();

        await escenario.Caso.EjecutarAsync(Evento(), CancellationToken.None);
        await escenario.Caso.EjecutarAsync(Evento(), CancellationToken.None);

        Assert.Single(escenario.Publicador.Publicados);
        Assert.Single(escenario.Repositorio.Cambios);
        Assert.Equal(2, escenario.Bitacora.Registros.Count);
    }

    [Fact]
    public async Task Un_mensaje_ya_procesado_no_toca_la_venta()
    {
        var escenario = Preparar();
        escenario.Mensajes.Procesados.Add(VentasDePrueba.MensajeId);

        await escenario.Caso.EjecutarAsync(Evento(), CancellationToken.None);

        Assert.Empty(escenario.Repositorio.IdsConsultados);
        Assert.Empty(escenario.Publicador.Publicados);
        Assert.Empty(escenario.Bitacora.Registros);
    }

    [Theory]
    [InlineData(EstadoVenta.Anulada)]
    [InlineData(EstadoVenta.Cancelada)]
    public async Task Si_la_venta_ya_esta_cerrada_solo_marca_el_mensaje(EstadoVenta estado)
    {
        var escenario = Preparar(estado);

        await escenario.Caso.EjecutarAsync(Evento(), CancellationToken.None);

        Assert.Empty(escenario.Publicador.Publicados);
        Assert.Equal(0, escenario.Publicador.Intentos);
        Assert.Empty(escenario.Repositorio.Cambios);
        Assert.Empty(escenario.Bitacora.Registros);
        Assert.Equal(VentasDePrueba.MensajeId, Assert.Single(escenario.Mensajes.Marcados));
    }

    [Fact]
    public async Task Si_la_publicacion_falla_no_marca_el_mensaje_para_que_el_consumidor_reintente()
    {
        var escenario = Preparar();
        escenario.Publicador.ExcepcionAlPublicar = new InvalidOperationException("RabbitMQ no responde.");

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => escenario.Caso.EjecutarAsync(Evento(), CancellationToken.None));

        Assert.Empty(escenario.Mensajes.Marcados);
        Assert.Empty(escenario.Publicador.Publicados);
        Assert.Single(escenario.Repositorio.Cambios);
        Assert.Equal(2, escenario.Bitacora.Registros.Count);
    }

    [Fact]
    public async Task Al_reintentar_una_venta_ya_confirmada_vuelve_a_publicar_y_recien_marca()
    {
        var escenario = Preparar(EstadoVenta.Confirmada);

        await escenario.Caso.EjecutarAsync(Evento(), CancellationToken.None);

        Assert.Equal([RoutingKeysDeVentas.VentaConfirmada], escenario.Publicador.RoutingKeys);
        Assert.Equal(VentasDePrueba.MensajeId, Assert.Single(escenario.Mensajes.Marcados));
        Assert.Empty(escenario.Repositorio.Cambios);
        Assert.Empty(escenario.Bitacora.Registros);
    }

    [Fact]
    public async Task El_reintento_repite_el_mismo_mensaje_para_que_reportes_no_duplique()
    {
        var falla = Preparar();
        falla.Publicador.ExcepcionAlPublicar = new InvalidOperationException("RabbitMQ no responde.");
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => falla.Caso.EjecutarAsync(Evento(), CancellationToken.None));

        var reintento = Preparar(EstadoVenta.Confirmada);
        await reintento.Caso.EjecutarAsync(Evento(), CancellationToken.None);

        var exitoso = Preparar();
        await exitoso.Caso.EjecutarAsync(Evento(), CancellationToken.None);

        Assert.Equal(
            exitoso.Publicador.Unico<VentaConfirmadaEvento>().MensajeId,
            reintento.Publicador.Unico<VentaConfirmadaEvento>().MensajeId);
    }

    [Fact]
    public async Task Si_la_venta_no_existe_lo_deja_en_la_bitacora_y_no_publica()
    {
        var escenario = Preparar(estado: null);

        await escenario.Caso.EjecutarAsync(Evento(), CancellationToken.None);

        var registro = Assert.Single(escenario.Bitacora.Registros);
        Assert.Equal(PasosDeLaSaga.StockDescontado, registro.Paso);
        Assert.Equal(EstadosDelPaso.Fallido, registro.Estado);
        Assert.Equal(MensajesDeVenta.VentaNoEncontrada, registro.Detalle);
        Assert.Empty(escenario.Publicador.Publicados);
        Assert.Equal(VentasDePrueba.MensajeId, Assert.Single(escenario.Mensajes.Marcados));
    }
}
