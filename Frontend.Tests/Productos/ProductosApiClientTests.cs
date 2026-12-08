using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;
using PuntoMarket.Frontend.Catalogos;
using Xunit.Abstractions;

namespace PuntoMarket.Frontend.Tests.Productos;

public sealed class ProductosApiClientTests(ITestOutputHelper output)
{
    internal static ProductoFormVm Formulario(int? stock = 50) => new()
    {
        Codigo = "SKU-1", Nombre = "Arroz de prueba", Costo = 10, PrecioVenta = 15,
        CategoriaId = 1, EmpaqueId = 2, ProveedorId = "proveedor-prueba",
        MotivoCambioPrecio = "Cambio comercial", StockInicial = stock
    };

    internal static ProductoVm Producto(int stock = 50) => new(1, "SKU-1", "Arroz de prueba",
        1000, 1234.5m, 1, 2, "proveedor-prueba", true, "admin", null,
        new DateTime(2026, 12, 8, 3, 30, 0, DateTimeKind.Utc), null, stock);

    private sealed class Gateway : HttpMessageHandler
    {
        public object Respuesta { get; init; } = Producto();
        public HttpStatusCode Estado { get; init; } = HttpStatusCode.OK;
        public Uri? Uri { get; private set; }
        public string? Cuerpo { get; private set; }
        public HttpMethod? Metodo { get; private set; }
        public string? Bearer { get; private set; }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Uri = request.RequestUri;
            Metodo = request.Method;
            Bearer = request.Headers.Authorization?.Parameter;
            Cuerpo = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
            return new(Estado) { Content = JsonContent.Create(Respuesta) };
        }
    }

    private static HttpClient Cliente(Gateway gateway)
    {
        var http = new HttpClient(gateway) { BaseAddress = new Uri("http://gateway.test/") };
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "sesion-sintetica");
        return http;
    }

    [Theory]
    [InlineData(0)]
    [InlineData(50)]
    [InlineData(int.MaxValue)]
    public async Task ObtenerDeserializaStockYConservaCamposComerciales(int stock)
    {
        using var gateway = new Gateway { Respuesta = Producto(stock) };
        using var http = Cliente(gateway);
        var resultado = await new ProductosApiClient(http).ObtenerAsync(1, default);
        Assert.True(resultado.Ok);
        Assert.Equal(Producto(stock), resultado.Data);
        Assert.Equal(HttpMethod.Get, gateway.Metodo);
        Assert.Equal("/api/productos/1", gateway.Uri!.AbsolutePath);
        Assert.Equal("sesion-sintetica", gateway.Bearer);
    }

    [Fact]
    public async Task ListarConservaBusquedaActivosOrdenYPaginacionSinFiltrarStockCero()
    {
        using var gateway = new Gateway { Respuesta = new PaginaProductosVm([Producto(0)], 2, 25, 30, 2) };
        using var http = Cliente(gateway);
        var resultado = await new ProductosApiClient(http).ListarAsync("Arroz & agua", "Activos", "Nombre", false, 2, 25, default);
        Assert.True(resultado.Ok);
        Assert.Equal(0, Assert.Single(resultado.Data!.Items).Stock);
        Assert.Equal(2, resultado.Data.Pagina);
        Assert.Equal(30, resultado.Data.Total);
        var query = QueryHelpers.ParseQuery(gateway.Uri!.Query);
        Assert.Equal("Arroz & agua", query["busqueda"]);
        Assert.Equal("Activos", query["estado"]);
        Assert.Equal("Nombre", query["ordenarPor"]);
        Assert.Equal("False", query["descendente"]);
        Assert.Equal("2", query["pagina"]);
        Assert.Equal("25", query["tamanoPagina"]);
        Assert.False(query.ContainsKey("stock"));
        Assert.Null(gateway.Cuerpo);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(50)]
    [InlineData(int.MaxValue)]
    public async Task PostEnviaStockInicialComoEnteroEnElJsonReal(int stock)
    {
        using var gateway = new Gateway { Estado = HttpStatusCode.Created, Respuesta = Producto(stock) };
        using var http = Cliente(gateway);
        var form = Formulario(stock);
        Assert.True((await new ProductosApiClient(http).GuardarAsync(null, form, default)).Ok);
        Assert.Equal(HttpMethod.Post, gateway.Metodo);
        Assert.Equal("/api/productos", gateway.Uri!.AbsolutePath);
        using var json = JsonDocument.Parse(gateway.Cuerpo!);
        output.WriteLine("POST /api/productos: " + gateway.Cuerpo);
        Assert.Equal(stock, json.RootElement.GetProperty("stock").GetInt32());
        Assert.False(json.RootElement.TryGetProperty("stockInicial", out _));
        ComprobarCamposComerciales(json.RootElement, form);
        Assert.Equal(9, json.RootElement.EnumerateObject().Count());
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(50)]
    [InlineData(int.MaxValue)]
    public async Task PutOmiteInventarioInclusoSiElFormularioContieneUnValorAntiguo(int? stock)
    {
        using var gateway = new Gateway { Respuesta = Producto(47) };
        using var http = Cliente(gateway);
        var form = Formulario(stock);
        var resultado = await new ProductosApiClient(http).GuardarAsync(1, form, default);
        Assert.True(resultado.Ok);
        Assert.Equal(47, resultado.Data!.Stock);
        Assert.Equal(HttpMethod.Put, gateway.Metodo);
        Assert.Equal("/api/productos/1", gateway.Uri!.AbsolutePath);
        using var json = JsonDocument.Parse(gateway.Cuerpo!);
        output.WriteLine("PUT /api/productos/1: " + gateway.Cuerpo);
        Assert.DoesNotContain(json.RootElement.EnumerateObject(), p => p.Name.Contains("stock", StringComparison.OrdinalIgnoreCase));
        ComprobarCamposComerciales(json.RootElement, form);
        Assert.Equal(8, json.RootElement.EnumerateObject().Count());
    }

    [Theory]
    [InlineData(400)]
    [InlineData(401)]
    [InlineData(403)]
    [InlineData(404)]
    [InlineData(409)]
    [InlineData(503)]
    public async Task GuardarConservaTratamientoDeErroresSinExponerDetalleTecnico(int status)
    {
        using var gateway = new Gateway
        {
            Estado = (HttpStatusCode)status,
            Respuesta = new { detail = "Detalle remoto", code = "Producto.StockInvalido", errors = new { stock = new[] { "Stock inválido" } } }
        };
        using var http = Cliente(gateway);
        var resultado = await new ProductosApiClient(http).GuardarAsync(null, Formulario(), default);
        Assert.False(resultado.Ok);
        Assert.Equal(status, resultado.Status);
        Assert.Equal("Producto.StockInvalido", resultado.Codigo);
        if (status is 400 or 404 or 409) Assert.Equal("Detalle remoto", resultado.Mensaje);
        else Assert.DoesNotContain("Detalle remoto", resultado.Mensaje);
        if (status < 500) Assert.Equal("Stock inválido", Assert.Single(resultado.ErroresCampos!["stock"]));
        else Assert.Null(resultado.ErroresCampos);
    }

    private static void ComprobarCamposComerciales(JsonElement json, ProductoFormVm form)
    {
        Assert.Equal(form.Codigo, json.GetProperty("codigo").GetString());
        Assert.Equal(form.Nombre, json.GetProperty("nombre").GetString());
        Assert.Equal(form.Costo, json.GetProperty("costo").GetDecimal());
        Assert.Equal(form.PrecioVenta, json.GetProperty("precioVenta").GetDecimal());
        Assert.Equal(form.CategoriaId, json.GetProperty("categoriaId").GetInt32());
        Assert.Equal(form.EmpaqueId, json.GetProperty("empaqueId").GetInt32());
        Assert.Equal(form.ProveedorId, json.GetProperty("proveedorId").GetString());
        Assert.Equal(form.MotivoCambioPrecio, json.GetProperty("motivoCambioPrecio").GetString());
    }
}
