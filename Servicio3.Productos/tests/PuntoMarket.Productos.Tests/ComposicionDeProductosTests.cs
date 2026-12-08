using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using PuntoMarket.Productos.Adapters.In.Messaging;
using PuntoMarket.Productos.Adapters.Out.Persistence;
using PuntoMarket.Productos.Application.Ports.In;
using PuntoMarket.Productos.Application.Ports.Out;

namespace PuntoMarket.Productos.Tests;

public sealed class ComposicionDeProductosTests
{
    private sealed class ApiDeProductos : WebApplicationFactory<Program>
    {
        public List<Type?> ServiciosEnSegundoPlano { get; } = [];

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting("Productos:InitializeOnStartup", "false");
            builder.UseSetting("ConnectionStrings:PostgresConnection", "Host=127.0.0.1;Port=1;Database=no_conectar;Username=prueba");
            builder.UseSetting("RabbitMQ:Host", "127.0.0.1");
            builder.UseSetting("RabbitMQ:User", "prueba");
            builder.UseSetting("RabbitMQ:Password", "prueba");
            builder.UseSetting("RabbitMQ:Exchange", "saga.exchange");
            builder.UseSetting("Authentication:Jwt:Authority", "https://identity.test");
            builder.UseSetting("Authentication:Jwt:Audience", "productos-api");
            builder.UseDefaultServiceProvider(opciones =>
            {
                opciones.ValidateScopes = true;
                opciones.ValidateOnBuild = true;
            });
            builder.ConfigureTestServices(servicios =>
            {
                ServiciosEnSegundoPlano.AddRange(servicios
                    .Where(descriptor => descriptor.ServiceType == typeof(IHostedService))
                    .Select(descriptor => descriptor.ImplementationType));
                servicios.RemoveAll<IHostedService>();
            });
        }
    }

    [Fact]
    public async Task ElHostResuelveElStockYLosCasosDeUsoDeLaSaga()
    {
        await using var api = new ApiDeProductos();
        await using var alcance = api.Services.CreateAsyncScope();
        var servicios = alcance.ServiceProvider;

        Assert.IsType<PostgresStockRepository>(servicios.GetRequiredService<IStockRepository>());
        Assert.IsType<PostgresMensajesProcesadosRepository>(servicios.GetRequiredService<IMensajesProcesadosRepository>());
        Assert.NotNull(servicios.GetRequiredService<IProcesarVentaCreada>());
        Assert.NotNull(servicios.GetRequiredService<IProcesarVentaAnulada>());
    }

    [Fact]
    public async Task ElConsumidorDeProductosQuedaRegistrado()
    {
        await using var api = new ApiDeProductos();
        _ = api.Services;

        Assert.Contains(typeof(RabbitConsumerProductos), api.ServiciosEnSegundoPlano);
    }
}
