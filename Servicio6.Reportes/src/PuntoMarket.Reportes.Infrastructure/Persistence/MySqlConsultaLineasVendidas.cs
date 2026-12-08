using MySqlConnector;
using PuntoMarket.Reportes.Application.Ports.Consultas;
using PuntoMarket.Reportes.Domain.Resumen;

namespace PuntoMarket.Reportes.Infrastructure.Persistence;

public sealed class MySqlConsultaLineasVendidas(MySqlDataSource dataSource) : IConsultaLineasVendidas
{
    private const string Sql = """
        SELECT c.fecha, l.productoId, l.descripcion, l.cantidad, l.subtotal
        FROM ComprobanteLinea l
        INNER JOIN Comprobante c ON c.ventaId = l.ventaId
        WHERE c.estado = 'CONFIRMADA'
          AND (@desde IS NULL OR c.fecha >= @desde)
          AND (@hasta IS NULL OR c.fecha < @hasta)
        ORDER BY c.fecha, l.id
        """;

    public async Task<IReadOnlyList<LineaVendida>> ConsultarAsync(
        DateTime? desdeUtc, DateTime? hastaUtcExclusivo, CancellationToken cancelacion)
    {
        await using var conexion = await dataSource.OpenConnectionAsync(cancelacion);
        await using var comando = new MySqlCommand(Sql, conexion);
        comando.Parameters.AddWithValue("@desde", (object?)desdeUtc ?? DBNull.Value);
        comando.Parameters.AddWithValue("@hasta", (object?)hastaUtcExclusivo ?? DBNull.Value);
        await using var lector = await comando.ExecuteReaderAsync(cancelacion);

        var lineas = new List<LineaVendida>();
        while (await lector.ReadAsync(cancelacion))
            lineas.Add(new LineaVendida(DateTime.SpecifyKind(lector.GetDateTime(0), DateTimeKind.Utc),
                lector.GetInt32(1), lector.GetString(2), lector.GetInt32(3), lector.GetDecimal(4)));
        return lineas;
    }
}
