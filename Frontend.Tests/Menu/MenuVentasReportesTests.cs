using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using PuntoMarket.Frontend;
using Xunit;

namespace PuntoMarket.Frontend.Tests.Menu;

public sealed class MenuVentasReportesTests : IAsyncLifetime
{
    private WebApplication gateway = null!;
    private WebApplication frontend = null!;

    public async Task InitializeAsync()
    {
        gateway = WebApplication.CreateBuilder().Build();
        gateway.Urls.Add("http://127.0.0.1:0");
        gateway.MapPost("/api/auth/login", async (HttpContext contexto) =>
        {
            var cuerpo = await contexto.Request.ReadFromJsonAsync<Dictionary<string, string>>();
            return Results.Json(new
            {
                accessToken = "token-de-prueba",
                expiresIn = 1800,
                username = cuerpo!["username"],
                nombreCompleto = "Usuario de prueba",
                rol = cuerpo["username"] == "admin" ? "Administrador" : "Cajero",
                debeCambiarPassword = false
            });
        });
        gateway.MapGet("/api/ventas", () => Results.Json(new
        {
            items = Array.Empty<object>(), pagina = 1, tamanoPagina = 10, total = 0, totalPaginas = 0
        }));
        gateway.MapGet("/api/reportes/ventas-por-categoria", () => Results.Json(new
        {
            montoTotal = 70m, unidades = 10, categoriaLider = "Lácteos",
            categorias = new[] { new { categoria = "Lácteos", unidades = 10, monto = 70m, porcentaje = 100m } },
            semanas = new[] { new { semana = "2026-12-07", monto = 70m } },
            topProductos = new[] { new { producto = "Leche </script>", categoria = "Lácteos", unidades = 10, monto = 70m } },
            categoriasDisponibles = new[] { "Lácteos" }
        }));
        gateway.MapGet("/api/reportes/ventas-por-categoria/pdf", () => Results.File("%PDF-1.7"u8.ToArray(), "application/pdf"));
        gateway.MapGet("/api/reportes/lista-ventas", () => Results.Json(new
        {
            items = Array.Empty<object>(), pagina = 1, tamanoPagina = 10, total = 0, totalPaginas = 0
        }));
        await gateway.StartAsync();

        frontend = FrontendBootstrap.Crear([$"--GatewayApi:BaseUrl={Direccion(gateway)}/", "--applicationName=PuntoMarket.Frontend"]);
        frontend.Urls.Add("http://127.0.0.1:0");
        await frontend.StartAsync();
    }

    public async Task DisposeAsync()
    {
        await frontend.DisposeAsync();
        await gateway.DisposeAsync();
    }

    private static string Direccion(WebApplication aplicacion) =>
        aplicacion.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();

    private async Task<HttpClient> IniciarSesion(string usuario)
    {
        var cliente = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = true })
        {
            BaseAddress = new Uri(Direccion(frontend))
        };
        var pagina = await cliente.GetStringAsync("/Auth/Login");
        var token = Regex.Match(pagina, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;
        var respuesta = await cliente.PostAsync("/Auth/Login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Usuario"] = usuario,
            ["Password"] = "Clave#Prueba1",
            ["__RequestVerificationToken"] = token
        }));
        Assert.Equal(HttpStatusCode.Redirect, respuesta.StatusCode);
        return cliente;
    }

    [Theory]
    [InlineData("cajero1")]
    [InlineData("admin")]
    public async Task Cajero_y_Administrador_ven_Ventas_y_Reportes_en_el_menu(string usuario)
    {
        using var cliente = await IniciarSesion(usuario);

        var html = await cliente.GetStringAsync("/Reportes/VentasPorCategoria");

        Assert.Contains("href=\"/Ventas/Nueva\"", html);
        Assert.Contains("href=\"/Ventas/Historial\"", html);
        Assert.Contains(">Historial de ventas</a>", html);
        Assert.Contains("href=\"/Reportes/ListaVentas\"", html);
        Assert.Contains("href=\"/Reportes/VentasPorCategoria\"", html);
    }

    [Theory]
    [InlineData("/Ventas/Nueva")]
    [InlineData("/Ventas/Historial")]
    [InlineData("/Reportes/ListaVentas")]
    [InlineData("/Reportes/VentasPorCategoria")]
    public async Task Las_paginas_del_menu_responden_200(string ruta)
    {
        using var cliente = await IniciarSesion("cajero1");

        var respuesta = await cliente.GetAsync(ruta);

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
    }

    [Fact]
    public async Task Ventas_por_categoria_muestra_el_detalle_y_entrega_el_PDF()
    {
        using var cliente = await IniciarSesion("cajero1");

        var html = await cliente.GetStringAsync("/Reportes/VentasPorCategoria");
        var pdf = await cliente.GetAsync("/Reportes/VentasPorCategoria?handler=Pdf&Desde=2026-12-01&Hasta=2026-12-31");

        Assert.Contains("Detalle por categor", html);
        Assert.DoesNotContain("Leche </script>", html);
        Assert.Equal("application/pdf", pdf.Content.Headers.ContentType!.MediaType);
        Assert.Equal("inline", pdf.Content.Headers.ContentDisposition!.DispositionType);
    }

    [Fact]
    public async Task El_historial_ofrece_Actualizar_conservando_el_filtro()
    {
        using var cliente = await IniciarSesion("cajero1");

        var html = await cliente.GetStringAsync("/Ventas/Historial?Estado=Anulada");

        Assert.Matches(@"href=""/Ventas/Historial\?Estado=Anulada&amp;Pagina=1"">\s*<i [^>]*></i> Actualizar", html);
    }

    [Fact]
    public async Task Solo_el_logo_lleva_al_inicio()
    {
        using var cliente = await IniciarSesion("admin");

        var html = await cliente.GetStringAsync("/Ventas/Historial");
        var menu = Regex.Match(html, "<nav [^>]*aria-label=\"Naveg.*?</nav>", RegexOptions.Singleline).Value;

        Assert.Matches("<a class=\"navbar-brand\" aria-label=\"Ir al inicio\" href=\"/\">", menu);
        Assert.Single(Regex.Matches(menu, "href=\"/\""));
        Assert.DoesNotContain(">Inicio</a>", menu);
    }

    [Fact]
    public async Task Sin_sesion_el_menu_no_ofrece_Ventas_ni_Reportes()
    {
        using var cliente = new HttpClient { BaseAddress = new Uri(Direccion(frontend)) };

        var html = await cliente.GetStringAsync("/Auth/Login");

        Assert.DoesNotContain("/Ventas/", html);
        Assert.DoesNotContain("/Reportes/", html);
    }
}
