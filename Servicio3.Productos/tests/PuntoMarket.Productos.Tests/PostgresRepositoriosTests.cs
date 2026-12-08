using Npgsql;
using PuntoMarket.Productos.Adapters.Out.Persistence;
using PuntoMarket.Productos.Application.Ports.Out;
using PuntoMarket.Productos.Domain;
using Entorno = PuntoMarket.Productos.Tests.PostgresStockCrudTests.Entorno;

namespace PuntoMarket.Productos.Tests;

public sealed class PostgresRepositoriosTests
{
    [PostgresFact]
    public async Task DescuentaTresDeCincoRechazaOtroTresYPermiteAgotarElStock()
    {
        await using var e = await Entorno.CrearAsync();
        var id = await CrearAsync(e, "DESCUENTO", 5);
        var repo = new PostgresStockRepository(e.Source);
        Assert.True((await repo.DescontarAsync([new(id, 3)], "caja", default)).IsSuccess);
        var actualizado = (await e.Repo.ObtenerAsync(id, default)).Value;
        Assert.Equal(2, actualizado.Stock);
        Assert.NotNull(actualizado.FechaActualizacion);
        Assert.Equal("caja", actualizado.IdUsuarioActualizacion);
        var insuficiente = await repo.DescontarAsync([new(id, 3)], "caja", default);
        Assert.Equal("Stock.Insuficiente", insuficiente.Error.Code);
        Assert.Equal($"Stock insuficiente de «{actualizado.Nombre}»: quedan 2.", insuficiente.Error.Message);
        var conservado = (await e.Repo.ObtenerAsync(id, default)).Value;
        Assert.Equal(2, conservado.Stock);
        Assert.Equal(actualizado.FechaActualizacion, conservado.FechaActualizacion);
        Assert.True((await repo.DescontarAsync([new(id, 2)], "caja", default)).IsSuccess);
        Assert.Equal(0, await StockAsync(e, id));
    }

    [PostgresFact]
    public async Task DescuentoDistingueProductoInexistenteEInactivo()
    {
        await using var e = await Entorno.CrearAsync();
        var id = await CrearAsync(e, "INACTIVO", 5);
        Assert.True((await e.Repo.DesactivarAsync(id, "usuario-fixture", default)).IsSuccess);
        var repo = new PostgresStockRepository(e.Source);
        var ausente = await repo.DescontarAsync([new(int.MaxValue, 1)], "caja", default);
        Assert.Equal(ErrorType.NotFound, ausente.Error.Type);
        Assert.Equal("Stock.ProductoNoEncontrado", ausente.Error.Code);
        var inactivo = await repo.DescontarAsync([new(id, 1)], "caja", default);
        Assert.Equal("Stock.ProductoInactivo", inactivo.Error.Code);
        Assert.Equal(5, await StockAsync(e, id));
    }

    [PostgresFact]
    public async Task AgrupaRepetidosSinPerderCantidadesYDetectaDesbordamiento()
    {
        await using var e = await Entorno.CrearAsync();
        var id = await CrearAsync(e, "REPETIDOS", 5);
        var repo = new PostgresStockRepository(e.Source);
        var exceso = await repo.DescontarAsync([new(id, int.MaxValue), new(id, 1)], "caja", default);
        Assert.Equal(ErrorType.Validation, exceso.Error.Type);
        Assert.Equal(5, await StockAsync(e, id));
        var insuficiente = await repo.DescontarAsync([new(id, 3), new(id, 3)], "caja", default);
        Assert.Equal("Stock.Insuficiente", insuficiente.Error.Code);
        Assert.Equal(5, await StockAsync(e, id));
        Assert.True((await repo.DescontarAsync([new(id, 2), new(id, 3)], "caja", default)).IsSuccess);
        Assert.Equal(0, await StockAsync(e, id));
    }

    [PostgresFact]
    public async Task DescuentaVariosProductosConEntradaEnOrdenInverso()
    {
        await using var e = await Entorno.CrearAsync();
        var primero = await CrearAsync(e, "VARIOS-1", 10);
        var segundo = await CrearAsync(e, "VARIOS-2", 8);
        Assert.True((await new PostgresStockRepository(e.Source).DescontarAsync([new(segundo, 2), new(primero, 3)], "caja", default)).IsSuccess);
        Assert.Equal(7, await StockAsync(e, primero));
        Assert.Equal(6, await StockAsync(e, segundo));
    }

