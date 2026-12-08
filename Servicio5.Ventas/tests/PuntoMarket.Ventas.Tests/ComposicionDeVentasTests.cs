using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using PuntoMarket.Ventas.Application.UseCases;
using PuntoMarket.Ventas.Infrastructure.Messaging;
using Xunit;

namespace PuntoMarket.Ventas.Tests;

public sealed class ComposicionDeVentasTests
{
    private sealed class ApiDeVentas : WebApplicationFactory<Program>
    {
        public List<Type?> ServiciosEnSegundoPlano { get; } = [];

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting("ConnectionStrings:MySqlConnection", "Server=127.0.0.1;Port=1;Database=no_conectar;User ID=prueba");
            builder.UseSetting("RabbitMQ:Host", "127.0.0.1");
            builder.UseSetting("RabbitMQ:User", "prueba");
            builder.UseSetting("RabbitMQ:Password", "prueba");
            builder.UseSetting("RabbitMQ:Exchange", "saga.exchange");
            builder.UseSetting("Clientes:BaseUrl", "http://clientes.test");
            builder.UseSetting("Authentication:Jwt:Authority", "https://identity.test");
            builder.UseSetting("Authentication:Jwt:Audience", "ventas-api");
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
    public async Task ElHostResuelveLosCincoCasosDeUso()
    {
        await using var api = new ApiDeVentas();
        await using var alcance = api.Services.CreateAsyncScope();
        var servicios = alcance.ServiceProvider;

        Assert.IsType<CrearVenta>(servicios.GetRequiredService<ICrearVenta>());
        Assert.IsType<ConsultarVentas>(servicios.GetRequiredService<IConsultarVentas>());
        Assert.IsType<AnularVenta>(servicios.GetRequiredService<IAnularVenta>());
        Assert.IsType<ProcesarStockDescontado>(servicios.GetRequiredService<IProcesarStockDescontado>());
        Assert.IsType<ProcesarStockFallido>(servicios.GetRequiredService<IProcesarStockFallido>());
    }

    [Fact]
    public async Task ElConsumidorDeVentasQuedaRegistrado()
    {
        await using var api = new ApiDeVentas();
        _ = api.Services;

        Assert.Contains(typeof(RabbitConsumerVentas), api.ServiciosEnSegundoPlano);
    }
}
