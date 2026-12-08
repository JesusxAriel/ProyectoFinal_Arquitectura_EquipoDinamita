using PuntoMarket.Ventas.Application.Eventos;
using PuntoMarket.Ventas.Application.UseCases;
using PuntoMarket.Ventas.Domain;
using PuntoMarket.Ventas.Tests.Aplicacion.Dobles;
using Xunit;

namespace PuntoMarket.Ventas.Tests.Aplicacion;

public class AnularVentaTests
{
    private const string Motivo = "Error de digitación";

    private sealed record Escenario(
        AnularVenta Caso,
        RepositorioVentasFalso Repositorio,
        BitacoraFalsa Bitacora,
        PublicadorDeVentasFalso Publicador);

    private static Escenario Preparar(EstadoVenta? estado = EstadoVenta.Confirmada)
    {
        var repositorio = new RepositorioVentasFalso
        {
            VentaEncontrada = estado is null ? null : VentasDePrueba.Con(estado.Value)
        };
        var bitacora = new BitacoraFalsa();
        var publicador = new PublicadorDeVentasFalso();

        return new Escenario(
            new AnularVenta(repositorio, bitacora, publicador, new RelojFijo()),
            repositorio, bitacora, publicador);
    }

    [Fact]
    public async Task Anula_una_venta_confirmada_y_la_marca_en_la_base()
    {
        var escenario = Preparar();

        var resultado = await escenario.Caso.EjecutarAsync(
            VentasDePrueba.VentaId, Motivo, VentasDePrueba.Usuario, CancellationToken.None);

        Assert.True(resultado.IsOk);
        var cambio = Assert.Single(escenario.Repositorio.Cambios);
        Assert.Equal(VentasDePrueba.VentaId, cambio.Id);
        Assert.Equal(EstadoVenta.Anulada, cambio.Estado);
        Assert.Equal(VentasDePrueba.Usuario, cambio.Usuario);
        Assert.Equal(Motivo, cambio.Motivo);
    }

    [Fact]
    public async Task Publica_venta_anulada_con_las_lineas_para_que_productos_restaure_el_stock()
    {
        var escenario = Preparar();

        await escenario.Caso.EjecutarAsync(
            VentasDePrueba.VentaId, Motivo, VentasDePrueba.Usuario, CancellationToken.None);

        Assert.Equal([RoutingKeysDeVentas.VentaAnulada], escenario.Publicador.RoutingKeys);
        var evento = escenario.Publicador.Unico<VentaAnuladaEvento>();
        Assert.Equal(VentasDePrueba.VentaId, evento.VentaId);
        Assert.Equal(VentasDePrueba.Usuario, evento.Usuario);
        Assert.Equal(Motivo, evento.Motivo);
        Assert.False(string.IsNullOrWhiteSpace(evento.MensajeId));
        Assert.Equal([(3, 2)], evento.Lineas.Select(linea => (linea.ProductoId, linea.Cantidad)));
    }

    [Fact]
    public async Task Registra_la_anulacion_en_la_bitacora_con_su_motivo()
    {
        var escenario = Preparar();

        await escenario.Caso.EjecutarAsync(
            VentasDePrueba.VentaId, Motivo, VentasDePrueba.Usuario, CancellationToken.None);

        var registro = Assert.Single(escenario.Bitacora.Registros);
        Assert.Equal(PasosDeLaSaga.VentaAnulada, registro.Paso);
        Assert.Equal(EstadosDelPaso.Exitoso, registro.Estado);
        Assert.Equal(VentasDePrueba.Usuario, registro.Usuario);
        Assert.Equal(Motivo, registro.Detalle);
    }

    [Fact]
    public async Task Recorta_el_motivo_antes_de_guardarlo_y_de_publicarlo()
    {
        var escenario = Preparar();

        await escenario.Caso.EjecutarAsync(
            VentasDePrueba.VentaId, $"   {Motivo}   ", VentasDePrueba.Usuario, CancellationToken.None);

        Assert.Equal(Motivo, Assert.Single(escenario.Repositorio.Cambios).Motivo);
        Assert.Equal(Motivo, escenario.Publicador.Unico<VentaAnuladaEvento>().Motivo);
    }

    [Theory]
    [InlineData(EstadoVenta.Pendiente)]
    [InlineData(EstadoVenta.Anulada)]
    [InlineData(EstadoVenta.Cancelada)]
    public async Task Solo_se_anula_una_venta_confirmada(EstadoVenta estado)
    {
        var escenario = Preparar(estado);

        var resultado = await escenario.Caso.EjecutarAsync(
            VentasDePrueba.VentaId, Motivo, VentasDePrueba.Usuario, CancellationToken.None);

        Assert.True(resultado.IsFail);
        Assert.Equal(Venta.SoloConfirmadaSeAnula, resultado.Error);
        Assert.Equal(ErrorType.Conflicto, resultado.ErrorType);
        Assert.Empty(escenario.Repositorio.Cambios);
        Assert.Empty(escenario.Publicador.Publicados);
        Assert.Empty(escenario.Bitacora.Registros);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Sin_motivo_no_se_anula(string? motivo)
    {
        var escenario = Preparar();

        var resultado = await escenario.Caso.EjecutarAsync(
            VentasDePrueba.VentaId, motivo!, VentasDePrueba.Usuario, CancellationToken.None);

        Assert.True(resultado.IsFail);
        Assert.Empty(escenario.Repositorio.Cambios);
        Assert.Empty(escenario.Publicador.Publicados);
    }

    [Fact]
    public async Task Exige_el_usuario_de_la_operacion()
    {
        var escenario = Preparar();

        var resultado = await escenario.Caso.EjecutarAsync(
            VentasDePrueba.VentaId, Motivo, "   ", CancellationToken.None);

        Assert.True(resultado.IsFail);
        Assert.Empty(escenario.Repositorio.Cambios);
    }

    [Fact]
    public async Task Una_venta_que_no_existe_avisa_con_su_mensaje()
    {
        var escenario = Preparar(estado: null);

        var resultado = await escenario.Caso.EjecutarAsync(
            99, Motivo, VentasDePrueba.Usuario, CancellationToken.None);

        Assert.True(resultado.IsFail);
        Assert.Equal(MensajesDeVenta.VentaNoEncontrada, resultado.Error);
        Assert.Equal(ErrorType.NoEncontrado, resultado.ErrorType);
        Assert.Empty(escenario.Publicador.Publicados);
    }
}
