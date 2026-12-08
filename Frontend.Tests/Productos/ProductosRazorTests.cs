using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.WebUtilities;
using PuntoMarket.Frontend.Catalogos;

namespace PuntoMarket.Frontend.Tests.Productos;

public sealed class ProductosRazorTests : IClassFixture<ProductosWebFixture>
{
    private readonly ProductosWebFixture web;
    public ProductosRazorTests(ProductosWebFixture web) { this.web = web; web.Restablecer(); }
    private const string Filtros = "Busqueda=Arroz%20%26%20agua&Estado=Activos&OrdenarPor=PrecioVenta&Descendente=true&Pagina=2&TamanoPagina=25";

    private static Dictionary<string, string> Datos(string stock = "50") => new()
    {
        ["Form.Codigo"] = "SKU-1", ["Form.Nombre"] = "Arroz de prueba",
        ["Form.Costo"] = "10", ["Form.PrecioVenta"] = "15", ["Form.CategoriaId"] = "1",
        ["Form.EmpaqueId"] = "2", ["Form.ProveedorId"] = "proveedor-prueba", ["Form.StockInicial"] = stock
    };

    [Fact]
    public async Task ListadoRenderizaStockPositivoYCeroYConservaMonedaFiltrosYPaginacion()
    {
        using var client = await web.ClienteAsync();
        var html = WebUtility.HtmlDecode(await client.GetStringAsync("/Productos?" + Filtros));
        Assert.Contains("<th scope=\"col\">Stock</th>", html);
        Assert.Matches(@"<td>50</td>\s*<td>Activo</td>", html);
        Assert.Matches(@"<td>0</td>\s*<td>Activo</td>", html);
        Assert.Contains("1.234,50", html);
        Assert.Contains("1.000,00", html);
        Assert.Contains("Página 2 de 3", html);
        var siguiente = Regex.Match(html, @"<a(?=[^>]*aria-label=""Página siguiente"")(?=[^>]*href=""([^""]+)"")[^>]*>");
        Assert.True(siguiente.Success);
        ComprobarFiltros(siguiente.Groups[1].Value, "3");
        var detalle = Regex.Match(html, @"<form[^>]+action=""([^""]*handler=Detalle[^""]*)""");
        Assert.True(detalle.Success);
        ComprobarFiltros(detalle.Groups[1].Value, "2");
        var consulta = web.Peticiones.Last(p => p.Ruta == "/api/productos");
        Assert.Equal("Bearer sesion-sintetica-productos", consulta.Autorizacion);
        Assert.Equal("Arroz & agua", QueryHelpers.ParseQuery(consulta.Query)["busqueda"]);
        Assert.DoesNotContain("value=\"Stock\"", html);
        Assert.Contains("data-productos-search", html);
    }

    [Fact]
    public async Task ListadoVacioUsaSieteColumnas()
    {
        using var client = await web.ClienteAsync();
        var html = await client.GetStringAsync("/Productos?Busqueda=VACIO");
        Assert.Contains("colspan=\"7\"", html);
        Assert.Contains("No hay productos para mostrar", html);
    }

    [Theory]
    [InlineData(50)]
    [InlineData(0)]
    public async Task DetalleMuestraStockYFechaDeBoliviaEnElModalExistente(int stock)
    {
        web.StockActual = stock;
        using var client = await web.ClienteAsync();
        using var response = await ProductosWebFixture.PostAsync(client, "/Productos?handler=Detalle&" + Filtros, new() { ["id"] = "1" });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        Assert.Matches($@"<dt>Stock</dt>\s*<dd>{stock}</dd>", html);
        Assert.Contains("07/12/2026 23:30", html);
        Assert.Contains("1.234,50", html);
        Assert.Matches(@"id=""productoDetalleModal""[^>]*data-auto-open=""true""", html);
    }

    [Fact]
    public async Task NuevoAbreModalConCeroYRestriccionesHtmlDeEntero()
    {
        using var client = await web.ClienteAsync();
        using var response = await ProductosWebFixture.PostAsync(client, "/Productos?handler=Nuevo&" + Filtros);
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        var input = Regex.Match(html, @"<input[^>]*name=""Form.StockInicial""[^>]*>").Value;
        Assert.NotEmpty(input);
        foreach (var atributo in new[] { "type=\"number\"", "min=\"0\"", "max=\"2147483647\"", "step=\"1\"", "required", "value=\"0\"" })
            Assert.Contains(atributo, input);
        Assert.Contains("Stock inicial *", html);
        Assert.Matches(@"id=""productoModal""[^>]*data-auto-open=""true""", html);
        Assert.DoesNotContain("validation-summary-errors", html);
        Assert.DoesNotContain("producto-stock-actual", html);
        Assert.Contains("productos-formulario.js", html);
    }

