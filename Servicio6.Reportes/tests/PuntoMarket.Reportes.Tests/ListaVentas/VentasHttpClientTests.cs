using System.Net;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using PuntoMarket.Reportes.Application.Ports;
using PuntoMarket.Reportes.Domain;
using PuntoMarket.Reportes.Infrastructure.DependencyInjection;
using Xunit;

namespace PuntoMarket.Reportes.Tests.ListaVentas;

/// <summary>
/// Pruebas del cliente HTTP hacia Ventas con la resiliencia REAL (los mismos parámetros de ResilienciaVentas),
/// solo con las esperas acortadas. En lugar de Ventas hay un HttpMessageHandler falso.
/// </summary>
public class VentasHttpClientTests
{
    private const string Pagina = """
        { "items": [ { "id": 12, "nroComprobante": "V-20261208-0012", "fecha": "2026-12-08T10:30:00Z", "idCliente": 4,
                       "razonSocialCliente": "Juan Pérez", "total": 18.05, "estado": "Confirmada", "usuario": "jperez" } ],
          "pagina": 1, "tamanoPagina": 10, "total": 1, "totalPaginas": 1 }
        """;

    private sealed class ManejadorFalso(Func<int, HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responder) : HttpMessageHandler
    {
        public int Llamadas { get; private set; }
        public List<string?> Autorizaciones { get; } = [];
        public List<string> Direcciones { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Llamadas++;
            Autorizaciones.Add(request.Headers.Authorization?.ToString());
            Direcciones.Add(request.RequestUri!.ToString());
            return await responder(Llamadas, request, cancellationToken);
        }
    }

    private sealed class AutorizacionFalsa(string? encabezado) : IAutorizacionActual
    {
        public string? Encabezado { get; set; } = encabezado;
    }

    private static HttpResponseMessage Json(string cuerpo) =>
        new(HttpStatusCode.OK) { Content = new StringContent(cuerpo, Encoding.UTF8, "application/json") };

    private static HttpResponseMessage Codigo(HttpStatusCode codigo) => new(codigo);

    private static (IVentasClient Cliente, ManejadorFalso Manejador, AutorizacionFalsa Autorizacion) Crear(
        Func<int, HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responder,
        Action<HttpStandardResilienceOptions>? ajustar = null, string? encabezado = "Bearer token-de-prueba")
    {
        var manejador = new ManejadorFalso(responder);
        var autorizacion = new AutorizacionFalsa(encabezado);
        var configuracion = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Ventas:BaseUrl"] = "http://ventas-ms:8080" }).Build();

        var servicios = new ServiceCollection().AddLogging();
        servicios.AddSingleton<IAutorizacionActual>(autorizacion);
        servicios.AddReportesClienteVentas(configuracion, o =>
        {
            // Solo se acortan las esperas; reintentos, tiempos y circuit breaker son los reales.
            o.Retry.Delay = TimeSpan.Zero;
            o.Retry.UseJitter = false;
            ajustar?.Invoke(o);
        });
        servicios.AddHttpClient("IVentasClient").ConfigurePrimaryHttpMessageHandler(() => manejador);

        var proveedor = servicios.BuildServiceProvider();
        return (proveedor.GetRequiredService<IVentasClient>(), manejador, autorizacion);
    }

    [Fact]
    public async Task Exito_devuelve_la_pagina_con_los_datos_del_contrato()
    {
        var (cliente, manejador, _) = Crear((_, _, _) => Task.FromResult(Json(Pagina)));

        var r = await cliente.ListarAsync(1, 10, CancellationToken.None);

        Assert.True(r.IsOk);
        Assert.Equal("http://ventas-ms:8080/api/ventas?pagina=1&tamanoPagina=10", manejador.Direcciones.Single());
        var venta = r.Value.Items.Single();
        Assert.Equal(12, venta.Id);
        Assert.Equal("V-20261208-0012", venta.NroComprobante);
        Assert.Equal("Juan Pérez", venta.RazonSocialCliente);
        Assert.Equal(18.05m, venta.Total);
        Assert.Equal("Confirmada", venta.Estado);
        Assert.Equal(1, r.Value.TotalPaginas);
    }

    [Fact]
    public async Task Reenvia_el_Authorization_de_la_solicitud_actual_y_no_guarda_ningun_token()
    {
        var (cliente, manejador, autorizacion) = Crear((_, _, _) => Task.FromResult(Json(Pagina)), encabezado: "Bearer primero");

        await cliente.ListarAsync(1, 10, CancellationToken.None);
        autorizacion.Encabezado = "Bearer segundo";
        await cliente.ListarAsync(1, 10, CancellationToken.None);

        Assert.Equal(["Bearer primero", "Bearer segundo"], manejador.Autorizaciones);
    }

    [Fact]
    public async Task Sin_Authorization_en_la_solicitud_no_inventa_ninguno()
    {
        var (cliente, manejador, _) = Crear((_, _, _) => Task.FromResult(Json(Pagina)), encabezado: null);

        await cliente.ListarAsync(1, 10, CancellationToken.None);

        Assert.Null(manejador.Autorizaciones.Single());
    }

