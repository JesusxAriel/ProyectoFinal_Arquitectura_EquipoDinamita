using Npgsql;
using PuntoMarket.Productos.Adapters.Out.Persistence;
using PuntoMarket.Productos.Domain;

namespace PuntoMarket.Productos.Tests;

// Solo PRODUCTOS_TEST_POSTGRES, con la misma omisión explícita de la suite existente.
// Cada prueba usa y retira exclusivamente su propio esquema generado con un GUID.
public sealed class PostgresStockCrudTests
{
    [PostgresFact]
    public async Task Migracion002ActualizaFilasAnterioresYNoReiniciaStockNiMensajes()
    {
        await using var entorno = await Entorno.CrearAsync(inicializar: false);
        await entorno.EjecutarRecursoAsync("001_productos.sql");
        // Fixture histórico de esquema 001: el seed actual requiere la migración 002.
        await using var catalogosAnteriores = entorno.Source.CreateCommand("INSERT INTO categoria(nombre) VALUES('Alimentos'); INSERT INTO empaque(nombre) VALUES('Unidad')");
        await catalogosAnteriores.ExecuteNonQueryAsync();
        await using var insertar = entorno.Source.CreateCommand("""
            INSERT INTO producto(codigo,nombre,costo,precio_venta,categoria_id,empaque_id,proveedor_id,id_usuario_creacion)
            VALUES('ANTERIOR','Producto anterior',10,15,(SELECT min(id) FROM categoria),
                (SELECT min(id) FROM empaque),'proveedor-fixture','usuario-fixture') RETURNING id
            """);
        var id = (int)(await insertar.ExecuteScalarAsync())!;
        await entorno.Initializer.InicializarAsync(true);
        Assert.Equal(0, (await entorno.Repo.ObtenerAsync(id, default)).Value.Stock);

        await using var cambiar = entorno.Source.CreateCommand("""
            UPDATE producto SET stock=17;
            INSERT INTO mensajes_procesados(mensaje_id) VALUES('mensaje-fixture');
            """);
        await cambiar.ExecuteNonQueryAsync();
        await entorno.Initializer.InicializarAsync(true);
        await entorno.Initializer.InicializarAsync(true);
        Assert.Equal(17, (await entorno.Repo.ObtenerAsync(id, default)).Value.Stock);
        await using var versiones = entorno.Source.CreateCommand("SELECT array_agg(version ORDER BY version) FROM productos_migracion");
        Assert.Equal(new[] { 1, 2 }, (int[])(await versiones.ExecuteScalarAsync())!);
        await using var mensajes = entorno.Source.CreateCommand("SELECT count(*) FROM mensajes_procesados WHERE mensaje_id='mensaje-fixture' AND procesado_en IS NOT NULL");
        Assert.Equal(1L, await mensajes.ExecuteScalarAsync());
        await using var productos = entorno.Source.CreateCommand("SELECT count(*) FROM producto");
        Assert.Equal(1L, await productos.ExecuteScalarAsync()); // El seed no inventa productos.
    }

    [PostgresFact]
    public async Task AltaYConsultasPersistenStockCeroYPositivoYBaseRechazaNegativos()
    {
        await using var entorno = await Entorno.CrearAsync();
        foreach (var stock in new[] { 0, 50 })
        {
            var datos = await entorno.DatosAsync("STOCK-" + stock, stock);
            var creado = await entorno.Repo.CrearAsync(datos, "usuario-fixture", default);
            Assert.True(creado.IsSuccess, creado.Error.Message);
            Assert.Equal(stock, creado.Value.Stock);
            Assert.Equal(stock, (await entorno.Repo.ObtenerAsync(creado.Value.Id, default)).Value.Stock);
            var lista = await entorno.Repo.ListarAsync(new(Busqueda: datos.Codigo), default);
            Assert.Equal(stock, Assert.Single(lista.Value.Items).Stock);
            await using var negativo = entorno.Source.CreateCommand("UPDATE producto SET stock=-1 WHERE id=@id");
            negativo.Parameters.AddWithValue("id", creado.Value.Id);
            var error = await Assert.ThrowsAsync<PostgresException>(() => negativo.ExecuteNonQueryAsync());
            Assert.Equal(PostgresErrorCodes.CheckViolation, error.SqlState);
            Assert.Equal(stock, (await entorno.Repo.ObtenerAsync(creado.Value.Id, default)).Value.Stock);
        }
    }

