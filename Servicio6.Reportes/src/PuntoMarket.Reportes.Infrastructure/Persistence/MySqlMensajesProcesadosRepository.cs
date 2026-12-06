using MySqlConnector;
using PuntoMarket.Reportes.Application.Ports;

namespace PuntoMarket.Reportes.Infrastructure.Persistence;

/// <summary>ADAPTER del puerto de idempotencia sobre la tabla ProcessedMessages.</summary>
public sealed class MySqlMensajesProcesadosRepository(MySqlDataSource dataSource, TimeProvider reloj) : IMensajesProcesadosRepository
{
    public async Task<bool> YaProcesadoAsync(string mensajeId, CancellationToken ct)
    {
        await using var conexion = await dataSource.OpenConnectionAsync(ct);
        await using var comando = new MySqlCommand("SELECT 1 FROM ProcessedMessages WHERE messageId = @id", conexion);
        comando.Parameters.AddWithValue("@id", mensajeId);
        return await comando.ExecuteScalarAsync(ct) is not null;
    }

    public async Task MarcarAsync(string mensajeId, CancellationToken ct)
    {
        await using var conexion = await dataSource.OpenConnectionAsync(ct);
        await using var comando = new MySqlCommand(
            "INSERT IGNORE INTO ProcessedMessages (messageId, processedAt) VALUES (@id, @fecha)", conexion);
        comando.Parameters.AddWithValue("@id", mensajeId);
        comando.Parameters.AddWithValue("@fecha", reloj.GetUtcNow().UtcDateTime);
        await comando.ExecuteNonQueryAsync(ct);
    }
}