    [Fact]
    public async Task Un_fallo_pasajero_se_reintenta_y_la_consulta_termina_bien()
    {
        var (cliente, manejador, _) = Crear((n, _, _) => Task.FromResult(n < 3 ? Codigo(HttpStatusCode.InternalServerError) : Json(Pagina)));

        var r = await cliente.ListarAsync(1, 10, CancellationToken.None);

        Assert.True(r.IsOk);
        Assert.Equal(3, manejador.Llamadas);
    }

    [Fact]
    public async Task Si_Ventas_responde_500_siempre_reintenta_y_devuelve_el_mensaje_de_no_disponible()
    {
        var (cliente, manejador, _) = Crear((_, _, _) => Task.FromResult(Codigo(HttpStatusCode.InternalServerError)));

        var r = await cliente.ListarAsync(1, 10, CancellationToken.None);

        Assert.True(r.IsFail);
        Assert.Equal(TipoError.NoDisponible, r.Tipo);
        Assert.Equal("El servicio de ventas no está disponible. Intente de nuevo en unos segundos.", r.Error);
        Assert.Equal(4, manejador.Llamadas); // 1 intento + 3 reintentos
    }

    [Fact]
    public async Task Si_Ventas_tarda_mas_que_el_tiempo_por_intento_devuelve_no_disponible()
    {
        var (cliente, manejador, _) = Crear(
            async (_, _, ct) => { await Task.Delay(Timeout.Infinite, ct); return Json(Pagina); },
            o =>
            {
                o.AttemptTimeout.Timeout = TimeSpan.FromMilliseconds(100);
                o.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(10);
                o.Retry.MaxRetryAttempts = 1;
            });

        var r = await cliente.ListarAsync(1, 10, CancellationToken.None);

        Assert.True(r.IsFail);
        Assert.Equal(TipoError.NoDisponible, r.Tipo);
        Assert.Equal(2, manejador.Llamadas);
    }

    [Fact]
    public async Task Con_el_circuito_abierto_responde_no_disponible_sin_llamar_a_Ventas()
    {
        var (cliente, manejador, _) = Crear((_, _, _) => Task.FromResult(Codigo(HttpStatusCode.ServiceUnavailable)),
            o =>
            {
                o.Retry.MaxRetryAttempts = 1;
                o.CircuitBreaker.MinimumThroughput = 2;
                o.CircuitBreaker.FailureRatio = 0.5;
            });

        var primera = await cliente.ListarAsync(1, 10, CancellationToken.None); // 2 fallos seguidos: el circuito se abre
        var llamadasAntes = manejador.Llamadas;
        var segunda = await cliente.ListarAsync(1, 10, CancellationToken.None);

        Assert.True(primera.IsFail);
        Assert.True(segunda.IsFail);
        Assert.Equal(TipoError.NoDisponible, segunda.Tipo);
        Assert.Equal("El servicio de ventas no está disponible. Intente de nuevo en unos segundos.", segunda.Error);
        Assert.Equal(llamadasAntes, manejador.Llamadas); // el circuito abierto rechazó la llamada sin tocar a Ventas
    }

    [Fact]
    public async Task Una_red_caida_se_convierte_en_no_disponible()
    {
        var (cliente, _, _) = Crear((_, _, _) => throw new HttpRequestException("No se pudo conectar."));

        var r = await cliente.ListarAsync(1, 10, CancellationToken.None);

        Assert.Equal(TipoError.NoDisponible, r.Tipo);
    }

    [Theory]
    [InlineData("esto no es json")]
    [InlineData("null")]
    public async Task Una_respuesta_ilegible_se_convierte_en_no_disponible(string cuerpo)
    {
        var (cliente, _, _) = Crear((_, _, _) => Task.FromResult(Json(cuerpo)));

        var r = await cliente.ListarAsync(1, 10, CancellationToken.None);

        Assert.Equal(TipoError.NoDisponible, r.Tipo);
    }

    [Fact]
    public async Task Si_quien_llama_cancela_la_cancelacion_no_se_disfraza_de_no_disponible()
    {
        using var cancelacion = new CancellationTokenSource();
        var (cliente, _, _) = Crear(async (_, _, ct) => { await cancelacion.CancelAsync(); ct.ThrowIfCancellationRequested(); return Json(Pagina); });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cliente.ListarAsync(1, 10, cancelacion.Token));
    }

    [Fact]
    public void Sin_Ventas__BaseUrl_el_registro_falla_con_un_mensaje_claro()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            new ServiceCollection().AddReportesClienteVentas(new ConfigurationBuilder().Build()));

        Assert.Contains("Ventas__BaseUrl", ex.Message);
    }

    [Fact]
    public void Los_parametros_de_resiliencia_reales_son_validos_para_el_manejador_estandar()
    {
        var servicios = new ServiceCollection().AddLogging();
        servicios.AddSingleton<IAutorizacionActual>(new AutorizacionFalsa(null));
        servicios.AddReportesClienteVentas(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Ventas:BaseUrl"] = "http://ventas-ms:8080" }).Build());

        using var proveedor = servicios.BuildServiceProvider();

        // Resolver el cliente construye el pipeline y valida las opciones (por ejemplo, SamplingDuration ≥ 2 × AttemptTimeout).
        Assert.NotNull(proveedor.GetRequiredService<IVentasClient>());
    }
}
