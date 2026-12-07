using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PuntoMarket.Reportes.Infrastructure.Messaging;

namespace PuntoMarket.Reportes.Infrastructure.DependencyInjection;

public static class AgregarMensajeriaReportes
{
    public static IServiceCollection AddReportesMensajeria(this IServiceCollection services, IConfiguration configuration)
    {
        var seccion = configuration.GetSection(RabbitMqOpciones.SectionName);
        var opciones = seccion.Get<RabbitMqOpciones>() ?? new RabbitMqOpciones();
        if (string.IsNullOrWhiteSpace(opciones.Host) || string.IsNullOrWhiteSpace(opciones.User) || string.IsNullOrWhiteSpace(opciones.Password))
            throw new InvalidOperationException(
                "Falta la configuración de RabbitMQ (variables RabbitMQ__Host, RabbitMQ__User y RabbitMQ__Password).");

        services.Configure<RabbitMqOpciones>(seccion);
        services.AddHostedService<RabbitMqConsumerReportes>();
        return services;
    }
}