    [PostgresFact]
    public async Task DescuentoRevierteTodasLasLineasAnteInsuficienteAusenteOInactivo()
    {
        await using var e = await Entorno.CrearAsync();
        var primero = await CrearAsync(e, "ROLLBACK-1", 5);
        var segundo = await CrearAsync(e, "ROLLBACK-2", 1);
        var repo = new PostgresStockRepository(e.Source);
        Assert.Equal("Stock.Insuficiente", (await repo.DescontarAsync([new(primero, 2), new(segundo, 3)], "caja", default)).Error.Code);
        Assert.Equal(5, await StockAsync(e, primero));
        Assert.Equal(1, await StockAsync(e, segundo));
        Assert.Equal("Stock.ProductoNoEncontrado", (await repo.DescontarAsync([new(primero, 2), new(int.MaxValue, 1)], "caja", default)).Error.Code);
        Assert.Equal(5, await StockAsync(e, primero));
        Assert.True((await e.Repo.DesactivarAsync(segundo, "usuario-fixture", default)).IsSuccess);
        Assert.Equal("Stock.ProductoInactivo", (await repo.DescontarAsync([new(primero, 2), new(segundo, 1)], "caja", default)).Error.Code);
        Assert.Equal(5, await StockAsync(e, primero));
        Assert.Null((await e.Repo.ObtenerAsync(primero, default)).Value.FechaActualizacion);
    }

    [PostgresFact]
    public async Task DosDescuentosConcurrentesNoVendenLasMismasUltimasUnidades()
    {
        await using var e = await Entorno.CrearAsync();
        var id = await CrearAsync(e, "COMPETENCIA", 5);
        var iniciar = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<Result> DescontarAsync() { await iniciar.Task; return await new PostgresStockRepository(e.Source).DescontarAsync([new(id, 3)], "caja", default); }
        var a = DescontarAsync();
        var b = DescontarAsync();
        iniciar.SetResult();
        var resultados = await Task.WhenAll(a, b);
        Assert.Single(resultados, r => r.IsSuccess);
        Assert.Equal("Stock.Insuficiente", Assert.Single(resultados, r => r.IsFailure).Error.Code);
        Assert.Equal(2, await StockAsync(e, id));
    }

    [PostgresFact]
    public async Task RestauraRepetidosVariosProductosEInactivos()
    {
        await using var e = await Entorno.CrearAsync();
        var primero = await CrearAsync(e, "RESTAURAR-1", 2);
        var segundo = await CrearAsync(e, "RESTAURAR-2", 0);
        Assert.True((await e.Repo.DesactivarAsync(primero, "usuario-fixture", default)).IsSuccess);
        await new PostgresStockRepository(e.Source).RestaurarAsync([new(segundo, 4), new(primero, 2), new(primero, 3)], "caja", default);
        Assert.Equal(7, await StockAsync(e, primero));
        Assert.Equal(4, await StockAsync(e, segundo));
        Assert.False((await e.Repo.ObtenerAsync(primero, default)).Value.EstaActivo);
        Assert.NotNull((await e.Repo.ObtenerAsync(segundo, default)).Value.FechaActualizacion);
    }

    [PostgresFact]
    public async Task RestauracionRevierteTodasLasLineasAnteAusenteODesbordamiento()
    {
        await using var e = await Entorno.CrearAsync();
        var primero = await CrearAsync(e, "RESTAURAR-ROLLBACK-1", 5);
        var segundo = await CrearAsync(e, "RESTAURAR-ROLLBACK-2", int.MaxValue);
        var repo = new PostgresStockRepository(e.Source);
        await Assert.ThrowsAsync<InvalidOperationException>(() => repo.RestaurarAsync([new(primero, 2), new(int.MaxValue, 1)], "caja", default));
        Assert.Equal(5, await StockAsync(e, primero));
        await Assert.ThrowsAsync<OverflowException>(() => repo.RestaurarAsync([new(primero, 2), new(segundo, 1)], "caja", default));
        Assert.Equal(5, await StockAsync(e, primero));
        Assert.Equal(int.MaxValue, await StockAsync(e, segundo));
        Assert.Null((await e.Repo.ObtenerAsync(primero, default)).Value.FechaActualizacion);
    }

    [PostgresFact]
    public async Task RestauracionesConcurrentesNoPierdenIncrementosNiDesbordan()
    {
        await using var e = await Entorno.CrearAsync();
        var id = await CrearAsync(e, "RESTAURAR-CONCURRENTE", 1);
        var repo = new PostgresStockRepository(e.Source);
        await Task.WhenAll(repo.RestaurarAsync([new(id, 2)], "caja", default), repo.RestaurarAsync([new(id, 2)], "caja", default));
        Assert.Equal(5, await StockAsync(e, id));
        var limite = await CrearAsync(e, "RESTAURAR-LIMITE", int.MaxValue - 1);
        async Task<bool> IntentarAsync()
        {
            try { await repo.RestaurarAsync([new(limite, 1)], "caja", default); return true; }
            catch (OverflowException) { return false; }
        }
        var resultados = await Task.WhenAll(IntentarAsync(), IntentarAsync());
        Assert.Single(resultados, r => r);
        Assert.Single(resultados, r => !r);
        Assert.Equal(int.MaxValue, await StockAsync(e, limite));
    }

