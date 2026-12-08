using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PuntoMarket.Ventas.Application.Ports;
using PuntoMarket.Ventas.Infrastructure.Messaging;
using PuntoMarket.Ventas.Infrastructure.Persistence;
using PuntoMarket.Ventas.Infrastructure.Persistence.Initialization;

namespace PuntoMarket.Ventas.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Registra la mensajería sin abrir conexiones ni iniciar consumidores.</summary>
    /// <remarks>
    /// Registrar después el decorador de Outbox sobre IEventPublisher usando RabbitPublisher como base,
    /// sin resolver IEventPublisher desde su propia fábrica. Antes de iniciar el host deben existir
    /// las implementaciones de IProcesarStockDescontado e IProcesarStockFallido.
    /// </remarks>
    public static IServiceCollection AddVentasMensajeria(
        this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddLogging();
        services.TryAddSingleton(_ => new RabbitMqOpciones(configuration));
        services.TryAddSingleton<ConexionRabbitMq>();
        services.TryAddSingleton<RabbitPublisher>();
        services.TryAddSingleton<IEventPublisher>(provider => provider.GetRequiredService<RabbitPublisher>());
        services.AddHostedService<RabbitConsumerVentas>();
        return services;
    }

    public static IServiceCollection AddVentasInfrastructure(
        this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddLogging();
        services.TryAddSingleton<ConexionMySql>(_ => new ConexionMySql(configuration));
        services.AddHostedService<VentasDatabaseInitializer>();
        services.TryAddScoped<IVentaRepository, MySqlVentaRepository>();
        services.TryAddScoped<IBitacoraSagaRepository, MySqlBitacoraSagaRepository>();
        services.TryAddScoped<IMensajesProcesadosRepository, MySqlMensajesProcesadosRepository>();
        return services;
    }
}
