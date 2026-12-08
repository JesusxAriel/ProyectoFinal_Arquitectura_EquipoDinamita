using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using PuntoMarket.Ventas.Application.Ports;

namespace PuntoMarket.Ventas.Infrastructure.Outbox;

public static class OutboxDependencyInjection
{
    public static IServiceCollection AddVentasOutbox(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        if (services.Any(descriptor => descriptor.ServiceType == typeof(OutboxEventPublisher)))
            return services;

        var publicadores = services.Where(descriptor => descriptor.ServiceType == typeof(IEventPublisher)).ToArray();
        if (publicadores.Length != 1)
            throw new InvalidOperationException(
                "Registre exactamente un publicador real de eventos antes de agregar el Outbox.");

        var publicadorReal = publicadores[0];
        if (publicadorReal.Lifetime == ServiceLifetime.Scoped)
            throw new InvalidOperationException("El publicador real de eventos no puede tener ciclo de vida Scoped.");

        services.Remove(publicadorReal);
        services.TryAddSingleton<IOutboxRepository, OutboxMySqlRepository>();
        services.TryAddSingleton<AvisoDeOutbox>();
        services.AddSingleton<OutboxEventPublisher>();
        services.AddSingleton<IEventPublisher>(proveedor => proveedor.GetRequiredService<OutboxEventPublisher>());
        services.AddSingleton(proveedor => new OutboxDispatcher(
            proveedor.GetRequiredService<IOutboxRepository>(),
            CrearPublicadorReal(proveedor, publicadorReal),
            proveedor.GetRequiredService<ILogger<OutboxDispatcher>>(),
            proveedor.GetService<TimeProvider>(),
            proveedor.GetRequiredService<AvisoDeOutbox>(),
            Revision(proveedor.GetService<IConfiguration>())));
        services.AddHostedService(proveedor => proveedor.GetRequiredService<OutboxDispatcher>());
        return services;
    }

    // Entre 50 y 2000 ms; fuera de ese rango se usa el valor predeterminado.
    public static TimeSpan Revision(IConfiguration? configuracion) =>
        int.TryParse(configuracion?["Outbox:IntervaloMs"], out var ms) && ms is >= 50 and <= 2000
            ? TimeSpan.FromMilliseconds(ms)
            : OutboxDispatcher.RevisionPredeterminada;

    private static IEventPublisher CrearPublicadorReal(IServiceProvider proveedor, ServiceDescriptor descriptor)
    {
        if (descriptor.ImplementationInstance is IEventPublisher instancia)
            return instancia;

        if (descriptor.ImplementationFactory?.Invoke(proveedor) is IEventPublisher creado)
            return creado;

        if (descriptor.ImplementationType is { } tipo)
            return (IEventPublisher)ActivatorUtilities.CreateInstance(proveedor, tipo);

        throw new InvalidOperationException("No se pudo resolver el publicador real de eventos.");
    }
}
