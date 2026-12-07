using MySql.Data.MySqlClient;
using PuntoMarket.Ventas.Application.Ports;
using PuntoMarket.Ventas.Infrastructure.Persistence;
using Xunit;

namespace PuntoMarket.Ventas.Tests.Persistence.Integration;

[Trait("Categoria", "IntegracionMySql")]
public sealed class MySqlMensajesProcesadosRepositoryIntegrationTests
{
    [MySqlFact]
    public async Task Mensaje_nuevo_no_existe_y_despues_de_marcar_existe_con_identificador_original_y_fecha_UTC()
    {
        await using var bd = await BaseDatosVentasPrueba.CrearAsync();
        IMensajesProcesadosRepository repositorio = new MySqlMensajesProcesadosRepository(bd.Fabrica);
        const string mensajeId = "original-ñ-'1";
        Assert.False(await repositorio.YaProcesadoAsync(mensajeId, bd.Ct));
        await using var conexion = await bd.Fabrica.AbrirConexionAsync(bd.Ct);
        await using var reloj = new MySqlCommand("SELECT UTC_TIMESTAMP()", conexion);
        var antes = Convert.ToDateTime(await reloj.ExecuteScalarAsync(bd.Ct));

        await repositorio.MarcarAsync(mensajeId, bd.Ct);

        Assert.True(await repositorio.YaProcesadoAsync(mensajeId, bd.Ct));
        var despues = Convert.ToDateTime(await reloj.ExecuteScalarAsync(bd.Ct));
        await using var consulta = new MySqlCommand("SELECT messageId, processedAt FROM ProcessedMessages", conexion);
        await using var lector = await consulta.ExecuteReaderAsync(bd.Ct);
        Assert.True(await lector.ReadAsync(bd.Ct));
        Assert.Equal(mensajeId, lector.GetString(0));
        Assert.InRange(lector.GetDateTime(1), antes, despues);
        Assert.False(await lector.ReadAsync(bd.Ct));
    }

    [MySqlFact]
    public async Task Marcar_repetidamente_no_duplica_ni_actualiza_la_fecha_original()
    {
        await using var bd = await BaseDatosVentasPrueba.CrearAsync();
        await using var conexion = await bd.Fabrica.AbrirConexionAsync(bd.Ct);
        var original = new DateTime(2001, 2, 3, 4, 5, 6);
        await using var insertar = new MySqlCommand("INSERT INTO ProcessedMessages (messageId, processedAt) VALUES (@id, @fecha)", conexion);
        insertar.Parameters.AddWithValue("@id", "original");
        insertar.Parameters.AddWithValue("@fecha", original);
        await insertar.ExecuteNonQueryAsync(bd.Ct);
        var repositorio = new MySqlMensajesProcesadosRepository(bd.Fabrica);

        for (var i = 0; i < 3; i++) await repositorio.MarcarAsync("original", bd.Ct);

        await using var consulta = new MySqlCommand("SELECT processedAt FROM ProcessedMessages", conexion);
        await using var lector = await consulta.ExecuteReaderAsync(bd.Ct);
        Assert.True(await lector.ReadAsync(bd.Ct));
        Assert.Equal(original, lector.GetDateTime(0));
        Assert.False(await lector.ReadAsync(bd.Ct));
    }

    [MySqlFact]
    public async Task Distintos_identificadores_se_almacenan_independientemente()
    {
        await using var bd = await BaseDatosVentasPrueba.CrearAsync();
        var repositorio = new MySqlMensajesProcesadosRepository(bd.Fabrica);

        await repositorio.MarcarAsync("primero", bd.Ct);
        await repositorio.MarcarAsync("segundo", bd.Ct);

        Assert.True(await repositorio.YaProcesadoAsync("primero", bd.Ct));
        Assert.True(await repositorio.YaProcesadoAsync("segundo", bd.Ct));
        Assert.False(await repositorio.YaProcesadoAsync("tercero", bd.Ct));
        await using var conexion = await bd.Fabrica.AbrirConexionAsync(bd.Ct);
        await using var consulta = new MySqlCommand("SELECT COUNT(*) FROM ProcessedMessages", conexion);
        Assert.Equal(2L, Convert.ToInt64(await consulta.ExecuteScalarAsync(bd.Ct)));
    }

    [MySqlFact]
    public async Task Inserciones_concurrentes_del_mismo_identificador_generan_un_solo_registro()
    {
        await using var bd = await BaseDatosVentasPrueba.CrearAsync();
        var repositorio = new MySqlMensajesProcesadosRepository(bd.Fabrica);

        await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => repositorio.MarcarAsync("concurrente", bd.Ct)));

        Assert.True(await repositorio.YaProcesadoAsync("concurrente", bd.Ct));
        await using var conexion = await bd.Fabrica.AbrirConexionAsync(bd.Ct);
        await using var consulta = new MySqlCommand("SELECT COUNT(*) FROM ProcessedMessages", conexion);
        Assert.Equal(1L, Convert.ToInt64(await consulta.ExecuteScalarAsync(bd.Ct)));
    }

    [MySqlFact]
    public async Task Cancelacion_previa_se_propaga_sin_insertar_datos()
    {
        await using var bd = await BaseDatosVentasPrueba.CrearAsync();
        using var cancelacion = new CancellationTokenSource();
        cancelacion.Cancel();
        var repositorio = new MySqlMensajesProcesadosRepository(bd.Fabrica);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => repositorio.MarcarAsync("original", cancelacion.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => repositorio.YaProcesadoAsync("original", cancelacion.Token));

        Assert.False(await repositorio.YaProcesadoAsync("original", bd.Ct));
    }

    [MySqlFact]
    public async Task Errores_reales_por_tabla_inexistente_se_propagan_en_ambos_metodos()
    {
        await using var bd = await BaseDatosVentasPrueba.CrearAsync(inicializar: false);
        var repositorio = new MySqlMensajesProcesadosRepository(bd.Fabrica);

        var consulta = await Assert.ThrowsAsync<MySqlException>(() => repositorio.YaProcesadoAsync("original", bd.Ct));
        var insercion = await Assert.ThrowsAsync<MySqlException>(() => repositorio.MarcarAsync("original", bd.Ct));

        Assert.Equal(1146, consulta.Number);
        Assert.Equal(1146, insercion.Number);
    }

    [MySqlFact]
    public async Task Identificador_que_excede_la_longitud_no_se_trunca_ni_se_trata_como_duplicado()
    {
        await using var bd = await BaseDatosVentasPrueba.CrearAsync();
        var repositorio = new MySqlMensajesProcesadosRepository(bd.Fabrica);

        var error = await Assert.ThrowsAsync<MySqlException>(() => repositorio.MarcarAsync(new string('x', 65), bd.Ct));

        Assert.Equal(1406, error.Number);
        await using var conexion = await bd.Fabrica.AbrirConexionAsync(bd.Ct);
        await using var consulta = new MySqlCommand("SELECT COUNT(*) FROM ProcessedMessages", conexion);
        Assert.Equal(0L, Convert.ToInt64(await consulta.ExecuteScalarAsync(bd.Ct)));
    }
}
