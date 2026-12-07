using MySqlConnector;
using PuntoMarket.Reportes.Application.Ports.Consultas;
using PuntoMarket.Reportes.Domain.Resumen;

namespace PuntoMarket.Reportes.Infrastructure.Persistence;

/// <summary>
/// Productos más vendidos, leyendo SOLO las tablas locales ComprobanteLinea y Comprobante.
/// Los comprobantes ANULADOS no cuentan. Desempata por id de producto para que el orden sea estable.
/// </summary>
public sealed class MySqlConsultaProductosMasVendidos(MySqlDataSource dataSource) : IConsultaProductosMasVendidos
{
    private const string Sql = """
        SELECT l.productoId, MAX(l.descripcion) AS descripcion, SUM(l.cantidad) AS unidades, SUM(l.subtotal) AS monto
        FROM ComprobanteLinea l
        INNER JOIN Comprobante c ON c.ventaId = l.ventaId
        WHERE c.estado = 'CONFIRMADA'
        GROUP BY l.productoId
        ORDER BY monto DESC, l.productoId ASC
        LIMIT @limite
        """;

    public async Task<IReadOnlyList<FilaDeProducto>> ConsultarAsync(int limite, CancellationToken cancelacion)
    {
        await using var conexion = await dataSource.OpenConnectionAsync(cancelacion);
        await using var comando = new MySqlCommand(Sql, conexion);
        comando.Parameters.AddWithValue("@limite", limite);
        await using var lector = await comando.ExecuteReaderAsync(cancelacion);

        var filas = new List<FilaDeProducto>();
        while (await lector.ReadAsync(cancelacion))
            filas.Add(new FilaDeProducto(lector.GetInt32(0), lector.GetString(1), Convert.ToInt64(lector.GetValue(2)), lector.GetDecimal(3)));
        return filas;
    }
}
