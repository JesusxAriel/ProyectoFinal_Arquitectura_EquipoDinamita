using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using PuntoMarket.Reportes.Application.Comprobantes;
using PuntoMarket.Reportes.Application.Ports;
using PuntoMarket.Reportes.Application.Ports.Consultas;
using PuntoMarket.Reportes.Infrastructure.Comprobantes;
using PuntoMarket.Reportes.Infrastructure.Persistence;

namespace PuntoMarket.Reportes.Infrastructure.DependencyInjection;

public static class AgregarInfraestructuraReportes
{
    public const string ConnectionStringName = "MySqlConnection";

    public static IServiceCollection AddReportesInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var cadena = configuration.GetConnectionString(ConnectionStringName);
        if (string.IsNullOrWhiteSpace(cadena))
            throw new InvalidOperationException(
                $"Falta la cadena de conexión 'ConnectionStrings:{ConnectionStringName}' (variable ConnectionStrings__{ConnectionStringName}).");

        services.Configure<ReportesDbOptions>(configuration.GetSection(ReportesDbOptions.SectionName));
        services.AddSingleton(TimeProvider.System);
        // MySqlDataSource administra el pool de conexiones: una sola instancia por proceso.
        services.AddSingleton(_ => new MySqlDataSource(cadena));

        services.AddScoped<IComprobanteRepository, MySqlComprobanteRepository>();
        services.AddScoped<IMensajesProcesadosRepository, MySqlMensajesProcesadosRepository>();
        services.AddScoped<IConsultaProductosMasVendidos, MySqlConsultaProductosMasVendidos>();
        services.AddScoped<IConsultaTendenciaDeVentas, MySqlConsultaTendenciaDeVentas>();
        services.Configure<ComprobanteHtmlOpciones>(configuration.GetSection(ComprobanteHtmlOpciones.SectionName));
        services.AddSingleton<IGeneradorComprobante, GeneradorComprobanteHtml>();
        services.AddHostedService<ReportesDatabaseInitializer>();
        return services;
    }
}
