using Microsoft.Extensions.Configuration;
using MySql.Data.MySqlClient;

namespace PuntoMarket.Ventas.Infrastructure.Persistence;

public sealed class ConexionMySql
{
    private readonly Lazy<string> cadenaConexion;

    public ConexionMySql(IConfiguration configuracion)
    {
        ArgumentNullException.ThrowIfNull(configuracion);
        cadenaConexion = new Lazy<string>(() => Normalizar(
            configuracion.GetConnectionString("MySqlConnection")));
    }

    /// <summary>Crea una conexión cerrada. El llamador debe disponerla después de usarla.</summary>
    public MySqlConnection CrearConexion() => new(cadenaConexion.Value);

    /// <summary>Abre una conexión. El llamador debe disponerla con await using.</summary>
    public async Task<MySqlConnection> AbrirConexionAsync(CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var conexion = CrearConexion();
        try
        {
            await conexion.OpenAsync(ct);
            return conexion;
        }
        catch
        {
            await conexion.DisposeAsync();
            throw;
        }
    }

    private static string Normalizar(string? cadena)
    {
        if (string.IsNullOrWhiteSpace(cadena))
        {
            throw new InvalidOperationException(
                "Configure ConnectionStrings:MySqlConnection para la persistencia de ventas.");
        }

        return new MySqlConnectionStringBuilder(cadena) { AllowUserVariables = true }.ConnectionString;
    }
}
