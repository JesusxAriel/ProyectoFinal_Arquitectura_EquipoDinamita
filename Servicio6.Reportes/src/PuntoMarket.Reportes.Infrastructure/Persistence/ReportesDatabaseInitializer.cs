using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MySqlConnector;

namespace PuntoMarket.Reportes.Infrastructure.Persistence;

public sealed class ReportesDatabaseInitializer(
    MySqlDataSource dataSource,
    IOptions<ReportesDbOptions> opciones,
    ILogger<ReportesDatabaseInitializer> logger) : IHostedService
{
    private const int IntentosMaximos = 10;

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (!opciones.Value.InitializeOnStartup) return;

        for (var intento = 1; ; intento++)
        {
            try
            {
                await using var conexion = await dataSource.OpenConnectionAsync(cancellationToken);
                foreach (var migracion in ReportesSql.LeerMigraciones())
                {
                    await using var comando = new MySqlCommand(migracion, conexion);
                    await comando.ExecuteNonQueryAsync(cancellationToken);
                }
                logger.LogInformation("Tablas de Reportes verificadas.");
                return;
            }
            catch (MySqlException ex) when (intento < IntentosMaximos)
            {
                logger.LogWarning(ex, "MySQL aún no responde (intento {Intento}/{Maximo}). Reintentando.", intento, IntentosMaximos);
                await Task.Delay(TimeSpan.FromSeconds(3), cancellationToken);
            }
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
