using PuntoMarket.Reportes.Application.ListaVentas;
using PuntoMarket.Reportes.Application.Ports;
using PuntoMarket.Reportes.Domain;
using PuntoMarket.Reportes.Tests.Fakes;
using Xunit;

namespace PuntoMarket.Reportes.Tests.ListaVentas;

public class ListaVentasServiceTests
{
    private readonly FakeVentasClient _ventas = new();
    private readonly FakeClientesClient _clientes = new();
    private readonly ListaVentasService _servicio;

    public ListaVentasServiceTests() => _servicio = new ListaVentasService(_ventas, _clientes);

    [Fact]
    public async Task Ordena_las_ventas_por_fecha_descendente()
    {
        _ventas.Respuesta = Result<PaginaResultado<VentaListadoDto>>.Ok(new PaginaResultado<VentaListadoDto>(
            [FakeVentasClient.Venta(1, new DateTime(2026, 12, 1)), FakeVentasClient.Venta(3, new DateTime(2026, 12, 8)),
             FakeVentasClient.Venta(2, new DateTime(2026, 12, 5))], 1, 10, 3, 1));

        var r = await _servicio.ListarAsync(new ConsultaListaVentas(1, 10), CancellationToken.None);

        Assert.True(r.IsOk);
        Assert.Equal([3, 2, 1], r.Value.Items.Select(v => v.Id));
        Assert.Equal(3, r.Value.Total);
        Assert.Equal(1, r.Value.TotalPaginas);
    }

    [Theory]
    [InlineData("fecha", false, new[] { 1, 2, 3 })]
    [InlineData("total", false, new[] { 2, 3, 1 })]
    [InlineData("total", true, new[] { 1, 3, 2 })]
    [InlineData("cliente", false, new[] { 3, 1, 2 })]
    [InlineData("cliente", true, new[] { 2, 1, 3 })]
    public async Task Ordena_por_la_columna_y_el_sentido_pedidos(string columna, bool descendente, int[] esperado)
    {
        _ventas.Respuesta = Result<PaginaResultado<VentaListadoDto>>.Ok(new PaginaResultado<VentaListadoDto>(
            [FakeVentasClient.Venta(1, new DateTime(2026, 12, 1), "Mamani") with { Total = 30m },
             FakeVentasClient.Venta(2, new DateTime(2026, 12, 2), "Zárate") with { Total = 10m },
             FakeVentasClient.Venta(3, new DateTime(2026, 12, 3), "álvarez") with { Total = 20m }], 1, 100, 3, 1));

        var r = await _servicio.ListarAsync(new ConsultaListaVentas(1, 10, columna, descendente), CancellationToken.None);

        Assert.Equal(esperado, r.Value.Items.Select(v => v.Id));
    }

    [Fact]
    public async Task Usa_la_razon_social_y_el_NIT_actuales_de_Clientes()
    {
        _ventas.Respuesta = Result<PaginaResultado<VentaListadoDto>>.Ok(new PaginaResultado<VentaListadoDto>(
            [FakeVentasClient.Venta(1, new DateTime(2026, 12, 1), "Nombre anterior")], 1, 100, 1, 1));
        _clientes.Clientes[4] = new ClienteActual(4, "7654321", "Nombre actual");

        var r = await _servicio.ListarAsync(new ConsultaListaVentas(1, 10), CancellationToken.None);

        var venta = Assert.Single(r.Value.Items);
        Assert.Equal(("Nombre actual", "7654321"), (venta.RazonSocialCliente, venta.NitCiCliente));
        Assert.Null(r.Value.Aviso);
    }

    [Fact]
    public async Task Si_Clientes_no_responde_conserva_los_nombres_de_la_venta_y_avisa()
    {
        _ventas.Respuesta = Result<PaginaResultado<VentaListadoDto>>.Ok(new PaginaResultado<VentaListadoDto>(
            [FakeVentasClient.Venta(1, new DateTime(2026, 12, 1))], 1, 100, 1, 1));
        _clientes.Error = "Clientes no disponible.";

        var r = await _servicio.ListarAsync(new ConsultaListaVentas(1, 10), CancellationToken.None);

        Assert.Equal("Juan Pérez", Assert.Single(r.Value.Items).RazonSocialCliente);
        Assert.Equal("Clientes no disponible.", r.Value.Aviso);
    }

    [Fact]
    public async Task Pide_a_Ventas_todas_las_paginas_antes_de_ordenar()
    {
        _ventas.Respuesta = Result<PaginaResultado<VentaListadoDto>>.Ok(new PaginaResultado<VentaListadoDto>(
            [FakeVentasClient.Venta(1, new DateTime(2026, 12, 1))], 1, 100, 150, 2));

        await _servicio.ListarAsync(new ConsultaListaVentas(1, 10), CancellationToken.None);

        Assert.Equal([(1, 100), (2, 100)], _ventas.Llamadas);
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(-1, 10)]
    [InlineData(1, 0)]
    [InlineData(1, 101)]
    public async Task Rechaza_pagina_o_tamano_fuera_de_rango_sin_llamar_a_Ventas(int pagina, int tamano)
    {
        var r = await _servicio.ListarAsync(new ConsultaListaVentas(pagina, tamano), CancellationToken.None);

        Assert.True(r.IsFail);
        Assert.Equal(TipoError.Validacion, r.Tipo);
        Assert.Empty(_ventas.Llamadas);
    }

    [Fact]
    public async Task Si_Ventas_no_esta_disponible_devuelve_el_mensaje_claro_sin_cambiarlo()
    {
        _ventas.Respuesta = Result<PaginaResultado<VentaListadoDto>>.Fail(ListaVentasService.MensajeVentasNoDisponible, TipoError.NoDisponible);

        var r = await _servicio.ListarAsync(new ConsultaListaVentas(1, 10), CancellationToken.None);

        Assert.True(r.IsFail);
        Assert.Equal(TipoError.NoDisponible, r.Tipo);
        Assert.Equal("El servicio de ventas no está disponible. Intente de nuevo en unos segundos.", r.Error);
    }
}
