using PuntoMarket.Productos.Application.Eventos;
using PuntoMarket.Productos.Application.Ports.In;
using PuntoMarket.Productos.Application.Ports.Out;
using PuntoMarket.Productos.Domain;

namespace PuntoMarket.Productos.Tests.UseCases;

public sealed class ProcesarVentaCreadaTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Descuenta_todas_las_lineas_publica_y_despues_marca_el_identificador_original(bool varios)
    {
        var entorno = new DoblesProcesamientoVentas();
        using var cancelacion = new CancellationTokenSource();
        var evento = varios ? DoblesProcesamientoVentas.Creada(new(3, 2), new(7, 1)) : DoblesProcesamientoVentas.Creada();
        IProcesarVentaCreada caso = entorno.CrearProcesador();

        var resultado = await caso.EjecutarAsync(evento, cancelacion.Token);

        Assert.True(resultado.IsSuccess);
        Assert.Equal(8, entorno.Stock.Cantidades[3]);
        Assert.Equal(varios ? 4 : 5, entorno.Stock.Cantidades[7]);
        Assert.Equal(evento.Lineas.Select(l => new LineaStock(l.ProductoId, l.Cantidad)), entorno.Stock.UltimoDescuento);
        Assert.Equal(evento.Usuario, Assert.Single(entorno.Stock.Usuarios));
        var publicacion = Assert.Single(entorno.Publicador.Publicaciones);
        Assert.Equal("stock.descontado", publicacion.RoutingKey);
        var respuesta = Assert.IsType<StockDescontadoEvento>(publicacion.Evento);
        Assert.Equal(evento.VentaId, respuesta.VentaId);
        Assert.Equal(evento.Usuario, respuesta.Usuario);
        Assert.True(Guid.TryParse(respuesta.MensajeId, out var id));
        Assert.NotEqual(Guid.Empty, id);
        Assert.NotEqual(Guid.Parse(evento.MensajeId), id);
        Assert.Equal(evento.MensajeId, Assert.Single(entorno.Mensajes.Procesados));
        Assert.Equal(evento.MensajeId, Assert.Single(entorno.Mensajes.Consultados));
        Assert.Equal(new[] { "consultar", "descontar", "publicar", "marcar" }, entorno.Orden);
        Assert.All(entorno.Tokens, llamada => Assert.Equal(cancelacion.Token, llamada.Token));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Rechazo_de_negocio_no_deja_descuentos_parciales_y_publica_el_motivo(bool inexistente)
    {
        var entorno = new DoblesProcesamientoVentas();
        var evento = DoblesProcesamientoVentas.Creada(new(3, 2), new(inexistente ? 999 : 7, 6));

        var resultado = await entorno.CrearProcesador().EjecutarAsync(evento, default);

        Assert.True(resultado.IsSuccess);
        Assert.Equal(10, entorno.Stock.Cantidades[3]);
        Assert.Equal(5, entorno.Stock.Cantidades[7]);
        var publicacion = Assert.Single(entorno.Publicador.Publicaciones);
        Assert.Equal("stock.fallido", publicacion.RoutingKey);
        var respuesta = Assert.IsType<StockFallidoEvento>(publicacion.Evento);
        Assert.Equal(inexistente ? "El producto 999 no existe." : "Stock insuficiente del producto 7.", respuesta.Motivo);
        Assert.Equal(evento.VentaId, respuesta.VentaId);
        Assert.Equal(evento.Usuario, respuesta.Usuario);
        Assert.True(Guid.TryParse(respuesta.MensajeId, out var id));
        Assert.NotEqual(Guid.Empty, id);
        Assert.NotEqual(Guid.Parse(evento.MensajeId), id);
        Assert.Contains(evento.MensajeId, entorno.Mensajes.Procesados);
        Assert.Equal(new[] { "consultar", "descontar", "publicar", "marcar" }, entorno.Orden);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Lineas_repetidas_se_conservan_y_se_descuentan_acumuladamente_sin_parcialidad(bool alcanza)
    {
        var entorno = new DoblesProcesamientoVentas();
        var evento = DoblesProcesamientoVentas.Creada(new(3, 6), new(3, alcanza ? 4 : 5));

        Assert.True((await entorno.CrearProcesador().EjecutarAsync(evento, default)).IsSuccess);

        Assert.Equal(alcanza ? 0 : 10, entorno.Stock.Cantidades[3]);
        Assert.Equal(new[] { new LineaStock(3, 6), new LineaStock(3, alcanza ? 4 : 5) }, entorno.Stock.UltimoDescuento);
        Assert.Equal(alcanza ? "stock.descontado" : "stock.fallido", Assert.Single(entorno.Publicador.Publicaciones).RoutingKey);
    }

    [Fact]
    public async Task Mensaje_procesado_solo_se_consulta()
    {
        var entorno = new DoblesProcesamientoVentas();
        entorno.Mensajes.Procesados.Add(DoblesProcesamientoVentas.MensajeId);

        Assert.True((await entorno.CrearProcesador().EjecutarAsync(DoblesProcesamientoVentas.Creada(), default)).IsSuccess);

        Assert.Equal(new[] { "consultar" }, entorno.Orden);
        Assert.Equal(10, entorno.Stock.Cantidades[3]);
        Assert.Empty(entorno.Publicador.Intentos);
    }

    public static IEnumerable<object[]> Invalidos() => DoblesProcesamientoVentas.CasosInvalidos();

    [Theory]
    [MemberData(nameof(Invalidos))]
    public async Task Evento_invalido_devuelve_validacion_sin_invocar_puertos(string caso)
    {
        var entorno = new DoblesProcesamientoVentas();

        var resultado = await entorno.CrearProcesador().EjecutarAsync(DoblesProcesamientoVentas.CreadaInvalida(caso)!, default);

        Assert.Equal(ErrorType.Validation, resultado.Error.Type);
        Assert.Equal("Evento.VentaCreadaInvalida", resultado.Error.Code);
        Assert.Empty(entorno.Orden);
        Assert.Equal(10, entorno.Stock.Cantidades[3]);
        Assert.Empty(entorno.Publicador.Intentos);
        Assert.Empty(entorno.Mensajes.Procesados);
    }

    [Theory]
    [InlineData(ErrorType.Validation)]
    [InlineData(ErrorType.NotFound)]
    [InlineData(ErrorType.Conflict)]
    public async Task Categorias_de_negocio_generan_stock_fallido_con_el_motivo_original(ErrorType tipo)
    {
        var entorno = new DoblesProcesamientoVentas();
        entorno.Stock.RechazoDescuento = new Error("Stock.Rechazo", "Motivo de negocio en español.", tipo);

        Assert.True((await entorno.CrearProcesador().EjecutarAsync(DoblesProcesamientoVentas.Creada(), default)).IsSuccess);

        Assert.Equal("Motivo de negocio en español.", Assert.IsType<StockFallidoEvento>(Assert.Single(entorno.Publicador.Publicaciones).Evento).Motivo);
    }

    [Theory]
    [InlineData(ErrorType.Unavailable)]
    [InlineData(ErrorType.Unauthorized)]
    public async Task Otros_errores_tipados_se_conservan_sin_publicar_ni_marcar(ErrorType tipo)
    {
        var entorno = new DoblesProcesamientoVentas();
        var error = new Error("Stock.NoDisponible", "Error técnico de prueba.", tipo);
        entorno.Stock.RechazoDescuento = error;

        var resultado = await entorno.CrearProcesador().EjecutarAsync(DoblesProcesamientoVentas.Creada(), default);

        Assert.Equal(error, resultado.Error);
        Assert.Equal(new[] { "consultar", "descontar" }, entorno.Orden);
        Assert.Equal(10, entorno.Stock.Cantidades[3]);
        Assert.Empty(entorno.Publicador.Intentos);
        Assert.Empty(entorno.Mensajes.Procesados);
    }

    [Fact]
    public async Task Rechazo_sin_motivo_es_un_error_del_repositorio_y_no_publica_un_evento_invalido()
    {
        var entorno = new DoblesProcesamientoVentas();
        entorno.Stock.RechazoDescuento = Error.Conflict("Stock.Rechazo", " ");

        await Assert.ThrowsAsync<InvalidOperationException>(() => entorno.CrearProcesador().EjecutarAsync(DoblesProcesamientoVentas.Creada(), default));

        Assert.Empty(entorno.Publicador.Intentos);
        Assert.Empty(entorno.Mensajes.Procesados);
    }

    [Theory]
    [InlineData("consultar")]
    [InlineData("descontar")]
    [InlineData("publicar")]
    [InlineData("marcar")]
    public async Task Excepciones_se_propagan_sin_marcar_y_con_los_efectos_parciales_reales(string paso)
    {
        var entorno = new DoblesProcesamientoVentas();
        var error = new IOException("Fallo técnico de prueba.");
        if (paso == "consultar") entorno.Mensajes.ErrorConsulta = error;
        if (paso == "descontar") entorno.Stock.ErrorDescuento = error;
        if (paso == "publicar") entorno.Publicador.ErrorPublicacion = error;
        if (paso == "marcar") entorno.Mensajes.ErrorRegistro = error;

        Assert.Same(error, await Assert.ThrowsAsync<IOException>(() => entorno.CrearProcesador().EjecutarAsync(DoblesProcesamientoVentas.Creada(), default)));

        var orden = new[] { "consultar", "descontar", "publicar", "marcar" };
        Assert.Equal(orden.Take(Array.IndexOf(orden, paso) + 1), entorno.Orden);
        Assert.Empty(entorno.Mensajes.Procesados);
        Assert.Equal(paso is "publicar" or "marcar" ? 8 : 10, entorno.Stock.Cantidades[3]);
        Assert.Equal(paso == "marcar" ? 1 : 0, entorno.Publicador.Publicaciones.Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Reintentar_fallos_parciales_puede_repetir_stock_pero_conserva_el_ID_de_la_misma_respuesta(bool fallaRegistro)
    {
        var entorno = new DoblesProcesamientoVentas();
        var error = new IOException("Fallo parcial.");
        if (fallaRegistro) entorno.Mensajes.ErrorRegistro = error;
        else entorno.Publicador.ErrorPublicacion = error;
        var evento = DoblesProcesamientoVentas.Creada();
        await Assert.ThrowsAsync<IOException>(() => entorno.CrearProcesador().EjecutarAsync(evento, default));
        Assert.Equal(8, entorno.Stock.Cantidades[3]);
        var primerId = DoblesProcesamientoVentas.IdRespuesta(Assert.Single(entorno.Publicador.Intentos).Evento);
        entorno.Mensajes.ErrorRegistro = null;
        entorno.Publicador.ErrorPublicacion = null;

        Assert.True((await entorno.CrearProcesador().EjecutarAsync(evento, default)).IsSuccess);

        Assert.Equal(6, entorno.Stock.Cantidades[3]);
        Assert.Equal(2, entorno.Publicador.Intentos.Count);
        Assert.All(entorno.Publicador.Intentos, intento => Assert.Equal(primerId, DoblesProcesamientoVentas.IdRespuesta(intento.Evento)));
        Assert.Equal(fallaRegistro ? 2 : 1, entorno.Publicador.Publicaciones.Count);
        Assert.Contains(evento.MensajeId, entorno.Mensajes.Procesados);
        await entorno.CrearProcesador().EjecutarAsync(evento, default);
        Assert.Equal(6, entorno.Stock.Cantidades[3]);
        Assert.Equal(2, entorno.Publicador.Intentos.Count);
    }

    [Fact]
    public async Task Reintentar_un_rechazo_de_negocio_conserva_el_ID_de_stock_fallido_sin_modificar_existencias()
    {
        var entorno = new DoblesProcesamientoVentas();
        entorno.Mensajes.ErrorRegistro = new IOException("Fallo al marcar el rechazo.");
        var evento = DoblesProcesamientoVentas.Creada(new LineaEvento(3, 11));
        await Assert.ThrowsAsync<IOException>(() => entorno.CrearProcesador().EjecutarAsync(evento, default));
        entorno.Mensajes.ErrorRegistro = null;

        Assert.True((await entorno.CrearProcesador().EjecutarAsync(evento, default)).IsSuccess);

        Assert.Equal(10, entorno.Stock.Cantidades[3]);
        Assert.Equal(2, entorno.Publicador.Publicaciones.Count);
        Assert.All(entorno.Publicador.Publicaciones, p => Assert.IsType<StockFallidoEvento>(p.Evento));
        Assert.Single(entorno.Publicador.Publicaciones.Select(p => DoblesProcesamientoVentas.IdRespuesta(p.Evento)).Distinct());
    }

    [Fact]
    public async Task Reintento_puede_cambiar_la_decision_y_usa_otro_ID_para_otro_tipo_de_respuesta()
    {
        var entorno = new DoblesProcesamientoVentas();
        entorno.Stock.Cantidades[3] = 2;
        entorno.Mensajes.ErrorRegistro = new IOException("Fallo al marcar.");
        var evento = DoblesProcesamientoVentas.Creada();
        await Assert.ThrowsAsync<IOException>(() => entorno.CrearProcesador().EjecutarAsync(evento, default));
        entorno.Mensajes.ErrorRegistro = null;

        await entorno.CrearProcesador().EjecutarAsync(evento, default);

        Assert.Equal(0, entorno.Stock.Cantidades[3]);
        Assert.Equal(new[] { "stock.descontado", "stock.fallido" }, entorno.Publicador.Publicaciones.Select(p => p.RoutingKey));
        Assert.Equal(2, entorno.Publicador.Publicaciones.Select(p => DoblesProcesamientoVentas.IdRespuesta(p.Evento)).Distinct().Count());
    }

    [Fact]
    public async Task Mensajes_originales_distintos_generan_respuestas_distintas()
    {
        var entorno = new DoblesProcesamientoVentas();
        var evento = DoblesProcesamientoVentas.Creada();
        await entorno.CrearProcesador().EjecutarAsync(evento, default);
        await entorno.CrearProcesador().EjecutarAsync(evento with { MensajeId = Guid.NewGuid().ToString() }, default);

        Assert.Equal(2, entorno.Publicador.Publicaciones.Select(p => DoblesProcesamientoVentas.IdRespuesta(p.Evento)).Distinct().Count());
    }

    [Theory]
    [InlineData("antes")]
    [InlineData("consultar")]
    [InlineData("descontar")]
    [InlineData("publicar")]
    public async Task Cancelacion_impide_los_pasos_posteriores_sin_ocultar_efectos_ya_realizados(string paso)
    {
        var entorno = new DoblesProcesamientoVentas();
        using var cancelacion = new CancellationTokenSource();
        if (paso == "antes") cancelacion.Cancel();
        if (paso == "consultar") entorno.Mensajes.DespuesConsulta = cancelacion.Cancel;
        if (paso == "descontar") entorno.Stock.DespuesDescuento = cancelacion.Cancel;
        if (paso == "publicar") entorno.Publicador.DespuesPublicacion = cancelacion.Cancel;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => entorno.CrearProcesador().EjecutarAsync(DoblesProcesamientoVentas.Creada(), cancelacion.Token));

        Assert.Empty(entorno.Mensajes.Procesados);
        Assert.Equal(paso is "descontar" or "publicar" ? 8 : 10, entorno.Stock.Cantidades[3]);
        Assert.Equal(paso == "publicar" ? 1 : 0, entorno.Publicador.Publicaciones.Count);
        Assert.All(entorno.Tokens, llamada => Assert.Equal(cancelacion.Token, llamada.Token));
        var orden = new[] { "consultar", "descontar", "publicar" };
        Assert.Equal(orden.Take(paso == "antes" ? 0 : Array.IndexOf(orden, paso) + 1), entorno.Orden);
    }
}
