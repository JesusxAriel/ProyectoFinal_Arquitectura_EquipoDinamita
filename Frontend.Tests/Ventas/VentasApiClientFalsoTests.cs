using PuntoMarket.Frontend.Ventas;

namespace PuntoMarket.Frontend.Tests.Ventas;

public sealed class VentasApiClientFalsoTests
{
    [Fact]
    public async Task Siembra_doce_ventas_con_tres_por_estado_y_dos_paginas()
    {
        var api = new VentasApiClientFalso();

        var pagina = await api.ListarAsync(1, 10, null, default);
        var segundaPagina = await api.ListarAsync(2, 10, null, default);

        Assert.True(pagina.Ok);
        Assert.Equal(12, pagina.Data!.Total);
        Assert.Equal(2, pagina.Data.TotalPaginas);
        Assert.Equal(10, pagina.Data.Items.Count);
        Assert.Equal(2, segundaPagina.Data!.Items.Count);
        var ventas = pagina.Data.Items.Concat(segundaPagina.Data.Items).ToArray();
        Assert.Contains(ventas, venta => venta.Id == 1);
        Assert.Contains(ventas, venta => venta.Id == 2);
        Assert.Contains(ventas, venta => venta.Id == 3);
        Assert.Equal(3, ventas.Count(v => v.Estado == "Pendiente"));
        Assert.Equal(3, ventas.Count(v => v.Estado == "Confirmada"));
        Assert.Equal(3, ventas.Count(v => v.Estado == "Anulada"));
        Assert.Equal(3, ventas.Count(v => v.Estado == "Cancelada"));
    }

    [Theory]
    [InlineData("Pendiente")]
    [InlineData("Confirmada")]
    [InlineData("Anulada")]
    [InlineData("Cancelada")]
    public async Task Listar_filtra_por_estado_sin_distinguir_mayusculas(string estado)
    {
        var api = new VentasApiClientFalso();

        var resultado = await api.ListarAsync(1, 10, estado.ToUpperInvariant(), default);

        Assert.True(resultado.Ok);
        Assert.Equal(3, resultado.Data!.Total);
        Assert.All(resultado.Data.Items, venta => Assert.Equal(estado, venta.Estado));
    }

    [Fact]
    public async Task Listar_ordena_por_fecha_descendente_entre_paginas()
    {
        var api = new VentasApiClientFalso();

        var paginaUno = await api.ListarAsync(1, 10, null, default);
        var paginaDos = await api.ListarAsync(2, 10, null, default);
        var fechas = paginaUno.Data!.Items.Concat(paginaDos.Data!.Items).Select(venta => venta.Fecha).ToArray();

        Assert.Equal(fechas.OrderByDescending(fecha => fecha), fechas);
    }

    [Fact]
    public async Task Consultar_una_venta_sembrada_pendiente_no_cambia_su_estado()
    {
        var api = new VentasApiClientFalso();

        var primeraConsulta = await api.ObtenerAsync(4, default);
        var segundaConsulta = await api.ObtenerAsync(4, default);

        Assert.True(primeraConsulta.Ok);
        Assert.True(segundaConsulta.Ok);
        Assert.Equal("Pendiente", primeraConsulta.Data!.Estado);
        Assert.Equal("Pendiente", segundaConsulta.Data!.Estado);
    }

    [Fact]
    public async Task Anular_venta_confirmada_guarda_el_motivo_recortado()
    {
        var api = new VentasApiClientFalso();

        var resultado = await api.AnularAsync(1, "  Error de registro.  ", default);
        var detalle = await api.ObtenerAsync(1, default);

        Assert.True(resultado.Ok);
        Assert.Equal(202, resultado.Status);
        Assert.Equal("Anulada", detalle.Data!.Estado);
        Assert.Equal("Error de registro.", detalle.Data.MotivoAnulacion);
    }

    [Fact]
    public async Task Anular_venta_no_confirmada_devuelve_conflicto()
    {
        var api = new VentasApiClientFalso();

        var resultado = await api.AnularAsync(4, "Motivo válido.", default);

        Assert.False(resultado.Ok);
        Assert.Equal(409, resultado.Status);
    }

    [Fact]
    public async Task Anular_con_motivo_vacio_devuelve_solicitud_invalida()
    {
        var api = new VentasApiClientFalso();

        var resultado = await api.AnularAsync(1, "   ", default);

        Assert.False(resultado.Ok);
        Assert.Equal(400, resultado.Status);
    }

    [Fact]
    public async Task Operaciones_sobre_venta_inexistente_devuelven_no_encontrado()
    {
        var api = new VentasApiClientFalso();

        var detalle = await api.ObtenerAsync(999, default);
        var anulacion = await api.AnularAsync(999, "Motivo válido.", default);

        Assert.False(detalle.Ok);
        Assert.Equal(404, detalle.Status);
        Assert.False(anulacion.Ok);
        Assert.Equal(404, anulacion.Status);
    }

    [Fact]
    public async Task Venta_creada_pasa_a_confirmada_en_la_segunda_consulta()
    {
        var api = new VentasApiClientFalso();

        var creada = await api.CrearAsync(CrearVenta(1), default);
        var primeraConsulta = await api.ObtenerAsync(creada.Data!.VentaId, default);
        var segundaConsulta = await api.ObtenerAsync(creada.Data.VentaId, default);

        Assert.Equal(13, creada.Data.VentaId);
        Assert.Equal("Pendiente", primeraConsulta.Data!.Estado);
        Assert.Equal("Confirmada", segundaConsulta.Data!.Estado);
    }

    [Fact]
    public async Task Venta_creada_con_cantidad_superior_al_stock_pasa_a_cancelada()
    {
        var api = new VentasApiClientFalso();

        var creada = await api.CrearAsync(CrearVenta(51), default);
        await api.ObtenerAsync(creada.Data!.VentaId, default);
        var segundaConsulta = await api.ObtenerAsync(creada.Data.VentaId, default);

        Assert.Equal("Cancelada", segundaConsulta.Data!.Estado);
    }

    private static CrearVentaVm CrearVenta(int cantidad) =>
        new(1, [new LineaNuevaVentaVm(1, "Avena", cantidad, 3.50m)]);
}
