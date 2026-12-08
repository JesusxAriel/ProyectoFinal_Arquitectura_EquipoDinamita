using PuntoMarket.Productos.Application.Eventos;
using PuntoMarket.Productos.Application.Ports.In;
using PuntoMarket.Productos.Application.Ports.Out;
using PuntoMarket.Productos.Domain;

namespace PuntoMarket.Productos.Tests.UseCases;

public sealed class ProcesarVentaAnuladaTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Restaura_las_lineas_y_marca_sin_publicar_eventos(bool varios)
    {
        var entorno = new DoblesProcesamientoVentas();
        using var cancelacion = new CancellationTokenSource();
        var evento = varios ? DoblesProcesamientoVentas.Anulada(new(3, 2), new(7, 1)) : DoblesProcesamientoVentas.Anulada();
        IProcesarVentaAnulada caso = entorno.AnularProcesador();

        Assert.True((await caso.EjecutarAsync(evento, cancelacion.Token)).IsSuccess);

        Assert.Equal(12, entorno.Stock.Cantidades[3]);
        Assert.Equal(varios ? 6 : 5, entorno.Stock.Cantidades[7]);
        Assert.Equal(evento.Lineas.Select(l => new LineaStock(l.ProductoId, l.Cantidad)), entorno.Stock.UltimaRestauracion);
        Assert.Equal(evento.Usuario, Assert.Single(entorno.Stock.Usuarios));
        Assert.Equal(evento.MensajeId, Assert.Single(entorno.Mensajes.Procesados));
        Assert.Equal(evento.MensajeId, Assert.Single(entorno.Mensajes.Consultados));
        Assert.Empty(entorno.Publicador.Intentos);
        Assert.Equal(new[] { "consultar", "restaurar", "marcar" }, entorno.Orden);
        Assert.All(entorno.Tokens, llamada => Assert.Equal(cancelacion.Token, llamada.Token));
    }

    [Fact]
    public async Task Mensaje_procesado_no_repite_la_restauracion()
    {
        var entorno = new DoblesProcesamientoVentas();
        var evento = DoblesProcesamientoVentas.Anulada();
        await entorno.AnularProcesador().EjecutarAsync(evento, default);
        entorno.Orden.Clear();

        Assert.True((await entorno.AnularProcesador().EjecutarAsync(evento, default)).IsSuccess);

        Assert.Equal(12, entorno.Stock.Cantidades[3]);
        Assert.Equal(new[] { "consultar" }, entorno.Orden);
        Assert.Empty(entorno.Publicador.Intentos);
    }

    [Fact]
    public async Task Restaura_tambien_lineas_repetidas_sin_eliminarlas_ni_reordenarlas()
    {
        var entorno = new DoblesProcesamientoVentas();
        await entorno.AnularProcesador().EjecutarAsync(DoblesProcesamientoVentas.Anulada(new(3, 2), new(3, 3)), default);

        Assert.Equal(15, entorno.Stock.Cantidades[3]);
        Assert.Equal(new[] { new LineaStock(3, 2), new LineaStock(3, 3) }, entorno.Stock.UltimaRestauracion);
    }

    public static IEnumerable<object[]> Invalidos() => DoblesProcesamientoVentas.CasosInvalidos();

    [Theory]
    [MemberData(nameof(Invalidos))]
    public async Task Campos_invalidos_devuelven_validacion_sin_invocar_puertos(string caso)
    {
        var entorno = new DoblesProcesamientoVentas();
        var creada = DoblesProcesamientoVentas.CreadaInvalida(caso);
        var evento = creada is null ? null : new VentaAnuladaEvento(creada.MensajeId, creada.VentaId, creada.Usuario, "Motivo.", creada.Lineas);

        var resultado = await entorno.AnularProcesador().EjecutarAsync(evento!, default);

        Assert.Equal(ErrorType.Validation, resultado.Error.Type);
        Assert.Equal("Evento.VentaAnuladaInvalida", resultado.Error.Code);
        Assert.Empty(entorno.Orden);
        Assert.Equal(10, entorno.Stock.Cantidades[3]);
        Assert.Empty(entorno.Publicador.Intentos);
        Assert.Empty(entorno.Mensajes.Procesados);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" \t")]
    public async Task Motivo_obligatorio_sin_efectos_si_falta(string? motivo)
    {
        var entorno = new DoblesProcesamientoVentas();

        var resultado = await entorno.AnularProcesador().EjecutarAsync(DoblesProcesamientoVentas.Anulada() with { Motivo = motivo! }, default);

        Assert.Equal(ErrorType.Validation, resultado.Error.Type);
        Assert.Empty(entorno.Orden);
    }

    [Theory]
    [InlineData("consultar")]
    [InlineData("restaurar")]
    [InlineData("marcar")]
    public async Task Errores_tecnicos_se_propagan_sin_marcar_y_sin_publicar(string paso)
    {
        var entorno = new DoblesProcesamientoVentas();
        var error = new IOException("Fallo técnico de prueba.");
        if (paso == "consultar") entorno.Mensajes.ErrorConsulta = error;
        if (paso == "restaurar") entorno.Stock.ErrorRestauracion = error;
        if (paso == "marcar") entorno.Mensajes.ErrorRegistro = error;

        Assert.Same(error, await Assert.ThrowsAsync<IOException>(() => entorno.AnularProcesador().EjecutarAsync(DoblesProcesamientoVentas.Anulada(), default)));

        Assert.Empty(entorno.Mensajes.Procesados);
        Assert.Empty(entorno.Publicador.Intentos);
        Assert.Equal(paso == "marcar" ? 12 : 10, entorno.Stock.Cantidades[3]);
        var orden = new[] { "consultar", "restaurar", "marcar" };
        Assert.Equal(orden.Take(Array.IndexOf(orden, paso) + 1), entorno.Orden);
    }

    [Fact]
    public async Task Fallar_al_marcar_despues_de_restaurar_permite_repetir_el_efecto_en_un_reintento()
    {
        var entorno = new DoblesProcesamientoVentas();
        entorno.Mensajes.ErrorRegistro = new IOException("Fallo al marcar.");
        var evento = DoblesProcesamientoVentas.Anulada();
        await Assert.ThrowsAsync<IOException>(() => entorno.AnularProcesador().EjecutarAsync(evento, default));
        Assert.Equal(12, entorno.Stock.Cantidades[3]);
        entorno.Mensajes.ErrorRegistro = null;

        await entorno.AnularProcesador().EjecutarAsync(evento, default);

        Assert.Equal(14, entorno.Stock.Cantidades[3]);
        Assert.Contains(evento.MensajeId, entorno.Mensajes.Procesados);
        await entorno.AnularProcesador().EjecutarAsync(evento, default);
        Assert.Equal(14, entorno.Stock.Cantidades[3]);
        Assert.Empty(entorno.Publicador.Intentos);
    }

    [Theory]
    [InlineData("antes")]
    [InlineData("consultar")]
    [InlineData("restaurar")]
    public async Task Cancelacion_se_propaga_y_no_marca_el_mensaje(string paso)
    {
        var entorno = new DoblesProcesamientoVentas();
        using var cancelacion = new CancellationTokenSource();
        if (paso == "antes") cancelacion.Cancel();
        if (paso == "consultar") entorno.Mensajes.DespuesConsulta = cancelacion.Cancel;
        if (paso == "restaurar") entorno.Stock.DespuesRestauracion = cancelacion.Cancel;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => entorno.AnularProcesador().EjecutarAsync(DoblesProcesamientoVentas.Anulada(), cancelacion.Token));

        Assert.Empty(entorno.Mensajes.Procesados);
        Assert.Empty(entorno.Publicador.Intentos);
        Assert.Equal(paso == "restaurar" ? 12 : 10, entorno.Stock.Cantidades[3]);
        Assert.All(entorno.Tokens, llamada => Assert.Equal(cancelacion.Token, llamada.Token));
        var orden = new[] { "consultar", "restaurar" };
        Assert.Equal(orden.Take(paso == "antes" ? 0 : Array.IndexOf(orden, paso) + 1), entorno.Orden);
    }
}
