using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PuntoMarket.Reportes.Application.Comprobantes;
using PuntoMarket.Reportes.Application.Ports;
using PuntoMarket.Reportes.Application.Ports.Consultas;
using PuntoMarket.Reportes.Tests.Fakes;
using Xunit;

namespace PuntoMarket.Reportes.Tests.Comprobantes;

public sealed class ReportesApiFactory : WebApplicationFactory<Program>
{
    public FakeComprobanteRepository Comprobantes { get; } = new();
    public FakeVentasClient Ventas { get; } = new();
    public FakeConsultasResumen Consultas { get; } = new();
    public FakeProductosClient Productos { get; } = new();
    public FakeClientesClient Clientes { get; } = new();
    public FakeConsultaLineas Lineas { get; } = new();

    public ReportesApiFactory()
    {
        Environment.SetEnvironmentVariable("ConnectionStrings__MySqlConnection", "Server=localhost;Database=reportes;User ID=prueba;Password=prueba");
        Environment.SetEnvironmentVariable("Ventas__BaseUrl", "http://ventas-ms:8080");
        Environment.SetEnvironmentVariable("Productos__BaseUrl", "http://productos-ms:8080");
        Environment.SetEnvironmentVariable("Clientes__BaseUrl", "http://clientes-ms:8080");
        Environment.SetEnvironmentVariable("RabbitMQ__Host", "localhost");
        Environment.SetEnvironmentVariable("RabbitMQ__User", "prueba");
        Environment.SetEnvironmentVariable("RabbitMQ__Password", "prueba");
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder) =>
        builder.ConfigureServices(servicios =>
        {
            servicios.RemoveAll<IHostedService>();
            servicios.RemoveAll<IComprobanteRepository>();
            servicios.AddSingleton<IComprobanteRepository>(Comprobantes);
            servicios.RemoveAll<IConsultaProductosMasVendidos>();
            servicios.RemoveAll<IConsultaTendenciaDeVentas>();
            servicios.AddSingleton<IConsultaProductosMasVendidos>(Consultas);
            servicios.AddSingleton<IConsultaTendenciaDeVentas>(Consultas);
            servicios.RemoveAll<IConsultaLineasVendidas>();
            servicios.AddSingleton<IConsultaLineasVendidas>(Lineas);
            servicios.RemoveAll<IVentasClient>();
            servicios.AddSingleton<IVentasClient>(Ventas);
            servicios.RemoveAll<IProductosClient>();
            servicios.AddSingleton<IProductosClient>(Productos);
            servicios.RemoveAll<IClientesClient>();
            servicios.AddSingleton<IClientesClient>(Clientes);

            servicios.AddAuthentication("Prueba").AddScheme<AuthenticationSchemeOptions, EsquemaDePrueba>("Prueba", _ => { });
            servicios.PostConfigure<AuthenticationOptions>(o =>
            {
                o.DefaultScheme = "Prueba";
                o.DefaultAuthenticateScheme = "Prueba";
                o.DefaultChallengeScheme = "Prueba";
            });
        });

    private sealed class EsquemaDePrueba(IOptionsMonitor<AuthenticationSchemeOptions> opciones, ILoggerFactory logger, UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(opciones, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (!Request.Headers.TryGetValue("X-Rol", out var rol)) return Task.FromResult(AuthenticateResult.NoResult());

            var identidad = new ClaimsIdentity(
                [new Claim("preferred_username", "jperez"), new Claim(ClaimTypes.Role, rol.ToString())], "Prueba");
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identidad), "Prueba")));
        }
    }
}

public class ComprobantesEndpointsTests(ReportesApiFactory fabrica) : IClassFixture<ReportesApiFactory>
{
    private HttpClient Cliente(string? rol = "Cajero")
    {
        var cliente = fabrica.CreateClient();
        if (rol is not null) cliente.DefaultRequestHeaders.Add("X-Rol", rol);
        return cliente;
    }

    private async Task Sembrar(bool anulado = false)
    {
        var c = ComprobanteEjemplo.Crear();
        if (anulado) c.Anular("Error de digitación");
        await fabrica.Comprobantes.GuardarAsync(c, CancellationToken.None);
    }

    [Fact]
    public async Task Get_de_un_comprobante_inexistente_responde_404_con_mensaje_en_espanol()
    {
        var r = await Cliente().GetAsync("/api/reportes/comprobantes/9999");

        Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);
        var cuerpo = await r.Content.ReadAsStringAsync();
        Assert.Contains("Comprobante no encontrado.", cuerpo);
        Assert.Contains("No existe un comprobante para la venta 9999.", cuerpo);
    }

    [Fact]
    public async Task Post_de_un_comprobante_inexistente_responde_404()
    {
        var r = await Cliente("Administrador").PostAsync("/api/reportes/comprobantes/9999", null);

        Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);
    }

    [Fact]
    public async Task Get_de_un_comprobante_existente_responde_200_con_html_imprimible()
    {
        await Sembrar();

        var r = await Cliente().GetAsync("/api/reportes/comprobantes/12");

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal("text/html", r.Content.Headers.ContentType!.MediaType);
        var html = await r.Content.ReadAsStringAsync();
        Assert.Contains("V-20261208-0012", html);
        Assert.Contains("Razón social", html);
        Assert.DoesNotContain("role=\"alert\">ANULADA", html);
    }

    [Fact]
    public async Task Get_de_un_comprobante_anulado_muestra_la_marca_ANULADA()
    {
        await Sembrar(anulado: true);

        var html = await Cliente("Administrador").GetStringAsync("/api/reportes/comprobantes/12");

        Assert.Contains("role=\"alert\">ANULADA</p>", html);
        Assert.Contains("Motivo de la anulación: Error de digitación", html);
    }

    [Fact]
    public async Task Post_genera_el_comprobante_y_responde_200_con_ventaId_y_numero()
    {
        await Sembrar();

        var r = await Cliente("Cajero").PostAsync("/api/reportes/comprobantes/12", null);

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var cuerpo = await r.Content.ReadFromJsonAsync<ComprobanteGeneradoDto>();
        Assert.Equal(new ComprobanteGeneradoDto(12, "V-20261208-0012"), cuerpo);
    }

    [Fact]
    public async Task Sin_sesion_responde_401()
    {
        var r = await Cliente(rol: null).GetAsync("/api/reportes/comprobantes/12");

        Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);
    }

    [Fact]
    public async Task Un_rol_que_no_es_cajero_ni_administrador_responde_403()
    {
        var r = await Cliente("Invitado").GetAsync("/api/reportes/comprobantes/12");

        Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
    }

    [Fact]
    public async Task La_salud_responde_200_sin_sesion()
    {
        var r = await Cliente(rol: null).GetAsync("/api/reportes/salud");

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
    }
}
