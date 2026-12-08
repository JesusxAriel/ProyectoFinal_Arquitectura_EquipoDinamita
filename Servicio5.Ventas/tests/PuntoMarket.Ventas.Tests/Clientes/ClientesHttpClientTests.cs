using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PuntoMarket.Ventas.Application.Ports;
using PuntoMarket.Ventas.Infrastructure.Clientes;
using PuntoMarket.Ventas.Domain;
using Xunit;

namespace PuntoMarket.Ventas.Tests.Clientes;

public class ClientesHttpClientTests
{
    [Fact]
    public async Task ObtenerActivoAsync_ClienteActivoDevuelveClienteInfoYReenviaAutorizacion()
    {
        var handler = CrearHandler(RespuestaJson(
            """{"id":42,"nitCi":"1234567","razonSocial":"Comercial Uno","estaActivo":true,"esGenerico":false}"""));
        var (http, cliente) = CrearCliente(handler);
        using (http)
        {
            var resultado = await cliente.ObtenerActivoAsync(42, CancellationToken.None);

            Assert.True(resultado.IsOk);
            Assert.Equal(new ClienteInfo(42, "1234567", "Comercial Uno", false), resultado.Value);
            Assert.Equal("api/clientes/42", handler.RutaSolicitada);
            Assert.Equal("Bearer token-usuario", handler.Authorization);
            Assert.Equal(1, handler.Solicitudes);
        }
    }

    [Fact]
    public async Task ObtenerActivoAsync_ClienteGenericoDevuelveEsGenericoVerdadero()
    {
        var handler = CrearHandler(RespuestaJson(
            """{"id":8,"nitCi":"0","razonSocial":"Consumidor final","estaActivo":true,"esGenerico":true}"""));
        var (http, cliente) = CrearCliente(handler);
        using (http)
        {
            var resultado = await cliente.ObtenerActivoAsync(8, CancellationToken.None);

            Assert.True(resultado.IsOk);
            Assert.Equal(new ClienteInfo(8, "0", "Consumidor final", true), resultado.Value);
        }
    }

    [Fact]
    public async Task ObtenerActivoAsync_ClienteInactivoDevuelveErrorDeNegocio()
    {
        var handler = CrearHandler(RespuestaJson(
            """{"id":42,"nitCi":"1234567","razonSocial":"Comercial Uno","estaActivo":false,"esGenerico":false}"""));
        var (http, cliente) = CrearCliente(handler);
        using (http)
        {
            var resultado = await cliente.ObtenerActivoAsync(42, CancellationToken.None);

            Assert.True(resultado.IsFail);
            Assert.Equal(ErrorType.Conflicto, resultado.ErrorType);
            Assert.Equal("El cliente está inactivo.", resultado.Error);
        }
    }

