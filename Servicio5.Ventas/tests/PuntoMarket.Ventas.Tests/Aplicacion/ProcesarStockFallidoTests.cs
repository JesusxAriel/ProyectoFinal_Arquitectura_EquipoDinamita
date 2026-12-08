using PuntoMarket.Ventas.Application.Eventos;
using PuntoMarket.Ventas.Application.Ports;
using PuntoMarket.Ventas.Application.UseCases;
using PuntoMarket.Ventas.Domain;
using PuntoMarket.Ventas.Tests.Aplicacion.Dobles;
using Xunit;

namespace PuntoMarket.Ventas.Tests.Aplicacion;

public class ProcesarStockFallidoTests
{
    private const string Motivo = "Stock insuficiente del producto 7.";

    private static StockFallidoEvento Evento() =>
        new(VentasDePrueba.MensajeId, VentasDePrueba.VentaId, VentasDePrueba.Usuario, Motivo);

    private sealed record Escenario(
        ProcesarStockFallido Caso,
        RepositorioVentasFalso Repositorio,
        BitacoraFalsa Bitacora,
        MensajesProcesadosFalso Mensajes);

    private static Escenario Preparar(EstadoVenta? estado = EstadoVenta.Pendiente)
    {
        var repositorio = new RepositorioVentasFalso
        {
            VentaEncontrada = estado is null ? null : VentasDePrueba.Con(estado.Value)
        };
        var bitacora = new BitacoraFalsa();
        var mensajes = new MensajesProcesadosFalso();

        return new Escenario(
            new ProcesarStockFallido(repositorio, bitacora, mensajes, new RelojFijo()),
            repositorio, bitacora, mensajes);
    }

    [Fact]
    public async Task Cancela_la_venta_y_la_marca_en_la_base()
    {
        var escenario = Preparar();

        await escenario.Caso.EjecutarAsync(Evento(), CancellationToken.None);

        var cambio = Assert.Single(escenario.Repositorio.Cambios);
        Assert.Equal(VentasDePrueba.VentaId, cambio.Id);
        Assert.Equal(EstadoVenta.Cancelada, cambio.Estado);
        Assert.Equal(VentasDePrueba.Usuario, cambio.Usuario);
        Assert.Equal(Motivo, cambio.Motivo);
    }

    [Fact]
    public async Task Recorta_el_motivo_al_largo_que_admite_la_base()
    {
        var escenario = Preparar();
        var evento = new StockFallidoEvento(
            VentasDePrueba.MensajeId, VentasDePrueba.VentaId, VentasDePrueba.Usuario, new string('x', 300));

        await escenario.Caso.EjecutarAsync(evento, CancellationToken.None);

        Assert.Equal(new string('x', 255), Assert.Single(escenario.Repositorio.Cambios).Motivo);
    }

    [Fact]
    public async Task Guarda_el_motivo_del_stock_en_la_bitacora_y_compensa_la_venta()
    {
        var escenario = Preparar();

        await escenario.Caso.EjecutarAsync(Evento(), CancellationToken.None);

        Assert.Equal([PasosDeLaSaga.StockFallido, PasosDeLaSaga.VentaCancelada], escenario.Bitacora.Pasos);
        Assert.Collection(
            escenario.Bitacora.Registros,
            primero =>
            {
                Assert.Equal(EstadosDelPaso.Fallido, primero.Estado);
                Assert.Equal(Motivo, primero.Detalle);
                Assert.Equal(VentasDePrueba.Usuario, primero.Usuario);
            },
            segundo =>
            {
                Assert.Equal(EstadosDelPaso.Compensado, segundo.Estado);
                Assert.Equal(VentasDePrueba.Usuario, segundo.Usuario);
            });
    }

    [Fact]
    public void No_depende_del_publicador_porque_la_saga_termina_aqui()
    {
        var parametros = typeof(ProcesarStockFallido).GetConstructors().Single().GetParameters();

        Assert.DoesNotContain(typeof(IEventPublisher), parametros.Select(parametro => parametro.ParameterType));
    }

    [Fact]
    public async Task Marca_el_mensaje_como_procesado()
    {
        var escenario = Preparar();

        await escenario.Caso.EjecutarAsync(Evento(), CancellationToken.None);

        Assert.Equal(VentasDePrueba.MensajeId, Assert.Single(escenario.Mensajes.Marcados));
    }

    [Fact]
    public async Task El_mismo_mensaje_dos_veces_no_cancela_dos_veces()
    {
        var escenario = Preparar();

        await escenario.Caso.EjecutarAsync(Evento(), CancellationToken.None);
        await escenario.Caso.EjecutarAsync(Evento(), CancellationToken.None);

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
        Assert.Empty(escenario.Bitacora.Registros);
    }

    [Theory]
    [InlineData(EstadoVenta.Confirmada)]
    [InlineData(EstadoVenta.Anulada)]
    [InlineData(EstadoVenta.Cancelada)]
    public async Task Si_la_venta_ya_no_esta_pendiente_solo_marca_el_mensaje(EstadoVenta estado)
    {
        var escenario = Preparar(estado);

        await escenario.Caso.EjecutarAsync(Evento(), CancellationToken.None);

        Assert.Empty(escenario.Repositorio.Cambios);
        Assert.Empty(escenario.Bitacora.Registros);
        Assert.Equal(VentasDePrueba.MensajeId, Assert.Single(escenario.Mensajes.Marcados));
    }

    [Fact]
    public async Task Si_la_venta_no_existe_lo_deja_en_la_bitacora()
    {
        var escenario = Preparar(estado: null);

        await escenario.Caso.EjecutarAsync(Evento(), CancellationToken.None);

        var registro = Assert.Single(escenario.Bitacora.Registros);
        Assert.Equal(PasosDeLaSaga.StockFallido, registro.Paso);
        Assert.Equal(MensajesDeVenta.VentaNoEncontrada, registro.Detalle);
        Assert.Equal(VentasDePrueba.MensajeId, Assert.Single(escenario.Mensajes.Marcados));
    }
}