    [PostgresFact]
    public async Task ErroresPostgresSePropaganYReviertenCambiosPrevios()
    {
        await using var e = await Entorno.CrearAsync();
        var primero = await CrearAsync(e, "ERROR-1", 5);
        var segundo = await CrearAsync(e, "ERROR-2", 5);
        await using var trigger = e.Source.CreateCommand($"""
            CREATE FUNCTION fallo_stock() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN IF NEW.id={segundo} THEN RAISE EXCEPTION 'Fallo técnico de prueba'; END IF; RETURN NEW; END $$;
            CREATE TRIGGER fallo_stock BEFORE UPDATE ON producto FOR EACH ROW EXECUTE FUNCTION fallo_stock();
            """);
        await trigger.ExecuteNonQueryAsync();
        var repo = new PostgresStockRepository(e.Source);
        await Assert.ThrowsAsync<PostgresException>(() => repo.DescontarAsync([new(primero, 1), new(segundo, 1)], "caja", default));
        Assert.Equal(5, await StockAsync(e, primero));
        await Assert.ThrowsAsync<PostgresException>(() => repo.RestaurarAsync([new(primero, 1), new(segundo, 1)], "caja", default));
        Assert.Equal(5, await StockAsync(e, primero));
        Assert.Equal(5, await StockAsync(e, segundo));
    }

    [PostgresFact]
    public async Task CancelarDescuentoBloqueadoRevierteLasLineasAnteriores()
    {
        await using var e = await Entorno.CrearAsync();
        var primero = await CrearAsync(e, "CANCELAR-1", 5);
        var segundo = await CrearAsync(e, "CANCELAR-2", 5);
        await using var conexion = await e.Source.OpenConnectionAsync();
        await using var tx = await conexion.BeginTransactionAsync();
        await using var bloqueo = new NpgsqlCommand("SELECT pg_backend_pid() FROM producto WHERE id=@id FOR UPDATE", conexion, tx);
        bloqueo.Parameters.AddWithValue("id", segundo);
        var pid = (int)(await bloqueo.ExecuteScalarAsync())!;
        using var cancelar = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var tarea = new PostgresStockRepository(e.Source).DescontarAsync([new(primero, 1), new(segundo, 1)], "caja", cancelar.Token);
        try
        {
            await e.EsperarBloqueoAsync(pid, cancelar.Token);
            cancelar.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => tarea);
            Assert.Equal(5, await StockAsync(e, primero));
        }
        finally
        {
            cancelar.Cancel();
            try { await tarea; } catch (OperationCanceledException) { }
        }
    }

    [PostgresFact]
    public async Task MensajesConsultaRegistroRepetidoYConservacionLiteralDelIdentificador()
    {
        await using var e = await Entorno.CrearAsync();
        var repo = new PostgresMensajesProcesadosRepository(e.Source);
        const string id = "A73CD2D3-8297-4CB4-8DD9-66328EBAD552";
        Assert.False(await repo.YaProcesadoAsync(id, default));
        await repo.MarcarAsync(id, default);
        Assert.True(await repo.YaProcesadoAsync(id, default));
        await using var consultar = e.Source.CreateCommand("SELECT mensaje_id,procesado_en FROM mensajes_procesados");
        DateTime fecha;
        await using (var reader = await consultar.ExecuteReaderAsync())
        {
            Assert.True(await reader.ReadAsync());
            Assert.Equal(id, reader.GetString(0));
            fecha = reader.GetDateTime(1);
            Assert.False(await reader.ReadAsync());
        }
        await repo.MarcarAsync(id, default);
        await using var verificar = e.Source.CreateCommand("SELECT count(*) FROM mensajes_procesados WHERE mensaje_id=@id AND procesado_en=@fecha");
        verificar.Parameters.AddWithValue("id", id);
        verificar.Parameters.AddWithValue("fecha", fecha);
        Assert.Equal(1L, await verificar.ExecuteScalarAsync());
        Assert.False(await repo.YaProcesadoAsync(id.ToLowerInvariant(), default));
    }

    [PostgresFact]
    public async Task RegistroConcurrenteDelMismoMensajeInsertaUnaSolaFila()
    {
        await using var e = await Entorno.CrearAsync();
        var repo = new PostgresMensajesProcesadosRepository(e.Source);
        var id = Guid.NewGuid().ToString();
        await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => repo.MarcarAsync(id, default)));
        Assert.True(await repo.YaProcesadoAsync(id, default));
        await using var cantidad = e.Source.CreateCommand("SELECT count(*) FROM mensajes_procesados");
        Assert.Equal(1L, await cantidad.ExecuteScalarAsync());
    }

    private static async Task<int> CrearAsync(Entorno e, string codigo, int stock)
    {
        var resultado = await e.Repo.CrearAsync(await e.DatosAsync(codigo, stock), "usuario-fixture", default);
        Assert.True(resultado.IsSuccess, resultado.Error.Message);
        return resultado.Value.Id;
    }

    private static async Task<int> StockAsync(Entorno e, int id) => (await e.Repo.ObtenerAsync(id, default)).Value.Stock;
}
