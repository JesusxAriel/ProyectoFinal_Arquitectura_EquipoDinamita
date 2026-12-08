using PuntoMarket.Reportes.Application.Mensajeria;
using PuntoMarket.Reportes.Domain;
using PuntoMarket.Reportes.Tests.Fakes;
using Xunit;

namespace PuntoMarket.Reportes.Tests.Mensajeria;

public class ManejadorEventosVentaTests
{
    private readonly FakeComprobanteRepository _comprobantes = new();
    private readonly FakeMensajesProcesadosRepository _procesados = new();
    private readonly ManejadorEventosVenta _manejador;

    public ManejadorEventosVentaTests() => _manejador = new ManejadorEventosVenta(_comprobantes, _procesados);

    internal static VentaConfirmadaEvento Confirmada(string mensajeId = "m-1", int ventaId = 12) => new(
        mensajeId, ventaId, "jperez", "V-20261208-0012", new DateTime(2026, 12, 8, 10, 30, 0, DateTimeKind.Utc),
        new ClienteEvento(4, "1234567", "Juan Pérez"),
        [new LineaConfirmadaEvento(3, "Arroz 1 kg", 2, 9.50m, 19.00m)], 19.00m, 0.95m, 18.05m);

    internal static VentaAnuladaEvento Anulada(string mensajeId = "m-2", int ventaId = 12) =>
        new(mensajeId, ventaId, "jperez", "Error de digitación", [new LineaEvento(3, 2)]);

    [Fact]
    public async Task Confirmada_guarda_el_comprobante_con_sus_lineas_y_marca_el_mensaje()
    {
        var r = await _manejador.ManejarAsync(Confirmada(), CancellationToken.None);

        Assert.Equal(ResultadoMensaje.Procesado, r);
        var guardado = await _comprobantes.ObtenerAsync(12, CancellationToken.None);
        Assert.NotNull(guardado);
        Assert.Equal("V-20261208-0012", guardado!.NroComprobante);
        Assert.Equal("Juan Pérez", guardado.Cliente.RazonSocial);
        Assert.Equal(18.05m, guardado.Total);
        Assert.Single(guardado.Lineas);
        Assert.Equal(EstadoComprobante.Confirmada, guardado.Estado);
        Assert.Contains("m-1", _procesados.Ids);
    }

    [Fact]
    public async Task La_generacion_automatica_y_la_anulacion_registran_al_usuario_del_evento()
    {
        await _manejador.ManejarAsync(Confirmada(), CancellationToken.None);
        await _manejador.ManejarAsync(Anulada() with { Usuario = "admin" }, CancellationToken.None);

        var guardado = await _comprobantes.ObtenerAsync(12, CancellationToken.None);
        Assert.Equal("jperez", guardado!.GeneradoPor);
        Assert.NotNull(guardado.GeneradoEn);
        Assert.Equal("admin", guardado.AnuladoPor);
        Assert.NotNull(guardado.AnuladoEn);
    }

    [Fact]
    public async Task Confirmada_con_el_mismo_mensajeId_dos_veces_no_duplica()
    {
        await _manejador.ManejarAsync(Confirmada("m-1"), CancellationToken.None);

        var segundo = await _manejador.ManejarAsync(Confirmada("m-1"), CancellationToken.None);

        Assert.Equal(ResultadoMensaje.Duplicado, segundo);
        Assert.Equal(1, _comprobantes.VecesGuardado);
        Assert.Single(_comprobantes.Todos);
    }

    [Fact]
    public async Task Confirmada_sin_lineas_es_invalida_y_no_marca_el_mensaje()
    {
        var evento = Confirmada() with { Lineas = [] };

        var r = await _manejador.ManejarAsync(evento, CancellationToken.None);

        Assert.Equal(ResultadoMensaje.Invalido, r);
        Assert.Empty(_comprobantes.Todos);
        Assert.Empty(_procesados.Ids);
    }

    [Fact]
    public async Task Confirmada_sin_mensajeId_es_invalida()
    {
        Assert.Equal(ResultadoMensaje.Invalido, await _manejador.ManejarAsync(Confirmada(" "), CancellationToken.None));
    }

    [Fact]
    public async Task Anulada_marca_el_comprobante_con_el_motivo_y_marca_el_mensaje()
    {
        await _manejador.ManejarAsync(Confirmada(), CancellationToken.None);

        var r = await _manejador.ManejarAsync(Anulada(), CancellationToken.None);

        Assert.Equal(ResultadoMensaje.Procesado, r);
        var c = await _comprobantes.ObtenerAsync(12, CancellationToken.None);
        Assert.Equal(EstadoComprobante.Anulada, c!.Estado);
        Assert.Equal("Error de digitación", c.MotivoAnulacion);
        Assert.Contains("m-2", _procesados.Ids);
    }

    [Fact]
    public async Task Anulada_repetida_con_el_mismo_mensajeId_se_ignora()
    {
        await _manejador.ManejarAsync(Confirmada(), CancellationToken.None);
        await _manejador.ManejarAsync(Anulada("m-2"), CancellationToken.None);

        Assert.Equal(ResultadoMensaje.Duplicado, await _manejador.ManejarAsync(Anulada("m-2"), CancellationToken.None));
    }

    [Fact]
    public async Task Anulada_antes_que_el_comprobante_queda_pendiente_sin_marcar_el_mensaje()
    {
        var r = await _manejador.ManejarAsync(Anulada(ventaId: 99), CancellationToken.None);

        Assert.Equal(ResultadoMensaje.Pendiente, r);
        Assert.Empty(_procesados.Ids);
    }

    [Fact]
    public async Task Anulada_sin_motivo_es_invalida()
    {
        var evento = Anulada() with { Motivo = "  " };

        Assert.Equal(ResultadoMensaje.Invalido, await _manejador.ManejarAsync(evento, CancellationToken.None));
    }
}
