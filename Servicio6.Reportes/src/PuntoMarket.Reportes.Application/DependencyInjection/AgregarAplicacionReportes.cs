using Microsoft.Extensions.DependencyInjection;
using PuntoMarket.Reportes.Application.Comprobantes;
using PuntoMarket.Reportes.Application.ListaVentas;
using PuntoMarket.Reportes.Application.Mensajeria;
using PuntoMarket.Reportes.Application.Resumen;

namespace PuntoMarket.Reportes.Application.DependencyInjection;

public static class AgregarAplicacionReportes
{
    public static IServiceCollection AddReportesApplication(this IServiceCollection services)
    {
        services.AddScoped<IComprobanteService, ComprobanteService>();
        services.AddScoped<IResumenService, ResumenService>();
        services.AddScoped<IListaVentasService, ListaVentasService>();
        services.AddScoped<IManejadorEventosVenta, ManejadorEventosVenta>();
        services.AddScoped<IDespachadorDeEventos, DespachadorDeEventos>();
        return services;
    }
}