    [Theory]
    [InlineData("0", 0)]
    [InlineData("50", 50)]
    [InlineData("2147483647", int.MaxValue)]
    public async Task GuardarAltaEnviaStockInicialYConservaFiltros(string valor, int esperado)
    {
        using var client = await web.ClienteAsync();
        using var response = await ProductosWebFixture.PostAsync(client, "/Productos?handler=Guardar&" + Filtros, Datos(valor));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        ComprobarFiltros(response.Headers.Location!.OriginalString, "2");
        var peticion = Assert.Single(web.Peticiones, p => p.Metodo == "POST");
        Assert.Equal(esperado, peticion.Cuerpo!.Value.GetProperty("stock").GetInt32());
        Assert.False(peticion.Cuerpo.Value.TryGetProperty("stockInicial", out _));
    }

    [Theory]
    [InlineData("-1")]
    [InlineData("1.5")]
    [InlineData("1,5")]
    [InlineData("texto")]
    [InlineData("2147483648")]
    [InlineData("-2147483649")]
    [InlineData("")]
    public async Task RazorRechazaStockInvalidoSinInvocarAltaYConservaLosDemasDatos(string valor)
    {
        using var client = await web.ClienteAsync();
        using var response = await ProductosWebFixture.PostAsync(client, "/Productos?handler=Guardar&" + Filtros, Datos(valor));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        Assert.Contains(ProductoFormVm.ErrorStockInicial, html);
        Assert.Contains("placeholder=\"Se genera al escribir el nombre\"", html);
        Assert.Contains("value=\"Arroz de prueba\"", html);
        Assert.Matches(@"<option(?=[^>]*value=""1"")(?=[^>]*selected=""selected"")[^>]*>Alimentos", html);
        Assert.Matches(@"<option(?=[^>]*value=""2"")(?=[^>]*selected=""selected"")[^>]*>Bolsa", html);
        Assert.Matches(@"id=""productoModal""[^>]*data-auto-open=""true""", html);
        Assert.DoesNotContain(web.Peticiones, p => p.Metodo == "POST");
        var form = Regex.Match(html, @"<form[^>]+action=""([^""]*handler=Guardar[^""]*)""");
        Assert.True(form.Success);
        ComprobarFiltros(form.Groups[1].Value, "2");
    }

    [Fact]
    public async Task ErrorStockDeApiSeAsociaAlCampoInicialSinCerrarElModal()
    {
        web.RechazarAlta = true;
        using var client = await web.ClienteAsync();
        using var response = await ProductosWebFixture.PostAsync(client, "/Productos?handler=Guardar", Datos());
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        Assert.Contains("data-valmsg-for=\"Form.StockInicial\"", html);
        Assert.Contains("Stock rechazado por la API.", html);
        Assert.Contains("value=\"50\"", html);
        Assert.Matches(@"id=""productoModal""[^>]*data-auto-open=""true""", html);
    }

    [Fact]
    public async Task EditarMuestraStockComoTextoSinControlDeInventarioEnElFormulario()
    {
        using var client = await web.ClienteAsync();
        using var response = await ProductosWebFixture.PostAsync(client, "/Productos?handler=Editar&" + Filtros, new() { ["id"] = "1" });
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        Assert.Matches(@"<output[^>]+id=""producto-stock-actual""[^>]*>50</output>", html);
        Assert.DoesNotContain("name=\"Form.StockInicial\"", html);
        Assert.DoesNotContain("name=\"Form.Stock\"", html);
        Assert.Contains("Guardar cambios", html);
        Assert.Contains("Desactivar producto", html);
    }

