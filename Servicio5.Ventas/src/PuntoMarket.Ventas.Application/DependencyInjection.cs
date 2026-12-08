using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PuntoMarket.Ventas.Application.Comunes;
using PuntoMarket.Ventas.Application.Ports.Comunes;
using PuntoMarket.Ventas.Application.UseCases;

namespace PuntoMarket.Ventas.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddVentasApplication(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton<IReloj, RelojSistema>();

        services.TryAddScoped<ICrearVenta, CrearVenta>();
        services.TryAddScoped<IConsultarVentas, ConsultarVentas>();
        services.TryAddScoped<IAnularVenta, AnularVenta>();
        services.TryAddScoped<IProcesarStockDescontado, ProcesarStockDescontado>();
        services.TryAddScoped<IProcesarStockFallido, ProcesarStockFallido>();

        return services;
    }
}
