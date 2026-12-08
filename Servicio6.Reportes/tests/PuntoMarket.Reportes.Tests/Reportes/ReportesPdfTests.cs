using System.Net;
using System.Text;
using PuntoMarket.Reportes.Application.Filtros;
using PuntoMarket.Reportes.Application.ListaVentas;
using PuntoMarket.Reportes.Application.Ports;
using PuntoMarket.Reportes.Application.VentasPorCategoria;
using PuntoMarket.Reportes.Domain;
using PuntoMarket.Reportes.Domain.Resumen;
using PuntoMarket.Reportes.Tests.Comprobantes;
using PuntoMarket.Reportes.Tests.Fakes;
using UglyToad.PdfPig;
using Xunit;

namespace PuntoMarket.Reportes.Tests.Reportes;

internal static class Datos
{
    private static DateTime Utc(int mes, int dia, int hora = 15) => new(2026, mes, dia, hora, 0, 0, DateTimeKind.Utc);

    public static void Ventas(FakeVentasClient ventas) =>
        ventas.Respuesta = Result<PaginaResultado<VentaListadoDto>>.Ok(new PaginaResultado<VentaListadoDto>(
        [
            FakeVentasClient.Venta(1, Utc(11, 30), "Cliente Noviembre") with { IdCliente = 7, Total = 99m },
            FakeVentasClient.Venta(2, Utc(12, 2), "Ana Rojas") with { IdCliente = 4, Total = 40m, Estado = "Confirmada" },
            FakeVentasClient.Venta(3, Utc(12, 3), "Beto Cruz") with { IdCliente = 5, Total = 60m, Estado = "Confirmada" },
            FakeVentasClient.Venta(4, Utc(12, 4), "Ana Rojas") with { IdCliente = 4, Total = 15m, Estado = "Anulada" },
            // 02:00 UTC del 1 de diciembre todavía es 30 de noviembre en Bolivia.
            FakeVentasClient.Venta(5, Utc(12, 1, 2), "Cliente Madrugada") with { IdCliente = 8, Total = 5m }
        ], 1, 100, 5, 1));

    public static void Lineas(FakeConsultaLineas consulta, FakeProductosClient productos)
    {
        consulta.Lineas.Clear();
        consulta.Lineas.AddRange(
        [
            new LineaVendida(Utc(12, 2), 1, "Leche Entera 1L", 10, 70m),
            new LineaVendida(Utc(12, 9), 2, "Queso 500 g", 2, 50m),
            new LineaVendida(Utc(12, 9), 3, "Cola 2L", 20, 200m),
            new LineaVendida(Utc(12, 10), 4, "Galletas", 1, 10m)
        ]);
        productos.Error = null;
        productos.Nombres.Clear();
        productos.Nombres.AddRange(["Snacks", "Lácteos", "Bebidas"]);
        productos.Categorias[1] = "Lácteos";
        productos.Categorias[2] = "Lácteos";
        productos.Categorias[3] = "Bebidas";
        productos.Categorias[4] = "Snacks";
    }

    public static string Texto(byte[] pdf)
    {
        using var documento = PdfDocument.Open(pdf);
        return string.Join("\n", documento.GetPages().Select(p => string.Join(" ", p.GetWords().Select(w => w.Text))));
    }
}

public class FiltrosDeReporteTests
{
    private readonly FakeVentasClient _ventas = new();
    private readonly FakeClientesClient _clientes = new();

    private Task<Result<ReporteListaVentas>> Reporte(ConsultaListaVentas consulta)
    {
        Datos.Ventas(_ventas);
        return new ListaVentasService(_ventas, _clientes).ReporteAsync(consulta, CancellationToken.None);
    }

    [Fact]
    public async Task Filtra_por_periodo_en_hora_de_Bolivia_y_calcula_los_totales_con_las_confirmadas()
    {
        var r = await Reporte(new ConsultaListaVentas(1, 10, Desde: "2026-12-01", Hasta: "2026-12-31"));

        Assert.Equal([4, 3, 2], r.Value.Ventas.Select(v => v.Id));
        Assert.Equal(new TotalesVentas(2, 100m, 50m, 60m, 1), r.Value.Totales);
    }

    [Fact]
    public async Task Combina_estado_cliente_y_orden()
    {
        var r = await Reporte(new ConsultaListaVentas(1, 10, "total", false, Estado: "confirmada", ClienteId: 4));

        Assert.Equal([2], r.Value.Ventas.Select(v => v.Id));
        Assert.Equal("Ana Rojas", r.Value.Cliente);
        Assert.Equal("Confirmada", r.Value.Estado);
    }

    [Fact]
    public async Task Hasta_menor_que_Desde_se_rechaza_sin_consultar_a_Ventas()
    {
        var r = await Reporte(new ConsultaListaVentas(1, 10, Desde: "2026-12-08", Hasta: "2026-12-01"));

        Assert.True(r.IsFail);
        Assert.Equal(Periodo.MensajeOrden, r.Error);
        Assert.Empty(_ventas.Llamadas);
    }

    [Theory]
    [InlineData("08/12/2026", null, Periodo.MensajeDesdeNoValida)]
    [InlineData(null, "2026-13-01", Periodo.MensajeHastaNoValida)]
    public void Las_fechas_mal_escritas_tienen_su_propio_mensaje(string? desde, string? hasta, string mensaje) =>
        Assert.Equal(mensaje, Periodo.Crear(desde, hasta).Error);

    private static Task<Result<VentasPorCategoriaDto>> PorCategoria(ConsultaVentasPorCategoria consulta)
    {
        var lineas = new FakeConsultaLineas();
        var productos = new FakeProductosClient();
        Datos.Lineas(lineas, productos);
        return new VentasPorCategoriaService(lineas, productos).ObtenerAsync(consulta, CancellationToken.None);
    }