    [Fact]
    public async Task ObtenerActivoAsync_NoEncontradoDevuelveErrorDeNegocio()
    {
        var handler = CrearHandler(new HttpResponseMessage(HttpStatusCode.NotFound));
        var (http, cliente) = CrearCliente(handler);
        using (http)
        {
            var resultado = await cliente.ObtenerActivoAsync(42, CancellationToken.None);

            Assert.True(resultado.IsFail);
            Assert.Equal(ErrorType.NoEncontrado, resultado.ErrorType);
            Assert.Equal("El cliente no existe.", resultado.Error);
        }
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.Unauthorized)]
    public async Task ObtenerActivoAsync_EstadoNoExitosoDevuelveServicioNoDisponible(HttpStatusCode statusCode)
    {
        var handler = CrearHandler(new HttpResponseMessage(statusCode));
        var (http, cliente) = CrearCliente(handler);
        using (http)
        {
            var resultado = await cliente.ObtenerActivoAsync(42, CancellationToken.None);

            Assert.True(resultado.IsFail);
            Assert.Equal(ErrorType.NoDisponible, resultado.ErrorType);
            Assert.Equal("El servicio de clientes no está disponible.", resultado.Error);
        }
    }

    [Fact]
    public async Task ObtenerActivoAsync_ExcepcionHttpDevuelveServicioNoDisponible()
    {
        var handler = new HttpMessageHandlerFalso(
            (_, _) => Task.FromException<HttpResponseMessage>(new HttpRequestException()));
        var (http, cliente) = CrearCliente(handler);
        using (http)
        {
            var resultado = await cliente.ObtenerActivoAsync(42, CancellationToken.None);

            Assert.True(resultado.IsFail);
            Assert.Equal(ErrorType.NoDisponible, resultado.ErrorType);
            Assert.Equal("El servicio de clientes no está disponible.", resultado.Error);
        }
    }

    [Fact]
    public async Task ObtenerActivoAsync_TiempoAgotadoDevuelveServicioNoDisponible()
    {
        var handler = new HttpMessageHandlerFalso(
            (_, _) => Task.FromException<HttpResponseMessage>(new TaskCanceledException()));
        var (http, cliente) = CrearCliente(handler);
        using (http)
        {
            var resultado = await cliente.ObtenerActivoAsync(42, CancellationToken.None);

            Assert.True(resultado.IsFail);
            Assert.Equal(ErrorType.NoDisponible, resultado.ErrorType);
            Assert.Equal("El servicio de clientes no está disponible.", resultado.Error);
        }
    }

    [Fact]
    public async Task ObtenerActivoAsync_JsonInvalidoDevuelveServicioNoDisponible()
    {
        var handler = CrearHandler(RespuestaJson("{"));
        var (http, cliente) = CrearCliente(handler);
        using (http)
        {
            var resultado = await cliente.ObtenerActivoAsync(42, CancellationToken.None);

            Assert.True(resultado.IsFail);
            Assert.Equal("El servicio de clientes no está disponible.", resultado.Error);
        }
    }

    [Fact]
    public async Task ObtenerActivoAsync_RespuestaVaciaDevuelveServicioNoDisponible()
    {
        var handler = CrearHandler(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(string.Empty)
        });
        var (http, cliente) = CrearCliente(handler);
        using (http)
        {
            var resultado = await cliente.ObtenerActivoAsync(42, CancellationToken.None);

            Assert.True(resultado.IsFail);
            Assert.Equal("El servicio de clientes no está disponible.", resultado.Error);
        }
    }

    [Fact]
    public async Task ObtenerActivoAsync_SinTokenNoLlamaAlServicio()
    {
        var handler = CrearHandler(RespuestaJson(
            """{"id":42,"nitCi":"1234567","razonSocial":"Comercial Uno","estaActivo":true,"esGenerico":false}"""));
        var (http, cliente) = CrearCliente(handler, authorization: null);
        using (http)
        {
            var resultado = await cliente.ObtenerActivoAsync(42, CancellationToken.None);

            Assert.True(resultado.IsFail);
            Assert.Equal("No se pudo validar al cliente porque falta la autenticación.", resultado.Error);
            Assert.Equal(0, handler.Solicitudes);
        }
    }

    [Fact]
    public async Task ObtenerActivoAsync_SinHttpContextNoLlamaAlServicio()
    {
        var handler = CrearHandler(RespuestaJson(
            """{"id":42,"nitCi":"1234567","razonSocial":"Comercial Uno","estaActivo":true,"esGenerico":false}"""));
        var (http, cliente) = CrearCliente(handler, incluirContexto: false);
        using (http)
        {
            var resultado = await cliente.ObtenerActivoAsync(42, CancellationToken.None);

            Assert.True(resultado.IsFail);
            Assert.Equal("No se pudo validar al cliente porque falta la autenticación.", resultado.Error);
            Assert.Equal(0, handler.Solicitudes);
        }
    }

    [Fact]
    public async Task ObtenerActivoAsync_CancelacionDelLlamadorSePropaga()
    {
        var handler = new HttpMessageHandlerFalso(
            (_, ct) => Task.FromCanceled<HttpResponseMessage>(ct));
        var (http, cliente) = CrearCliente(handler);
        using (http)
        using (var cancellation = new CancellationTokenSource())
        {
            await cancellation.CancelAsync();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => cliente.ObtenerActivoAsync(42, cancellation.Token));
        }
    }

    [Fact]
    public void AddVentasClientes_RegistraClienteResolubleYAccessor()
    {
        var configuration = CrearConfiguracion("http://clientes.test:8080");
        var services = new ServiceCollection();
        services.AddVentasClientes(configuration);
        using var provider = services.BuildServiceProvider();

        Assert.IsAssignableFrom<IClientesClient>(provider.GetRequiredService<IClientesClient>());
        Assert.NotNull(provider.GetRequiredService<IHttpContextAccessor>());
    }

    [Fact]
    public void AddVentasClientes_SinBaseUrlLanzaInvalidOperationException()
    {
        var configuration = new ConfigurationBuilder().Build();
        var services = new ServiceCollection();

        var exception = Assert.Throws<InvalidOperationException>(
            () => services.AddVentasClientes(configuration));

        Assert.Equal(
            "La configuración Clientes:BaseUrl debe ser una URL absoluta HTTP o HTTPS válida.",
            exception.Message);
    }

    [Fact]
    public void AddVentasClientes_ConBaseUrlInvalidaLanzaInvalidOperationException()
    {
        var configuration = CrearConfiguracion("no-es-una-url");
        var services = new ServiceCollection();

        Assert.Throws<InvalidOperationException>(() => services.AddVentasClientes(configuration));
    }

    private static HttpMessageHandlerFalso CrearHandler(HttpResponseMessage response) =>
        new((_, _) => Task.FromResult(response));

    private static HttpResponseMessage RespuestaJson(string json) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json")
        };

    private static (HttpClient Http, ClientesHttpClient Cliente) CrearCliente(
        HttpMessageHandlerFalso handler,
        string? authorization = "Bearer token-usuario",
        bool incluirContexto = true)
    {
        var contexto = new HttpContextAccessor();
        if (incluirContexto)
        {
            var httpContext = new DefaultHttpContext();
            if (authorization is not null)
                httpContext.Request.Headers.Authorization = authorization;
            contexto.HttpContext = httpContext;
        }

        var http = new HttpClient(handler)
        {
            BaseAddress = new Uri("http://clientes.test/")
        };
        return (http, new ClientesHttpClient(http, contexto));
    }

    private static IConfiguration CrearConfiguracion(string baseUrl) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Clientes:BaseUrl"] = baseUrl })
            .Build();

    private sealed class HttpMessageHandlerFalso(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> enviar) : HttpMessageHandler
    {
        public int Solicitudes { get; private set; }
        public string? Authorization { get; private set; }
        public string? RutaSolicitada { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Solicitudes++;
            Authorization = request.Headers.TryGetValues("Authorization", out var values)
                ? values.Single()
                : null;
            RutaSolicitada = request.RequestUri?.GetComponents(
                UriComponents.Path, UriFormat.Unescaped);
            return enviar(request, cancellationToken);
        }
    }
}
