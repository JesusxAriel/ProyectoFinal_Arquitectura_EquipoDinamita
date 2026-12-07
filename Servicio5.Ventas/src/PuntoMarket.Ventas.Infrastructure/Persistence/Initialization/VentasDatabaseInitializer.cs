using System.Data.Common;
using System.Net.Sockets;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MySql.Data.MySqlClient;

namespace PuntoMarket.Ventas.Infrastructure.Persistence.Initialization;

public sealed class VentasDatabaseInitializer : IHostedService
{
    internal const string NombreRecurso = "PuntoMarket.Ventas.Infrastructure.Migrations.001_ventas.sql";
    private const int IntentosMaximos = 5;
    private static readonly TimeSpan PausaEntreIntentos = TimeSpan.FromSeconds(3);

    private readonly Func<CancellationToken, Task<DbConnection>> abrirConexion;
    private readonly Func<TimeSpan, CancellationToken, Task> esperar;
    private readonly ILogger<VentasDatabaseInitializer> logger;

    public VentasDatabaseInitializer(ConexionMySql conexion, ILogger<VentasDatabaseInitializer> logger)
        : this(async ct => await conexion.AbrirConexionAsync(ct), Task.Delay, logger)
    {
        ArgumentNullException.ThrowIfNull(conexion);
    }

    // Permite comprobar el arranque y los reintentos sin acceder a una base de datos.
    internal VentasDatabaseInitializer(
        Func<CancellationToken, Task<DbConnection>> abrirConexion,
        Func<TimeSpan, CancellationToken, Task> esperar,
        ILogger<VentasDatabaseInitializer> logger)
    {
        this.abrirConexion = abrirConexion;
        this.esperar = esperar;
        this.logger = logger;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            var sql = await LeerScriptAsync(cancellationToken);
            await using var conexion = await AbrirConReintentosAsync(cancellationToken);
            await using var comando = conexion.CreateCommand();
            comando.CommandText = sql;
            cancellationToken.ThrowIfCancellationRequested();
            await comando.ExecuteNonQueryAsync(cancellationToken);
            logger.LogInformation("El esquema de la base de datos de Ventas se inicializó correctamente.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "No se pudo inicializar la base de datos de Ventas. El servicio no puede iniciar.");
            throw;
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    internal static async Task<string> LeerScriptAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var recurso = typeof(VentasDatabaseInitializer).Assembly.GetManifestResourceStream(NombreRecurso)
            ?? throw new InvalidOperationException($"No se encontró el recurso SQL embebido '{NombreRecurso}'.");
        using var lector = new StreamReader(recurso);
        var sql = await lector.ReadToEndAsync(ct);
        if (string.IsNullOrWhiteSpace(sql))
            throw new InvalidOperationException("El script SQL de inicialización de Ventas está vacío.");
        return sql;
    }

    private async Task<DbConnection> AbrirConReintentosAsync(CancellationToken ct)
    {
        for (var intento = 1; ; intento++)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                return await abrirConexion(ct);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested && intento < IntentosMaximos && EsTransitorio(ex))
            {
                logger.LogWarning(
                    "No se pudo conectar a MySQL para inicializar Ventas (intento {Intento}/{Maximo}). Se reintentará en {Segundos} segundos.",
                    intento, IntentosMaximos, PausaEntreIntentos.TotalSeconds);
                await esperar(PausaEntreIntentos, ct);
            }
        }
    }

    private static bool EsTransitorio(Exception error) => error is TimeoutException ||
        error is MySqlException mysql &&
        (mysql.Number is 1040 or 1042 or 1203 or 2002 or 2003 or 2006 or 2013 ||
         mysql.Number == 0 && mysql.InnerException is SocketException or TimeoutException);
}
