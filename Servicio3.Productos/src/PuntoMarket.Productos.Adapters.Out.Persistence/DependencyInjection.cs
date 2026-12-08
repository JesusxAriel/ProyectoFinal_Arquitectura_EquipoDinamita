using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PuntoMarket.Productos.Application.Ports.Out;

namespace PuntoMarket.Productos.Adapters.Out.Persistence;

public static class DependencyInjection
{
    /// <summary>Registra adaptadores scoped usando el NpgsqlDataSource ya registrado por el host.</summary>
    /// <remarks>No abre conexiones, no ejecuta migraciones ni activa consumidores.</remarks>
    public static IServiceCollection AddProductosStock(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddScoped<IStockRepository, PostgresStockRepository>();
        services.TryAddScoped<IMensajesProcesadosRepository, PostgresMensajesProcesadosRepository>();
        return services;
    }
}
