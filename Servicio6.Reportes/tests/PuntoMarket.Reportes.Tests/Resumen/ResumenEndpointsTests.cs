using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using PuntoMarket.Reportes.Application.Resumen;
using PuntoMarket.Reportes.Domain.Resumen;
using PuntoMarket.Reportes.Tests.Comprobantes;
using Xunit;

namespace PuntoMarket.Reportes.Tests.Resumen;

public class ResumenEndpointsTests(ReportesApiFactory fabrica) : IClassFixture<ReportesApiFactory>
{
    private HttpClient Cliente(string? rol = "Cajero")
    {
        var cliente = fabrica.CreateClient();
        if (rol is not null) cliente.DefaultRequestHeaders.Add("X-Rol", rol);
        return cliente;
    }

    [Fact]
    public async Task Sin_datos_responde_200_con_listas_vacias()
    {
        fabrica.Consultas.Productos.Clear();
        fabrica.Consultas.Dias.Clear();

        var r = await Cliente().GetAsync("/api/reportes/resumen");

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal("""{"porProducto":[],"porDia":[],"porCategoria":[],"avisoCategorias":null}""", await r.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Con_datos_responde_200_con_los_nombres_de_campo_del_contrato()
    {
        fabrica.Consultas.Productos.Clear();
        fabrica.Consultas.Dias.Clear();
        fabrica.Consultas.Productos.Add(new FilaDeProducto(3, "Arroz 1 kg", 6, 57m));
        fabrica.Consultas.Dias.Add(new PuntoDeTendencia(new DateOnly(2026, 12, 1), 59.5m));

        var r = await Cliente("Administrador").GetAsync("/api/reportes/resumen");

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        using var json = JsonDocument.Parse(await r.Content.ReadAsStringAsync());
        var producto = json.RootElement.GetProperty("porProducto")[0];
        Assert.Equal(3, producto.GetProperty("productoId").GetInt32());
        Assert.Equal("Arroz 1 kg", producto.GetProperty("descripcion").GetString());
        Assert.Equal(6, producto.GetProperty("unidades").GetInt64());
        Assert.Equal(57m, producto.GetProperty("monto").GetDecimal());
        var dia = json.RootElement.GetProperty("porDia")[0];
        Assert.Equal("2026-12-01", dia.GetProperty("fecha").GetString());
        Assert.Equal(59.5m, dia.GetProperty("total").GetDecimal());
    }

    [Fact]
    public async Task Sin_sesion_responde_401()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await Cliente(null).GetAsync("/api/reportes/resumen")).StatusCode);
    }

    [Fact]
    public async Task Con_un_rol_que_no_es_cajero_ni_administrador_responde_403()
    {
        Assert.Equal(HttpStatusCode.Forbidden, (await Cliente("Invitado").GetAsync("/api/reportes/resumen")).StatusCode);
    }
}
