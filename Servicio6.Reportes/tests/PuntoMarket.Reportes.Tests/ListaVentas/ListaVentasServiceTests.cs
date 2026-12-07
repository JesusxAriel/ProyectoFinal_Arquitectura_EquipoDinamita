using PuntoMarket.Reportes.Application.ListaVentas;
using PuntoMarket.Reportes.Domain;
using PuntoMarket.Reportes.Tests.Fakes;
using Xunit;

namespace PuntoMarket.Reportes.Tests.ListaVentas;

public class ListaVentasServiceTests
{
    private readonly FakeVentasClient _ventas = new();
    private readonly ListaVentasService _servicio;

    public ListaVentasServiceTests() => _servicio = new ListaVentasService(_ventas);

    [Fact]
    public async Task Ordena_las_ventas_por_fecha_descendente()
    {
        _ventas.Respuesta = Result<PaginaResultado<VentaListadoDto>>.Ok(new PaginaResultado<VentaListadoDto>(
            [FakeVentasClient.Venta(1, new DateTime(2026, 12, 1)), FakeVentasClient.Venta(3, new DateTime(2026, 12, 8)),
             FakeVentasClient.Venta(2, new DateTime(2026, 12, 5))], 1, 10, 3, 1));

        var r = await _servicio.ListarAsync(1, 10, CancellationToken.None);

        Assert.True(r.IsOk);
        Assert.Equal([3, 2, 1], r.Value.Items.Select(v => v.Id));
        Assert.Equal(3, r.Value.Total);
        Assert.Equal(1, r.Value.TotalPaginas);
    }

    [Fact]
    public async Task Pide_a_Ventas_la_pagina_y_el_tamano_indicados()
    {
        await _servicio.ListarAsync(3, 25, CancellationToken.None);

        Assert.Equal([(3, 25)], _ventas.Llamadas);
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(-1, 10)]
    [InlineData(1, 0)]
    [InlineData(1, 101)]
    public async Task Rechaza_pagina_o_tamano_fuera_de_rango_sin_llamar_a_Ventas(int pagina, int tamano)
    {
        var r = await _servicio.ListarAsync(pagina, tamano, CancellationToken.None);

        Assert.True(r.IsFail);
        Assert.Equal(TipoError.Validacion, r.Tipo);
        Assert.Empty(_ventas.Llamadas);
    }

    [Fact]
    public async Task Si_Ventas_no_esta_disponible_devuelve_el_mensaje_claro_sin_cambiarlo()
    {
        _ventas.Respuesta = Result<PaginaResultado<VentaListadoDto>>.Fail(ListaVentasService.MensajeVentasNoDisponible, TipoError.NoDisponible);

        var r = await _servicio.ListarAsync(1, 10, CancellationToken.None);

        Assert.True(r.IsFail);
        Assert.Equal(TipoError.NoDisponible, r.Tipo);
        Assert.Equal("El servicio de ventas no está disponible. Intente de nuevo en unos segundos.", r.Error);
    }
}
