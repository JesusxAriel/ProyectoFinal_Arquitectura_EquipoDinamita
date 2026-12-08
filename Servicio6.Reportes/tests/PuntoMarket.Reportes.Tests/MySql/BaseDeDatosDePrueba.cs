using MySqlConnector;
using PuntoMarket.Reportes.Infrastructure.Persistence;
using Xunit;

namespace PuntoMarket.Reportes.Tests.MySql;

public abstract class BaseDeDatosDePrueba : IAsyncLifetime
{
    private readonly string? _servidor = Environment.GetEnvironmentVariable(FactSiHayMySqlAttribute.Variable);
    private readonly string _nombre = "reportes_test_" + Guid.NewGuid().ToString("N")[..12];

    protected MySqlDataSource DataSource { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        if (string.IsNullOrWhiteSpace(_servidor)) return;

        await using (var admin = new MySqlConnection(_servidor))
        {
            await admin.OpenAsync();
            await using var crear = new MySqlCommand($"CREATE DATABASE `{_nombre}` CHARACTER SET utf8mb4", admin);
            await crear.ExecuteNonQueryAsync();
        }

        DataSource = new MySqlDataSource(new MySqlConnectionStringBuilder(_servidor) { Database = _nombre }.ConnectionString);
        await using var conexion = await DataSource.OpenConnectionAsync();
        foreach (var migracion in Migraciones)
        {
            await using var script = new MySqlCommand(migracion, conexion);
            await script.ExecuteNonQueryAsync();
        }
    }

    protected virtual IEnumerable<string> Migraciones => ReportesSql.LeerMigraciones();

    public async Task DisposeAsync()
    {
        if (string.IsNullOrWhiteSpace(_servidor)) return;

        await DataSource.DisposeAsync();
        MySqlConnection.ClearAllPools();
        await using var admin = new MySqlConnection(_servidor);
        await admin.OpenAsync();
        await using var borrar = new MySqlCommand($"DROP DATABASE IF EXISTS `{_nombre}`", admin);
        await borrar.ExecuteNonQueryAsync();
    }
}