    [Theory]
    [InlineData("50")]
    [InlineData("texto")]
    [InlineData("-1")]
    public async Task EdicionComercialOmiteStockManipuladoYConservaUnDescuentoDeVenta(string inventarioEnviado)
    {
        using var client = await web.ClienteAsync();
        using var abrir = await ProductosWebFixture.PostAsync(client, "/Productos?handler=Editar", new() { ["id"] = "1" });
        web.StockActual = 47;
        var datos = Datos(inventarioEnviado);
        datos["EditarId"] = "1";
        datos["Form.Nombre"] = "Nombre comercial actualizado";
        datos["Form.MotivoCambioPrecio"] = "Actualización comercial";
        datos["Form.Stock"] = "999";
        using var response = await ProductosWebFixture.PostAsync(client, "/Productos?handler=Guardar&" + Filtros, datos);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(47, web.StockActual);
        var guardado = Assert.Single(web.Peticiones, p => p.Metodo == "PUT");
        var json = guardado.Cuerpo!.Value;
        Assert.DoesNotContain(json.EnumerateObject(), p => p.Name.Contains("stock", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("Nombre comercial actualizado", json.GetProperty("nombre").GetString());
        Assert.Equal("Actualización comercial", json.GetProperty("motivoCambioPrecio").GetString());
        ComprobarFiltros(response.Headers.Location!.OriginalString, "2");
    }

    [Fact]
    public async Task EdicionConErrorComercialMuestraStockRecienteYConservaDatos()
    {
        web.StockActual = 47;
        using var client = await web.ClienteAsync();
        var datos = Datos(); datos["EditarId"] = "1"; datos["Form.CategoriaId"] = "0";
        using var response = await ProductosWebFixture.PostAsync(client, "/Productos?handler=Guardar", datos);
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        Assert.Matches(@"<output[^>]+id=""producto-stock-actual""[^>]*>47</output>", html);
        Assert.Contains("value=\"Arroz de prueba\"", html);
        Assert.DoesNotContain(web.Peticiones, p => p.Metodo == "PUT");
        Assert.DoesNotContain("name=\"Form.StockInicial\"", html);
    }

    [Fact]
    public async Task BuscadorDeNuevaVentaConservaContratoYProductosActivosConStockCero()
    {
        using var client = await web.ClienteAsync("cajero1");
        using var response = await client.GetAsync("/Ventas/Nueva?handler=BuscarProductos&q=Arroz%20%26%20agua");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.True(json.RootElement.GetProperty("ok").GetBoolean());
        var items = json.RootElement.GetProperty("items").EnumerateArray().ToArray();
        Assert.Equal(2, items.Length);
        Assert.Equal(2, items[1].GetProperty("id").GetInt32());
        foreach (var item in items)
            Assert.Equal(new[] { "codigo", "id", "nombre", "precioVenta", "stock" }, item.EnumerateObject().Select(p => p.Name).OrderBy(n => n));
        Assert.Equal("SKU-1", items[0].GetProperty("codigo").GetString());
        Assert.Equal("Arroz de prueba", items[0].GetProperty("nombre").GetString());
        Assert.Equal(1234.5m, items[0].GetProperty("precioVenta").GetDecimal());
        var query = QueryHelpers.ParseQuery(web.Peticiones.Last(p => p.Ruta == "/api/productos").Query);
        Assert.Equal("Activos", query["estado"]);
        Assert.Equal("Nombre", query["ordenarPor"]);
        Assert.Equal("Arroz & agua", query["busqueda"]);
        Assert.Equal("1", query["pagina"]);
        Assert.Equal("10", query["tamanoPagina"]);
        Assert.False(query.ContainsKey("stock"));
    }

    [Fact]
    public async Task CajeroVeStockYDetalleSinAccionesDeEscritura()
    {
        using var client = await web.ClienteAsync("cajero1");
        var html = WebUtility.HtmlDecode(await client.GetStringAsync("/Productos"));
        Assert.Contains("<th scope=\"col\">Stock</th>", html);
        Assert.Contains("<td>0</td>", html);
        Assert.DoesNotContain("handler=Editar", html);
        Assert.DoesNotContain("handler=Nuevo", html);
        using var response = await ProductosWebFixture.PostAsync(client, "/Productos?handler=Guardar", Datos());
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.DoesNotContain(web.Peticiones, p => p.Metodo == "POST");
    }

    [Fact]
    public async Task ElAltaMuestraElCodigoComoVistaPreviaDeSoloLectura()
    {
        using var client = await web.ClienteAsync();
        using var response = await ProductosWebFixture.PostAsync(client, "/Productos?handler=Nuevo", new());
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        var campo = Regex.Match(html, @"<input[^>]*name=""Form.Codigo""[^>]*>").Value;
        Assert.Contains("readonly", campo);
        Assert.Contains("data-code-preview-url=\"/Productos?handler=CodigoSugerido\"", campo);
        Assert.Contains("data-code-preview-source=\"#Form_Nombre\"", campo);
        Assert.Contains("Código sugerido; se confirma al guardar.", html);
        Assert.Contains("/js/productos-codigo.mjs", html);
    }

    [Fact]
    public async Task LaEdicionNoPideCodigoSugerido()
    {
        using var client = await web.ClienteAsync();
        using var response = await ProductosWebFixture.PostAsync(client, "/Productos?handler=Editar", new() { ["id"] = "1" });
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Matches(@"<input[^>]*name=""Form.Codigo""[^>]*value=""SKU-1""", html);
        Assert.DoesNotContain("data-code-preview-url", html);
    }

    [Fact]
    public async Task LaConsultaDelCodigoSugeridoPasaPorElGatewayConLaSesion()
    {
        using var client = await web.ClienteAsync();

        var json = await client.GetStringAsync("/Productos?handler=CodigoSugerido&nombre=Pl%C3%A1tano");

        Assert.Contains("\"codigo\":\"PLA-001\"", json);
        var peticion = Assert.Single(web.Peticiones, p => p.Ruta == "/api/productos/codigo-sugerido");
        Assert.Equal("Plátano", QueryHelpers.ParseQuery(peticion.Query)["nombre"]);
        Assert.NotNull(peticion.Autorizacion);
    }

    [Fact]
    public async Task ElCajeroNoPuedePedirCodigosSugeridos()
    {
        using var client = await web.ClienteAsync("cajero1");

        using var response = await client.GetAsync("/Productos?handler=CodigoSugerido&nombre=Arroz");

        Assert.NotEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotContain(web.Peticiones, p => p.Ruta == "/api/productos/codigo-sugerido");
    }

    [Fact]
    public async Task ElAvisoDeAltaMuestraElCodigoAsignado()
    {
        using var client = await web.ClienteAsync();
        using var alta = await ProductosWebFixture.PostAsync(client, "/Productos?handler=Guardar", Datos());

        var html = WebUtility.HtmlDecode(await client.GetStringAsync(alta.Headers.Location!.OriginalString));

        Assert.Contains("Producto guardado correctamente con el código SKU-1.", html);
    }

    private static void ComprobarFiltros(string ruta, string pagina)
    {
        var uri = new Uri(new Uri("http://frontend.test"), ruta);
        var query = QueryHelpers.ParseQuery(uri.Query);
        Assert.Equal("Arroz & agua", query["Busqueda"]);
        Assert.Equal("Activos", query["Estado"]);
        Assert.Equal("PrecioVenta", query["OrdenarPor"]);
        Assert.Equal("True", query["Descendente"]);
        Assert.Equal(pagina, query["Pagina"]);
        Assert.Equal("25", query["TamanoPagina"]);
    }

    [Fact]
    public async Task AltaValidaLongitudesDespuesDelTrimeoEnElEnlaceRazorReal()
    {
        using var client = await web.ClienteAsync();
        var datos = Datos();
        datos["Form.Nombre"] = "  " + new string('ñ', 150) + "  ";
        using var response = await ProductosWebFixture.PostAsync(client, "/Productos?handler=Guardar", datos);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var body = Assert.Single(web.Peticiones, p => p.Metodo == "POST").Cuerpo!.Value;
        Assert.Equal(JsonValueKind.Null, body.GetProperty("codigo").ValueKind);
        Assert.Equal(new string('ñ', 150), body.GetProperty("nombre").GetString());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GuardarNormalizaNombreEnAltaYEdicionAntesDeEnviarAlGateway(bool editar)
    {
        using var client = await web.ClienteAsync();
        var datos = Datos();
        datos["Form.Nombre"] = "  Arroz   1 kg  ";
        if (editar) datos["EditarId"] = "1";
        using var response = await ProductosWebFixture.PostAsync(client, "/Productos?handler=Guardar", datos);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var body = Assert.Single(web.Peticiones, p => p.Metodo == (editar ? "PUT" : "POST")).Cuerpo!.Value;
        Assert.Equal("Arroz 1 kg", body.GetProperty("nombre").GetString());
        if (editar) Assert.False(body.TryGetProperty("stock", out _));
        else Assert.Equal(50, body.GetProperty("stock").GetInt32());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RazorEscapaNombreRemotoEnTextoYEnAtributosAunqueLaApiDevolvieraHtml(bool detalle)
    {
        web.NombreProducto = "<img src=x onerror=\"alert('ataque-xss')\">";
        using var client = await web.ClienteAsync();
        string html;
        if (detalle)
        {
            using var response = await ProductosWebFixture.PostAsync(client, "/Productos?handler=Detalle", new() { ["id"] = "1" });
            html = await response.Content.ReadAsStringAsync();
        }
        else html = await client.GetStringAsync("/Productos");
        Assert.Contains("&lt;img src=x", html);
        Assert.Contains("&quot;", html);
        Assert.DoesNotContain("<img src=x", html);
        Assert.Contains("data-nombre=\"&lt;img", html);
        if (detalle) Assert.Matches(@"<dd>&lt;img[^<]*</dd>", html);
    }

    [Fact]
    public async Task ErrorDeFormularioConservaYEscapaElValorIntroducido()
    {
        web.RechazarAlta = true;
        using var client = await web.ClienteAsync();
        var datos = Datos(); datos["Form.Nombre"] = "<script>alert('dato-hostil')</script>";
        using var response = await ProductosWebFixture.PostAsync(client, "/Productos?handler=Guardar", datos);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("&lt;script&gt;", html);
        Assert.DoesNotContain("<script>alert", html);
        Assert.Contains("Stock rechazado por la API.", WebUtility.HtmlDecode(html));
    }
}
