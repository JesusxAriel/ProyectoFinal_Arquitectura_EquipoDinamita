using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using MySql.Data.MySqlClient;
using PuntoMarket.Ventas.Infrastructure;
using PuntoMarket.Ventas.Infrastructure.Persistence;

namespace PuntoMarket.Ventas.Tests.Persistence.Integration;

internal sealed class BaseDatosVentasPrueba : IAsyncDisposable
{
    private readonly string cadenaAdministracion;
    private readonly string nombre = $"ventas_test_{Guid.NewGuid():N}";
    private readonly CancellationTokenSource limite = new(TimeSpan.FromSeconds(30));
    private ServiceProvider? servicios;
    private bool creada;

    public CancellationToken Ct => limite.Token;
    public ConexionMySql Fabrica => servicios!.GetRequiredService<ConexionMySql>();

    private BaseDatosVentasPrueba(string cadena)
    {
        var opciones = new MySqlConnectionStringBuilder(cadena);
        if (!opciones.Database.StartsWith("ventas_test_", StringComparison.Ordinal))
            throw new InvalidOperationException("VENTAS_TEST_MYSQL debe indicar una base con prefijo ventas_test_. No se permite usar la base habitual de Ventas.");
        opciones.Database = "";
        opciones.Pooling = false;
        opciones.ConnectionTimeout = 5;
        opciones.DefaultCommandTimeout = 15;
        cadenaAdministracion = opciones.ConnectionString;
    }

    public static async Task<BaseDatosVentasPrueba> CrearAsync(bool inicializar = true)
    {
        var cadena = Environment.GetEnvironmentVariable("VENTAS_TEST_MYSQL");
        if (string.IsNullOrWhiteSpace(cadena))
            throw new InvalidOperationException("VENTAS_TEST_MYSQL no está configurada.");
        var baseDatos = new BaseDatosVentasPrueba(cadena);
        try
        {
            await using var administrador = new MySqlConnection(baseDatos.cadenaAdministracion);
            await administrador.OpenAsync(baseDatos.Ct);
            await using var crear = new MySqlCommand(
                $"CREATE DATABASE `{baseDatos.nombre}` CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci", administrador);
            await crear.ExecuteNonQueryAsync(baseDatos.Ct);
            baseDatos.creada = true;

            var opciones = new MySqlConnectionStringBuilder(baseDatos.cadenaAdministracion) { Database = baseDatos.nombre };
            var configuracion = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:MySqlConnection"] = opciones.ConnectionString
            }).Build();
            baseDatos.servicios = new ServiceCollection().AddVentasInfrastructure(configuracion).BuildServiceProvider();
            if (inicializar) await baseDatos.InicializarAsync();
            return baseDatos;
        }
        catch
        {
            await baseDatos.DisposeAsync();
            throw;
        }
    }

    public Task InicializarAsync() => servicios!.GetRequiredService<IHostedService>().StartAsync(Ct);

    public async ValueTask DisposeAsync()
    {
        try
        {
            if (servicios is not null) await servicios.DisposeAsync();
            if (creada)
            {
                using var limpieza = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                await using var administrador = new MySqlConnection(cadenaAdministracion);
                await administrador.OpenAsync(limpieza.Token);
                // Solo se elimina el nombre aleatorio generado aquí, después de haberlo creado sin IF NOT EXISTS.
                await using var eliminar = new MySqlCommand($"DROP DATABASE `{nombre}`", administrador);
                await eliminar.ExecuteNonQueryAsync(limpieza.Token);
                creada = false;
            }
        }
        finally
        {
            limite.Dispose();
        }
    }
}