    [Fact]
    public async Task Agrupa_por_categoria_con_semanas_y_productos_mas_vendidos()
    {
        var r = (await PorCategoria(new ConsultaVentasPorCategoria())).Value;

        Assert.Equal(["Bebidas", "Lácteos", "Snacks"], r.Categorias.Select(c => c.Categoria));
        Assert.Equal((330m, 33L, "Bebidas"), (r.MontoTotal, r.Unidades, r.CategoriaLider));
        Assert.Equal([new DateOnly(2026, 11, 30), new DateOnly(2026, 12, 7)], r.Semanas.Select(s => s.Semana));
        Assert.Equal("Cola 2L", r.TopProductos[0].Producto);
        Assert.Equal(["Bebidas", "Lácteos", "Snacks"], r.CategoriasDisponibles);
    }

    [Theory]
    [InlineData("Lácteos", null, 120, 1)]
    [InlineData("Todas", "2", 320, 2)]
    public async Task Respeta_la_categoria_y_las_primeras_N(string categoria, string? primeras, int monto, int cantidad)
    {
        var r = (await PorCategoria(new ConsultaVentasPorCategoria(Categoria: categoria, Primeras: primeras))).Value;

        Assert.Equal((decimal)monto, r.MontoTotal);
        Assert.Equal(cantidad, r.Categorias.Count);
        Assert.Equal((decimal)monto, r.Semanas.Sum(s => s.Monto));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("1.5")]
    [InlineData("dos")]
    public async Task Primeras_N_debe_ser_un_entero_positivo(string primeras)
    {
        var r = await PorCategoria(new ConsultaVentasPorCategoria(Primeras: primeras));

        Assert.Equal(VentasPorCategoriaService.MensajePrimeras, r.Error);
    }
}

public class ReportesPdfEndpointsTests(ReportesApiFactory fabrica) : IClassFixture<ReportesApiFactory>
{
    private HttpClient Cliente(string? rol = "Cajero")
    {
        var cliente = fabrica.CreateClient();
        if (rol is not null) cliente.DefaultRequestHeaders.Add("X-Rol", rol);
        Datos.Ventas(fabrica.Ventas);
        Datos.Lineas(fabrica.Lineas, fabrica.Productos);
        return cliente;
    }

    private static async Task<byte[]> Pdf(HttpResponseMessage respuesta, string nombre)
    {
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Equal("application/pdf", respuesta.Content.Headers.ContentType!.MediaType);
        Assert.Matches($"^{nombre}_\\d{{4}}-\\d{{2}}-\\d{{2}}\\.pdf$", respuesta.Content.Headers.ContentDisposition!.FileName!.Trim('"'));
        var bytes = await respuesta.Content.ReadAsByteArrayAsync();
        Assert.Equal("%PDF", Encoding.ASCII.GetString(bytes, 0, 4));
        return bytes;
    }

    [Fact]
    public async Task La_lista_de_ventas_en_PDF_respeta_los_filtros_y_firma_con_el_usuario()
    {
        var respuesta = await Cliente().GetAsync("/api/reportes/lista-ventas/pdf?desde=2026-12-01&hasta=2026-12-31");

        var texto = Datos.Texto(await Pdf(respuesta, "lista-ventas"));

        Assert.Contains("Lista de ventas", texto);
        Assert.Contains("Reporte generado: jperez", texto);
        Assert.Contains("Del 01/12/2026 al 31/12/2026", texto);
        Assert.Contains("Ana Rojas", texto);
        Assert.Contains("Beto Cruz", texto);
        Assert.DoesNotContain("Cliente Noviembre", texto);
        Assert.Contains("Bs. 100,00", texto);
        Assert.Contains("Página 1 de", texto);
    }

    [Fact]
    public async Task Ventas_por_categoria_en_PDF_tiene_dos_paginas_y_firma_con_el_usuario()
    {
        var respuesta = await Cliente("Administrador").GetAsync("/api/reportes/ventas-por-categoria/pdf");

        var bytes = await Pdf(respuesta, "ventas-por-categoria");

        using var documento = PdfDocument.Open(bytes);
        Assert.Equal(2, documento.NumberOfPages);
        var texto = Datos.Texto(bytes);
        Assert.Contains("Reporte generado: jperez", texto);
        Assert.Contains("Página 2 de 2", texto);
        Assert.Contains("Detalle por categoría", texto);
        Assert.Contains("Cola 2L", texto);
    }

    [Theory]
    [InlineData("lista-ventas/pdf")]
    [InlineData("ventas-por-categoria/pdf")]
    [InlineData("ventas-por-categoria")]
    public async Task Un_periodo_invertido_responde_400_con_mensaje_claro(string ruta)
    {
        var r = await Cliente().GetAsync($"/api/reportes/{ruta}?desde=2026-12-08&hasta=2026-12-01");

        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        Assert.Contains("no puede ser anterior", await r.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("lista-ventas/pdf")]
    [InlineData("ventas-por-categoria/pdf")]
    public async Task Los_PDF_exigen_sesion(string ruta) =>
        Assert.Equal(HttpStatusCode.Unauthorized, (await Cliente(null).GetAsync($"/api/reportes/{ruta}")).StatusCode);

    [Fact]
    public async Task Si_Productos_no_responde_ventas_por_categoria_devuelve_503()
    {
        var cliente = Cliente();
        fabrica.Productos.Error = "caído";

        var r = await cliente.GetAsync("/api/reportes/ventas-por-categoria/pdf");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, r.StatusCode);
    }
}