    [PostgresFact]
    public async Task EdicionComercialNoSobrescribeDescuentoYRechazaStockAntiguo()
    {
        await using var entorno = await Entorno.CrearAsync();
        var datos = await entorno.DatosAsync("STOCK-EDICION", 50);
        var creado = await entorno.Repo.CrearAsync(datos, "creador-fixture", default);
        Assert.True(creado.IsSuccess);
        var id = creado.Value.Id;
        // Simula únicamente el efecto SQL de una Saga; no acredita el consumidor ni un repositorio de stock.
        await using var descuento = entorno.Source.CreateCommand("UPDATE producto SET stock=stock-3 WHERE id=@id");
        descuento.Parameters.AddWithValue("id", id);
        await descuento.ExecuteNonQueryAsync();

        var antiguo = await entorno.Repo.ActualizarAsync(id, datos with { Nombre = "No guardar", PrecioVenta = 16,
            MotivoCambioPrecio = "Ajuste de prueba" }, "editor-fixture", default);
        Assert.Equal("Producto.StockDesactualizado", antiguo.Error.Code);
        var sinCambios = (await entorno.Repo.ObtenerAsync(id, default)).Value;
        Assert.Equal(47, sinCambios.Stock);
        Assert.Equal(datos.Nombre, sinCambios.Nombre);
        Assert.Equal(15m, sinCambios.PrecioVenta);
        Assert.Null(sinCambios.IdUsuarioActualizacion);
        await using var historial = entorno.Source.CreateCommand("SELECT count(*) FROM historial_precio");
        Assert.Equal(0L, await historial.ExecuteScalarAsync());

        var editado = await entorno.Repo.ActualizarAsync(id, datos with { Stock = null, Nombre = "Nombre comercial" }, "editor-fixture", default);
        Assert.True(editado.IsSuccess, editado.Error.Message);
        Assert.Equal(47, editado.Value.Stock);
        Assert.Equal("Nombre comercial", editado.Value.Nombre);
        Assert.Equal("editor-fixture", editado.Value.IdUsuarioActualizacion);
        var igual = await entorno.Repo.ActualizarAsync(id, datos with { Stock = 47 }, "editor-fixture", default);
        Assert.True(igual.IsSuccess);
        Assert.Equal(47, igual.Value.Stock);
    }

    [PostgresFact]
    public async Task ComprobacionBajoBloqueoDetectaDescuentoConcurrenteAntesDelUpdate()
    {
        await using var entorno = await Entorno.CrearAsync();
        var datos = await entorno.DatosAsync("STOCK-CONCURRENCIA", 50);
        var creado = await entorno.Repo.CrearAsync(datos, "creador-fixture", default);
        Assert.True(creado.IsSuccess);
        await using var conexion = await entorno.Source.OpenConnectionAsync();
        await using var transaccion = await conexion.BeginTransactionAsync();
        await using var descuento = new NpgsqlCommand("UPDATE producto SET stock=stock-3 WHERE id=@id RETURNING pg_backend_pid()", conexion, transaccion);
        descuento.Parameters.AddWithValue("id", creado.Value.Id);
        var bloqueador = (int)(await descuento.ExecuteScalarAsync())!;
        using var limite = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var edicion = entorno.Repo.ActualizarAsync(creado.Value.Id, datos, "editor-fixture", limite.Token);
        try
        {
            // Espera el bloqueo observado por PostgreSQL, sin suponer un tiempo de ejecución.
            await entorno.EsperarBloqueoAsync(bloqueador, limite.Token);
            Assert.False(edicion.IsCompleted);
            await transaccion.CommitAsync(limite.Token);
            var resultado = await edicion;
            Assert.Equal("Producto.StockDesactualizado", resultado.Error.Code);
            Assert.Equal(47, (await entorno.Repo.ObtenerAsync(creado.Value.Id, default)).Value.Stock);
        }
        finally
        {
            limite.Cancel();
            try { await edicion; } catch (OperationCanceledException) { }
        }
    }

