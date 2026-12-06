using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PuntoMarket.Reportes.Application.DependencyInjection;
using PuntoMarket.Reportes.Application.Mensajeria;
using PuntoMarket.Reportes.Infrastructure.DependencyInjection;
using PuntoMarket.Reportes.Infrastructure.Messaging;
using Xunit;

namespace PuntoMarket.Reportes.Tests.Mensajeria;

public class MensajeriaRegistroTests
{
    private static IConfiguration Configuracion(bool conRabbit) => new ConfigurationBuilder().AddInMemoryCollection(
        conRabbit
            ? new Dictionary<string, string?>
            {
                ["ConnectionStrings:MySqlConnection"] = "Server=localhost;Database=reportes;User ID=u;Password=p",
                ["RabbitMQ:Host"] = "rabbitmq",
                ["RabbitMQ:User"] = "usuario",
                ["RabbitMQ:Password"] = "clave"
            }
            : new Dictionary<string, string?>()).Build();

    [Fact]
    public void Sin_configuracion_de_RabbitMQ_el_registro_falla_con_un_mensaje_claro()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddReportesMensajeria(Configuracion(false)));

        Assert.Contains("RabbitMQ__Host", ex.Message);
    }

    [Fact]
    public void Con_configuracion_registra_el_consumidor_y_las_opciones_por_defecto_del_contrato()
    {
        var configuracion = Configuracion(true);
        var servicios = new ServiceCollection().AddLogging()
            .AddReportesApplication().AddReportesInfrastructure(configuracion).AddReportesMensajeria(configuracion);

        using var proveedor = servicios.BuildServiceProvider();
        using var ambito = proveedor.CreateScope();

        Assert.Contains(proveedor.GetServices<IHostedService>(), s => s is RabbitMqConsumerReportes);
        Assert.NotNull(ambito.ServiceProvider.GetRequiredService<IDespachadorDeEventos>());
        var opciones = proveedor.GetRequiredService<Microsoft.Extensions.Options.IOptions<RabbitMqOpciones>>().Value;
        Assert.Equal("saga.exchange", opciones.Exchange);
        Assert.Equal("reportes.queue", opciones.Queue);
        Assert.Equal(5672, opciones.Port);
    }
}
