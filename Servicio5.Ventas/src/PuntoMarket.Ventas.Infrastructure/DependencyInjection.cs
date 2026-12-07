using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PuntoMarket.Ventas.Application.Ports;
using PuntoMarket.Ventas.Infrastructure.Persistence;
using PuntoMarket.Ventas.Infrastructure.Persistence.Initialization;

namespace PuntoMarket.Ventas.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddVentasInfrastructure(
        this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddLogging();
        services.TryAddSingleton<ConexionMySql>(_ => new ConexionMySql(configuration));
        services.AddHostedService<VentasDatabaseInitializer>();
        services.TryAddScoped<IBitacoraSagaRepository, MySqlBitacoraSagaRepository>();
        services.TryAddScoped<IMensajesProcesadosRepository, MySqlMensajesProcesadosRepository>();
        return services;
    }
}
