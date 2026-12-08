using System.Net;
using System.Net.Http.Json;
using PuntoMarket.Reportes.Application.ListaVentas;
using PuntoMarket.Reportes.Domain;
using PuntoMarket.Reportes.Tests.Comprobantes;
using PuntoMarket.Reportes.Tests.Fakes;
using Xunit;

namespace PuntoMarket.Reportes.Tests.ListaVentas;

public class ListaVentasEndpointsTests(ReportesApiFactory fabrica) : IClassFixture<ReportesApiFactory>
{
    private HttpClient Cliente(string? rol = "Cajero")
    {
        var cliente = fabrica.CreateClient();
        if (rol is not null) cliente.DefaultRequestHeaders.Add("X-Rol", rol);
        return cliente;
    }

    [Fact]
    public async Task Responde_200_con_la_pagina_pedida_ordenada_por_fecha_descendente()
    {
        fabrica.Ventas.Llamadas.Clear();
        fabrica.Ventas.Respuesta = Result<PaginaResultado<VentaListadoDto>>.Ok(new PaginaResultado<VentaListadoDto>(
            [FakeVentasClient.Venta(1, new DateTime(2026, 12, 1)), FakeVentasClient.Venta(2, new DateTime(2026, 12, 8)),
             FakeVentasClient.Venta(3, new DateTime(2026, 12, 5))], 1, 100, 3, 1));

        var r = await Cliente().GetAsync("/api/reportes/lista-ventas?pagina=2&tamanoPagina=2");

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var cuerpo = await r.Content.ReadFromJsonAsync<PaginaResultado<VentaListadoDto>>(new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
        Assert.Equal([1], cuerpo!.Items.Select(v => v.Id));
        Assert.Equal((2, 2, 3L, 2), (cuerpo.Pagina, cuerpo.TamanoPagina, cuerpo.Total, cuerpo.TotalPaginas));
        Assert.Equal([(1, 100)], fabrica.Ventas.Llamadas);
    }

    [Fact]
    public async Task Sin_parametros_responde_200_y_pide_las_ventas_a_Ventas()
    {
        fabrica.Ventas.Llamadas.Clear();
        fabrica.Ventas.Respuesta = Result<PaginaResultado<VentaListadoDto>>.Ok(new PaginaResultado<VentaListadoDto>([], 1, 10, 0, 0));

        var r = await Cliente("Administrador").GetAsync("/api/reportes/lista-ventas");

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal([(1, 100)], fabrica.Ventas.Llamadas);
    }

    [Fact]
    public async Task Si_Ventas_no_responde_devuelve_503_con_el_mensaje_claro_y_no_500()
    {
        fabrica.Ventas.Respuesta = Result<PaginaResultado<VentaListadoDto>>.Fail(
            ListaVentasService.MensajeVentasNoDisponible, TipoError.NoDisponible);

        var r = await Cliente().GetAsync("/api/reportes/lista-ventas");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, r.StatusCode);
        Assert.Equal("5", r.Headers.RetryAfter!.Delta!.Value.TotalSeconds.ToString());
        var cuerpo = await r.Content.ReadAsStringAsync();
        Assert.Contains("El servicio de ventas no está disponible. Intente de nuevo en unos segundos.", cuerpo);
    }

    [Theory]
    [InlineData("pagina=0")]
    [InlineData("tamanoPagina=500")]
    [InlineData("tamanoPagina=0")]
    [InlineData("ordenarPor=estado")]
    public async Task Parametros_invalidos_devuelven_400_con_mensaje(string consulta)
    {
        var r = await Cliente().GetAsync($"/api/reportes/lista-ventas?{consulta}");

        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        Assert.Contains("Solicitud no válida.", await r.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Sin_sesion_responde_401_y_con_otro_rol_403()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await Cliente(null).GetAsync("/api/reportes/lista-ventas")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Cliente("Invitado").GetAsync("/api/reportes/lista-ventas")).StatusCode);
    }
}
