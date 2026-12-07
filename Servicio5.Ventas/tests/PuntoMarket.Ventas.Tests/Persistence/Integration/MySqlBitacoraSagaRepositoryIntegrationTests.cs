using MySql.Data.MySqlClient;
using PuntoMarket.Ventas.Application.Ports;
using PuntoMarket.Ventas.Infrastructure.Persistence;
using Xunit;

namespace PuntoMarket.Ventas.Tests.Persistence.Integration;

[Trait("Categoria", "IntegracionMySql")]
public sealed class MySqlBitacoraSagaRepositoryIntegrationTests
{
    [MySqlFact]
    public async Task Inserta_los_datos_originales_y_MySQL_asigna_identificador_y_fecha()
    {
        await using var bd = await BaseDatosVentasPrueba.CrearAsync();
        await using var conexion = await bd.Fabrica.AbrirConexionAsync(bd.Ct);
        await using var reloj = new MySqlCommand("SELECT CURRENT_TIMESTAMP", conexion);
        var antes = Convert.ToDateTime(await reloj.ExecuteScalarAsync(bd.Ct));
        IBitacoraSagaRepository repositorio = new MySqlBitacoraSagaRepository(bd.Fabrica);
        const string usuario = "caja.o'hara";
        const string detalle = "Detalle ñ '); SELECT 1; --";

        await repositorio.RegistrarAsync(12, "StockSolicitado", "Iniciado", usuario, detalle, bd.Ct);

        var despues = Convert.ToDateTime(await reloj.ExecuteScalarAsync(bd.Ct));
        await using var consulta = new MySqlCommand("SELECT id, idVenta, paso, estado, usuario, detalle, fecha FROM BitacoraSaga", conexion);
        await using var lector = await consulta.ExecuteReaderAsync(bd.Ct);
        Assert.True(await lector.ReadAsync(bd.Ct));
        Assert.True(lector.GetInt64(0) > 0);
        Assert.Equal(12, lector.GetInt32(1));
        Assert.Equal("StockSolicitado", lector.GetString(2));
        Assert.Equal("Iniciado", lector.GetString(3));
        Assert.Equal(usuario, lector.GetString(4));
        Assert.Equal(detalle, lector.GetString(5));
        Assert.InRange(lector.GetDateTime(6), antes, despues);
        Assert.False(await lector.ReadAsync(bd.Ct));
    }

    [MySqlFact]
    public async Task Detalle_nulo_se_persiste_como_SQL_NULL()
    {
        await using var bd = await BaseDatosVentasPrueba.CrearAsync();
        var repositorio = new MySqlBitacoraSagaRepository(bd.Fabrica);

        await repositorio.RegistrarAsync(12, "StockSolicitado", "Iniciado", "caja.prueba", null, bd.Ct);

        await using var conexion = await bd.Fabrica.AbrirConexionAsync(bd.Ct);
        await using var consulta = new MySqlCommand("SELECT detalle FROM BitacoraSaga", conexion);
        Assert.Same(DBNull.Value, await consulta.ExecuteScalarAsync(bd.Ct));
    }

    [MySqlFact]
    public async Task Cancelacion_previa_no_inserta_datos()
    {
        await using var bd = await BaseDatosVentasPrueba.CrearAsync();
        using var cancelacion = new CancellationTokenSource();
        cancelacion.Cancel();
        var repositorio = new MySqlBitacoraSagaRepository(bd.Fabrica);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => repositorio.RegistrarAsync(12, "StockSolicitado", "Iniciado", "caja.prueba", null, cancelacion.Token));

        await using var conexion = await bd.Fabrica.AbrirConexionAsync(bd.Ct);
        await using var consulta = new MySqlCommand("SELECT COUNT(*) FROM BitacoraSaga", conexion);
        Assert.Equal(0L, Convert.ToInt64(await consulta.ExecuteScalarAsync(bd.Ct)));
    }

    [MySqlFact]
    public async Task Propaga_el_error_real_cuando_no_existe_la_tabla()
    {
        await using var bd = await BaseDatosVentasPrueba.CrearAsync(inicializar: false);
        var repositorio = new MySqlBitacoraSagaRepository(bd.Fabrica);

        var error = await Assert.ThrowsAsync<MySqlException>(() => repositorio.RegistrarAsync(12, "StockSolicitado", "Iniciado", "caja.prueba", null, bd.Ct));

        Assert.Equal(1146, error.Number);
    }

    [MySqlFact]
    public async Task Longitudes_excedidas_se_rechazan_sin_truncar_los_datos()
    {
        await using var bd = await BaseDatosVentasPrueba.CrearAsync();
        var repositorio = new MySqlBitacoraSagaRepository(bd.Fabrica);
        var valores = new[]
        {
            (Paso: new string('p', 61), Estado: "Iniciado", Usuario: "caja", Detalle: "detalle"),
            (Paso: "StockSolicitado", Estado: new string('e', 31), Usuario: "caja", Detalle: "detalle"),
            (Paso: "StockSolicitado", Estado: "Iniciado", Usuario: new string('u', 101), Detalle: "detalle"),
            (Paso: "StockSolicitado", Estado: "Iniciado", Usuario: "caja", Detalle: new string('d', 501))
        };
        foreach (var valor in valores)
        {
            var error = await Assert.ThrowsAsync<MySqlException>(() => repositorio.RegistrarAsync(12, valor.Paso, valor.Estado, valor.Usuario, valor.Detalle, bd.Ct));
            Assert.Equal(1406, error.Number);
        }
        await using var conexion = await bd.Fabrica.AbrirConexionAsync(bd.Ct);
        await using var consulta = new MySqlCommand("SELECT COUNT(*) FROM BitacoraSaga", conexion);
        Assert.Equal(0L, Convert.ToInt64(await consulta.ExecuteScalarAsync(bd.Ct)));
    }
}
