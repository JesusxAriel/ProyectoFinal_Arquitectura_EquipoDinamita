using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PuntoMarket.Frontend.Catalogos;

namespace PuntoMarket.Frontend.Tests.Productos;

public sealed class ProductosWebFixture : IAsyncLifetime
{
    private WebApplication gateway = null!;
    private WebApplication frontend = null!;
    public ConcurrentQueue<Peticion> Peticiones { get; } = new();
    public int StockActual { get; set; } = 50;
    public bool RechazarAlta { get; set; }
    public string? NombreProducto { get; set; }
    public sealed record Peticion(string Metodo, string Ruta, string Query, string? Autorizacion, JsonElement? Cuerpo);

    public void Restablecer()
    {
        StockActual = 50;
        RechazarAlta = false;
        NombreProducto = null;
        Peticiones.Clear();
    }

    public async Task InitializeAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        gateway = builder.Build();
        gateway.Urls.Add("http://127.0.0.1:0");
        gateway.MapPost("/api/auth/login", async (HttpContext context) =>
        {
            var body = await context.Request.ReadFromJsonAsync<Dictionary<string, string>>();
            return Results.Json(new
            {
                accessToken = "sesion-sintetica-productos", expiresIn = 1800,
                username = body!["username"], nombreCompleto = "Usuario de prueba",
                rol = body["username"] == "admin" ? "Administrador" : "Cajero", debeCambiarPassword = false
            });
        });
        gateway.MapGet("/api/productos", (HttpContext context) =>
        {
            Registrar(context);
            var vacio = context.Request.Query["busqueda"] == "VACIO";
            var pagina = int.TryParse(context.Request.Query["pagina"], out var p) ? p : 1;
            var tamano = int.TryParse(context.Request.Query["tamanoPagina"], out var t) ? t : 10;
            ProductoVm[] items = vacio ? [] : [ProductosApiClientTests.Producto(StockActual) with { Nombre = NombreProducto ?? "Arroz de prueba" },
                ProductosApiClientTests.Producto(0) with { Id = 2, Codigo = "SKU-0", Nombre = "Producto sin existencias" }];
            return Results.Json(new PaginaProductosVm(items, pagina, tamano, vacio ? 0 : 60, vacio ? 0 : 3));
        });
        gateway.MapGet("/api/productos/catalogos", () => Results.Json(new CatalogosProductosVm(
            [new(1, "Alimentos")], [new(2, "Bolsa")])));
        gateway.MapGet("/api/productos/codigo-sugerido", (HttpContext context) =>
        {
            Registrar(context);
            return Results.Json(new { codigo = "PLA-001" });
        });
        gateway.MapGet("/api/productos/{id:int}", (HttpContext context, int id) =>
        {
            Registrar(context);
            return Results.Json(ProductosApiClientTests.Producto(id == 2 ? 0 : StockActual) with { Id = id, Nombre = NombreProducto ?? "Arroz de prueba" });
        });
        gateway.MapMethods("/api/productos/{id:int?}", ["POST", "PUT"], async (HttpContext context) =>
        {
            using var doc = await JsonDocument.ParseAsync(context.Request.Body);
            var body = doc.RootElement.Clone();
            Registrar(context, body);
            if (RechazarAlta)
                return Results.Json(new { detail = "Revise el stock inicial.", code = "Producto.StockInvalido",
                    errors = new { stock = new[] { "Stock rechazado por la API." } } }, statusCode: 400);
            if (context.Request.Method == "POST") StockActual = body.GetProperty("stock").GetInt32();
            return Results.Json(ProductosApiClientTests.Producto(StockActual), statusCode: context.Request.Method == "POST" ? 201 : 200);
        });
        gateway.MapGet("/api/proveedores", () => Results.Json(new PaginaVm(
            [new("proveedor-prueba", "Proveedor de prueba", "71234567", null, false, true, "admin", null, DateTime.UtcNow, null)], 1, 100, 1, 1)));
        await gateway.StartAsync();
        frontend = FrontendBootstrap.Crear([$"--GatewayApi:BaseUrl={Direccion(gateway)}/",
            "--applicationName=PuntoMarket.Frontend", "--Logging:LogLevel:Default=None"]);
        frontend.Urls.Add("http://127.0.0.1:0");
        await frontend.StartAsync();
    }

    private void Registrar(HttpContext context, JsonElement? body = null) => Peticiones.Enqueue(new(
        context.Request.Method, context.Request.Path, context.Request.QueryString.Value ?? "",
        context.Request.Headers.Authorization, body));

    private static string Direccion(WebApplication app) => app.Services.GetRequiredService<IServer>()
        .Features.Get<IServerAddressesFeature>()!.Addresses.First();

    public async Task<HttpClient> ClienteAsync(string usuario = "admin")
    {
        var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = true })
        { BaseAddress = new Uri(Direccion(frontend)) };
        var html = await client.GetStringAsync("/Auth/Login");
        using var login = await client.PostAsync("/Auth/Login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Usuario"] = usuario, ["Password"] = "DatoSoloDePrueba1!", ["__RequestVerificationToken"] = Token(html)
        }));
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        return client;
    }

    public static async Task<HttpResponseMessage> PostAsync(HttpClient client, string ruta, Dictionary<string, string>? datos = null)
    {
        var html = await client.GetStringAsync("/Productos");
        var body = new Dictionary<string, string>(datos ?? []) { ["__RequestVerificationToken"] = Token(html) };
        return await client.PostAsync(ruta, new FormUrlEncodedContent(body));
    }

    private static string Token(string html)
    {
        var match = Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"");
        Assert.True(match.Success, "La página debe incluir un token antifalsificación.");
        return WebUtility.HtmlDecode(match.Groups[1].Value);
    }

    public async Task DisposeAsync()
    {
        if (frontend is not null) await frontend.DisposeAsync();
        if (gateway is not null) await gateway.DisposeAsync();
    }
}
