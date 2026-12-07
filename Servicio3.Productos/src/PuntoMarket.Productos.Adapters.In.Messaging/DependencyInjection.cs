using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PuntoMarket.Productos.Application.Ports.In;
using PuntoMarket.Productos.Application.Ports.Out;
using PuntoMarket.Productos.Application.UseCases;

namespace PuntoMarket.Productos.Adapters.In.Messaging;

public static class DependencyInjection
{
    /// <summary>Registra la mensajería sin abrir conexiones ni iniciar el consumidor.</summary>
    /// <remarks>
    /// Antes de iniciar el host, registrar las implementaciones reales de IStockRepository y
    /// IMensajesProcesadosRepository, junto con sus dependencias de persistencia e inicialización.
    /// Los registros previos se conservan. La configuración RabbitMQ se valida al resolver las opciones.
    /// </remarks>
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
