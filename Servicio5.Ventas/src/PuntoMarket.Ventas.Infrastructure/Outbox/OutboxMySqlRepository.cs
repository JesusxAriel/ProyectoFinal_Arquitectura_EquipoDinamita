using Microsoft.Extensions.Configuration;
using MySql.Data.MySqlClient;

namespace PuntoMarket.Ventas.Infrastructure.Outbox;

public sealed class OutboxMySqlRepository : IOutboxRepository
{
    private const int MaximoIntentos = 5;
    private readonly string cadenaConexion;

    public OutboxMySqlRepository(IConfiguration configuracion)
    {
        ArgumentNullException.ThrowIfNull(configuracion);
        cadenaConexion = configuracion.GetConnectionString("MySqlConnection") ?? string.Empty;
        if (string.IsNullOrWhiteSpace(cadenaConexion))
            throw new InvalidOperationException(
                "Configure ConnectionStrings:MySqlConnection para la persistencia de ventas.");
    }

    public async Task GuardarAsync(string mensajeId, string routingKey, string payload, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(mensajeId);
        ArgumentException.ThrowIfNullOrWhiteSpace(routingKey);
        ArgumentNullException.ThrowIfNull(payload);

        await using var conexion = await AbrirConexionAsync(ct);
        await using var comando = conexion.CreateCommand();
        comando.CommandText = """
            INSERT INTO Outbox (mensajeId, routingKey, payload, estado, intentos)
            VALUES (@mensajeId, @routingKey, @payload, 'PENDIENTE', 0);
            """;
        comando.Parameters.Add("@mensajeId", MySqlDbType.VarChar).Value = mensajeId;
        comando.Parameters.Add("@routingKey", MySqlDbType.VarChar).Value = routingKey;
        comando.Parameters.Add("@payload", MySqlDbType.JSON).Value = payload;
        await comando.ExecuteNonQueryAsync(ct);
    }

    public async Task<IReadOnlyList<OutboxMensaje>> ObtenerPendientesAsync(int maximo, CancellationToken ct = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximo);

        await using var conexion = await AbrirConexionAsync(ct);
        await using var comando = conexion.CreateCommand();
        comando.CommandText = """
            SELECT id, mensajeId, routingKey, payload, intentos
            FROM Outbox
            WHERE estado = 'PENDIENTE'
            ORDER BY id
            LIMIT @maximo;
            """;
        comando.Parameters.Add("@maximo", MySqlDbType.Int32).Value = maximo;

        var mensajes = new List<OutboxMensaje>();
        await using var lector = await comando.ExecuteReaderAsync(ct);
        while (await lector.ReadAsync(ct))
        {
            mensajes.Add(new OutboxMensaje(
                lector.GetInt64(0),
                lector.GetString(1),
                lector.GetString(2),
                lector.GetString(3),
                lector.GetInt32(4)));
        }

        return mensajes;
    }

    public async Task MarcarConfirmadoAsync(long id, CancellationToken ct = default)
    {
        await using var conexion = await AbrirConexionAsync(ct);
        await using var comando = conexion.CreateCommand();
        comando.CommandText = """
            UPDATE Outbox
            SET estado = 'CONFIRMADO', fechaEnvio = UTC_TIMESTAMP()
            WHERE id = @id AND estado = 'PENDIENTE';
            """;
        comando.Parameters.Add("@id", MySqlDbType.Int64).Value = id;
        await EjecutarCambioPendienteAsync(comando, id, ct);
    }

    public async Task MarcarFallidoAsync(long id, CancellationToken ct = default)
    {
        await using var conexion = await AbrirConexionAsync(ct);
        await using var comando = conexion.CreateCommand();
        comando.CommandText = """
            UPDATE Outbox
            SET estado = CASE WHEN intentos + 1 >= @maximoIntentos THEN 'FALLIDO' ELSE 'PENDIENTE' END,
                intentos = intentos + 1
            WHERE id = @id AND estado = 'PENDIENTE';
            """;
        comando.Parameters.Add("@maximoIntentos", MySqlDbType.Int32).Value = MaximoIntentos;
        comando.Parameters.Add("@id", MySqlDbType.Int64).Value = id;
        await EjecutarCambioPendienteAsync(comando, id, ct);
    }

    private async Task<MySqlConnection> AbrirConexionAsync(CancellationToken ct)
    {
        var conexion = new MySqlConnection(cadenaConexion);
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

    private static async Task EjecutarCambioPendienteAsync(MySqlCommand comando, long id, CancellationToken ct)
    {
        if (await comando.ExecuteNonQueryAsync(ct) != 1)
            throw new InvalidOperationException($"El mensaje de Outbox {id} ya no está pendiente o no existe.");
    }
}
