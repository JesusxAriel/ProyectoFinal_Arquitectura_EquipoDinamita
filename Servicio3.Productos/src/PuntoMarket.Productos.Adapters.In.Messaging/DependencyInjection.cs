using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PuntoMarket.Productos.Application.Ports.In;
using PuntoMarket.Productos.Application.Ports.Out;
using PuntoMarket.Productos.Application.UseCases;

namespace PuntoMarket.Productos.Adapters.In.Messaging;

public static class DependencyInjection
{
    public static IServiceCollection AddProductosMensajeria(
        this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddLogging();
        services.TryAddSingleton(_ => new RabbitMqOpciones(configuration));
        services.TryAddSingleton<ConexionRabbitMq>();
        services.TryAddSingleton<RabbitPublisher>();
        services.TryAddSingleton<IEventPublisher>(provider => provider.GetRequiredService<RabbitPublisher>());
        services.TryAddScoped<IProcesarVentaCreada, ProcesarVentaCreada>();
        services.TryAddScoped<IProcesarVentaAnulada, ProcesarVentaAnulada>();
        services.AddHostedService<RabbitConsumerProductos>();
        return services;
    }
}
