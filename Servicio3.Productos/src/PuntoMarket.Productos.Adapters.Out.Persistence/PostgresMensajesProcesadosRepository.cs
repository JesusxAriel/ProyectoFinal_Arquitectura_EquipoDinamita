using Npgsql;
using PuntoMarket.Productos.Application.Ports.Out;

namespace PuntoMarket.Productos.Adapters.Out.Persistence;

public sealed class PostgresMensajesProcesadosRepository : IMensajesProcesadosRepository
{
    private readonly NpgsqlDataSource source;

    public PostgresMensajesProcesadosRepository(NpgsqlDataSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        this.source = source;
    }

    public async Task<bool> YaProcesadoAsync(string mensajeId, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        Validar(mensajeId);
        await using var consultar = source.CreateCommand("SELECT EXISTS(SELECT 1 FROM mensajes_procesados WHERE mensaje_id=@id)");
        consultar.Parameters.AddWithValue("id", mensajeId);
        return (bool)(await consultar.ExecuteScalarAsync(ct))!;
    }

    public async Task MarcarAsync(string mensajeId, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        Validar(mensajeId);
        await using var registrar = source.CreateCommand("INSERT INTO mensajes_procesados(mensaje_id) VALUES(@id) ON CONFLICT(mensaje_id) DO NOTHING");
        registrar.Parameters.AddWithValue("id", mensajeId);
        await registrar.ExecuteNonQueryAsync(ct);
    }

    private static void Validar(string? mensajeId)
    {
        if (string.IsNullOrWhiteSpace(mensajeId) || mensajeId.Length > 64 || mensajeId != mensajeId.Trim()
            || !Guid.TryParse(mensajeId, out var id) || id == Guid.Empty)
            throw new ArgumentException("El identificador del mensaje debe ser un GUID no vacío, sin espacios exteriores y de hasta 64 caracteres.", nameof(mensajeId));
    }
}
