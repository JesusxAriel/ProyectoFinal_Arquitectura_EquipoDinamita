using MySqlConnector;
using PuntoMarket.Reportes.Infrastructure.Persistence;
using Xunit;

namespace PuntoMarket.Reportes.Tests.MySql;

public class MigracionAuditoriaMySqlTests : BaseDeDatosDePrueba
{
    protected override IEnumerable<string> Migraciones => [ReportesSql.LeerMigracionInicial()];

    [FactSiHayMySql]
    public async Task La_migracion_actualiza_una_base_ya_creada_sin_perder_datos_y_se_puede_repetir()
    {
        await using var conexion = await DataSource.OpenConnectionAsync();
        await EjecutarAsync(conexion, """
            INSERT INTO Comprobante (ventaId, nroComprobante, fecha, usuario, clienteId, nitCi,
                                     razonSocial, subtotal, descuento, total)
            VALUES (1, 'V-0001', UTC_TIMESTAMP(), 'jperez', 4, '1234567', 'Juan Pérez', 10, 0, 10)
            """);

        for (var arranque = 0; arranque < 2; arranque++)
        {
            foreach (var migracion in ReportesSql.LeerMigraciones())
                await EjecutarAsync(conexion, migracion);
        }

        await using var consulta = new MySqlCommand(
            "SELECT COUNT(*) FROM Comprobante WHERE ventaId = 1 AND generado_por IS NULL AND anulado_en IS NULL", conexion);
        Assert.Equal(1L, await consulta.ExecuteScalarAsync());
    }

    private static async Task EjecutarAsync(MySqlConnection conexion, string sql)
    {
        await using var comando = new MySqlCommand(sql, conexion);
        await comando.ExecuteNonQueryAsync();
    }
}
