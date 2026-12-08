using MySqlConnector;
using PuntoMarket.Reportes.Application.Ports.Consultas;
using PuntoMarket.Reportes.Domain;
using PuntoMarket.Reportes.Domain.Resumen;

namespace PuntoMarket.Reportes.Infrastructure.Persistence;

public sealed class MySqlConsultaTendenciaDeVentas(MySqlDataSource dataSource) : IConsultaTendenciaDeVentas
{
    private const string Sql = """
        SELECT DATE(DATE_ADD(fecha, INTERVAL @desfase HOUR)) AS dia, SUM(total) AS monto
        FROM Comprobante
        WHERE estado = 'CONFIRMADA'
        GROUP BY dia
        ORDER BY dia ASC
        """;

    public async Task<IReadOnlyList<PuntoDeTendencia>> ConsultarAsync(CancellationToken cancelacion)
    {
        await using var conexion = await dataSource.OpenConnectionAsync(cancelacion);
        await using var comando = new MySqlCommand(Sql, conexion);
        comando.Parameters.AddWithValue("@desfase", HoraBolivia.DesfaseHoras);
        await using var lector = await comando.ExecuteReaderAsync(cancelacion);

        var puntos = new List<PuntoDeTendencia>();
        while (await lector.ReadAsync(cancelacion))
            puntos.Add(new PuntoDeTendencia(DateOnly.FromDateTime(lector.GetDateTime(0)), lector.GetDecimal(1)));
        return puntos;
    }
}
