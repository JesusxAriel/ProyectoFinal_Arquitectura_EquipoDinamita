using System.Data.Common;
using MySql.Data.MySqlClient;
using PuntoMarket.Ventas.Application.Ports;

namespace PuntoMarket.Ventas.Infrastructure.Persistence;

public sealed class MySqlMensajesProcesadosRepository : IMensajesProcesadosRepository
{
    private readonly Func<CancellationToken, Task<DbConnection>> abrirConexion;

    public MySqlMensajesProcesadosRepository(ConexionMySql conexion)
        : this(async ct => await conexion.AbrirConexionAsync(ct))
    {
        ArgumentNullException.ThrowIfNull(conexion);
    }

    internal MySqlMensajesProcesadosRepository(Func<CancellationToken, Task<DbConnection>> abrirConexion)
    {
        ArgumentNullException.ThrowIfNull(abrirConexion);
        this.abrirConexion = abrirConexion;
    }

    public async Task<bool> YaProcesadoAsync(string mensajeId, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var conexion = await abrirConexion(ct);
        await using var comando = conexion.CreateCommand();
        comando.CommandText = "SELECT 1 FROM ProcessedMessages WHERE messageId = @messageId LIMIT 1";
        comando.Parameters.Add(new MySqlParameter("@messageId", MySqlDbType.VarChar) { Value = mensajeId });
        ct.ThrowIfCancellationRequested();
        var resultado = await comando.ExecuteScalarAsync(ct);
        return resultado is not null and not DBNull;
    }

    public async Task MarcarAsync(string mensajeId, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var conexion = await abrirConexion(ct);
        await using var comando = conexion.CreateCommand();
        comando.CommandText = """
            INSERT INTO ProcessedMessages (messageId, processedAt)
            VALUES (@messageId, UTC_TIMESTAMP())
            """;
        comando.Parameters.Add(new MySqlParameter("@messageId", MySqlDbType.VarChar) { Value = mensajeId });
        ct.ThrowIfCancellationRequested();
        try
        {
            await comando.ExecuteNonQueryAsync(ct);
        }
        catch (MySqlException ex) when (ex.Number == 1062)
        {
            ct.ThrowIfCancellationRequested();
        }
    }
}
