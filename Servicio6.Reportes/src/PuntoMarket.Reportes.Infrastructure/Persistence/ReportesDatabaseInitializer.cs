using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MySqlConnector;

namespace PuntoMarket.Reportes.Infrastructure.Persistence;

/// <summary>
/// Prepara la base propia de Reportes al arrancar: ejecuta el script de tablas (repetible, usa
/// CREATE TABLE IF NOT EXISTS) y nunca borra ni sobrescribe datos existentes.
/// Reintenta mientras MySQL todavía no responde.
/// </summary>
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
                await using var comando = new MySqlCommand(ReportesSql.LeerMigracionInicial(), conexion);
                await comando.ExecuteNonQueryAsync(cancellationToken);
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