    [PostgresFact]
    public async Task MensajesProcesadosTieneClaveUnicaYFechaPredeterminada()
    {
        await using var entorno = await Entorno.CrearAsync();
        await using var insertar = entorno.Source.CreateCommand("INSERT INTO mensajes_procesados(mensaje_id) VALUES(@id) RETURNING procesado_en");
        insertar.Parameters.AddWithValue("id", Guid.NewGuid().ToString());
        Assert.IsType<DateTime>(await insertar.ExecuteScalarAsync());
        var duplicado = await Assert.ThrowsAsync<PostgresException>(() => insertar.ExecuteScalarAsync());
        Assert.Equal(PostgresErrorCodes.UniqueViolation, duplicado.SqlState);
        await using var cantidad = entorno.Source.CreateCommand("SELECT count(*) FROM mensajes_procesados");
        Assert.Equal(1L, await cantidad.ExecuteScalarAsync());
    }

    internal sealed class Entorno : IAsyncDisposable
    {
        private readonly NpgsqlDataSource admin;
        private readonly string esquema;
        private readonly string aplicacion;
        private bool esquemaCreado;
        public NpgsqlDataSource Source { get; }
        public ProductosDatabaseInitializer Initializer { get; }
        public PostgresProductoRepository Repo { get; }

        private Entorno(string connection)
        {
            esquema = "productos_stock_test_" + Guid.NewGuid().ToString("N");
            aplicacion = esquema;
            admin = NpgsqlDataSource.Create(connection);
            Source = NpgsqlDataSource.Create(new NpgsqlConnectionStringBuilder(connection) {
                SearchPath = esquema, ApplicationName = aplicacion
            }.ConnectionString);
            Initializer = new ProductosDatabaseInitializer(Source);
            Repo = new PostgresProductoRepository(Source);
        }

        public static async Task<Entorno> CrearAsync(bool inicializar = true)
        {
            var entorno = new Entorno(Environment.GetEnvironmentVariable("PRODUCTOS_TEST_POSTGRES")!);
            try
            {
                await using var crear = entorno.admin.CreateCommand($"CREATE SCHEMA {entorno.esquema}");
                await crear.ExecuteNonQueryAsync();
                entorno.esquemaCreado = true;
                if (inicializar) await entorno.Initializer.InicializarAsync(true);
                return entorno;
            }
            catch { await entorno.DisposeAsync(); throw; }
        }

        public async Task<DatosProducto> DatosAsync(string codigo, int stock)
        {
            var catalogos = await Repo.CatalogosAsync(default);
            Assert.True(catalogos.IsSuccess);
            return ReglasYCasesTests.Datos with { Codigo = codigo, Stock = stock,
                CategoriaId = catalogos.Value.Categorias[0].Id, EmpaqueId = catalogos.Value.Empaques[0].Id };
        }

        public async Task EjecutarRecursoAsync(string nombre)
        {
            var assembly = typeof(ProductosDatabaseInitializer).Assembly;
            var recurso = assembly.GetManifestResourceNames().Single(n => n.EndsWith(nombre, StringComparison.Ordinal));
            await using var stream = assembly.GetManifestResourceStream(recurso)!;
            using var reader = new StreamReader(stream);
            await using var comando = Source.CreateCommand(await reader.ReadToEndAsync());
            await comando.ExecuteNonQueryAsync();
        }

        public async Task EsperarBloqueoAsync(int bloqueador, CancellationToken ct)
        {
            await using var consulta = admin.CreateCommand("""
                SELECT EXISTS(SELECT 1 FROM pg_stat_activity
                    WHERE application_name=@aplicacion AND @bloqueador=ANY(pg_blocking_pids(pid)))
                """);
            consulta.Parameters.AddWithValue("aplicacion", aplicacion);
            consulta.Parameters.AddWithValue("bloqueador", bloqueador);
            while (!(bool)(await consulta.ExecuteScalarAsync(ct))!) await Task.Delay(20, ct);
        }

        public async ValueTask DisposeAsync()
        {
            await Source.DisposeAsync();
            try
            {
                if (esquemaCreado)
                {
                    await using var borrar = admin.CreateCommand($"DROP SCHEMA {esquema} CASCADE");
                    await borrar.ExecuteNonQueryAsync();
                }
            }
            finally { await admin.DisposeAsync(); }
        }
    }
}
