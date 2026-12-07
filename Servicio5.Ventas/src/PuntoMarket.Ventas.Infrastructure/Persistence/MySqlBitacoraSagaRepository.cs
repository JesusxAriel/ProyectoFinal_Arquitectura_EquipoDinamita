using System.Data.Common;
using MySql.Data.MySqlClient;
using PuntoMarket.Ventas.Application.Ports;

namespace PuntoMarket.Ventas.Infrastructure.Persistence;

public sealed class MySqlBitacoraSagaRepository : IBitacoraSagaRepository
{
    private readonly Func<CancellationToken, Task<DbConnection>> abrirConexion;

    public MySqlBitacoraSagaRepository(ConexionMySql conexion)
        : this(async ct => await conexion.AbrirConexionAsync(ct))
    {
        ArgumentNullException.ThrowIfNull(conexion);
    }

    internal MySqlBitacoraSagaRepository(Func<CancellationToken, Task<DbConnection>> abrirConexion)
    {
        ArgumentNullException.ThrowIfNull(abrirConexion);
        this.abrirConexion = abrirConexion;
    }

    public async Task RegistrarAsync(int ventaId, string paso, string estado, string usuario,
        string? detalle, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var conexion = await abrirConexion(ct);
        await using var comando = conexion.CreateCommand();
        comando.CommandText = """
            INSERT INTO BitacoraSaga (idVenta, paso, estado, usuario, detalle)
            VALUES (@idVenta, @paso, @estado, @usuario, @detalle)
            """;
        comando.Parameters.Add(new MySqlParameter("@idVenta", MySqlDbType.Int32) { Value = ventaId });
        comando.Parameters.Add(new MySqlParameter("@paso", MySqlDbType.VarChar) { Value = paso });
        comando.Parameters.Add(new MySqlParameter("@estado", MySqlDbType.VarChar) { Value = estado });
        comando.Parameters.Add(new MySqlParameter("@usuario", MySqlDbType.VarChar) { Value = usuario });
        comando.Parameters.Add(new MySqlParameter("@detalle", MySqlDbType.VarChar) { Value = (object?)detalle ?? DBNull.Value });
        ct.ThrowIfCancellationRequested();
        await comando.ExecuteNonQueryAsync(ct);
    }
}
