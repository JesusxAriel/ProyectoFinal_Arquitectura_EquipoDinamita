using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using MySql.Data.MySqlClient;
using PuntoMarket.Ventas.Application.Ports;
using PuntoMarket.Ventas.Infrastructure;
using PuntoMarket.Ventas.Infrastructure.Persistence;
using PuntoMarket.Ventas.Infrastructure.Persistence.Initialization;
using Xunit;

namespace PuntoMarket.Ventas.Tests.Persistence;

public sealed class MySqlMensajesProcesadosRepositoryTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Consulta_mediante_el_puerto_con_parametros_y_devuelve_si_existe(bool existe)
    {
        using var cancelacion = new CancellationTokenSource();
        var conexion = new ConexionDePrueba();
        conexion.Comando.Resultado = existe ? 1L : null;
        IMensajesProcesadosRepository repositorio = Crear(conexion, cancelacion.Token);
        const string mensajeId = "original-' OR 1=1 --";

        Assert.Equal(existe, await repositorio.YaProcesadoAsync(mensajeId, cancelacion.Token));

        Assert.Equal("SELECT 1 FROM ProcessedMessages WHERE messageId = @messageId LIMIT 1", conexion.Comando.SqlEjecutado);
        Assert.Equal(1, conexion.Comando.Consultas);
        Assert.Equal(0, conexion.Comando.Inserciones);
        VerificarParametroYRecursos(conexion, mensajeId, cancelacion.Token);
    }

    [Fact]
    public async Task Resultado_DBNull_no_indica_que_el_mensaje_exista()
    {
        var conexion = new ConexionDePrueba();
        conexion.Comando.Resultado = DBNull.Value;

        Assert.False(await Crear(conexion).YaProcesadoAsync("original", default));
        VerificarLiberacion(conexion);
    }

    [Fact]
    public async Task Marca_con_el_identificador_original_y_fecha_UTC_generada_por_MySQL()
    {
        using var cancelacion = new CancellationTokenSource();
        var conexion = new ConexionDePrueba();
        const string mensajeId = "original-ñ-'1";
        IMensajesProcesadosRepository repositorio = Crear(conexion, cancelacion.Token);

        await repositorio.MarcarAsync(mensajeId, cancelacion.Token);

        Assert.Contains("INSERT INTO ProcessedMessages (messageId, processedAt)", conexion.Comando.SqlEjecutado);
        Assert.Contains("VALUES (@messageId, UTC_TIMESTAMP())", conexion.Comando.SqlEjecutado);
        Assert.Equal(1, conexion.Comando.Inserciones);
        Assert.Equal(0, conexion.Comando.Consultas);
        VerificarParametroYRecursos(conexion, mensajeId, cancelacion.Token);
    }

    [Fact]
    public async Task Clave_duplicada_se_acepta_sin_actualizar_fecha_ni_reintentar()
    {
        var conexion = new ConexionDePrueba();
        conexion.Comando.Error = ErrorMySql(1062);

        await Crear(conexion).MarcarAsync("original", default);

        Assert.Equal(1, conexion.Comando.Inserciones);
        Assert.Equal(0, conexion.Comando.Consultas);
        Assert.DoesNotContain("UPDATE", conexion.Comando.SqlEjecutado, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("IGNORE", conexion.Comando.SqlEjecutado, StringComparison.OrdinalIgnoreCase);
        VerificarLiberacion(conexion);
    }

    [Theory]
    [InlineData(1045)]
    [InlineData(1142)]
    [InlineData(1146)]
    [InlineData(1406)]
    [InlineData(1048)]
    public async Task Errores_distintos_de_duplicados_se_propagan_sin_reintentar(int numero)
    {
        var error = ErrorMySql(numero);
        var conexion = new ConexionDePrueba();
        conexion.Comando.Error = error;

        Assert.Same(error, await Assert.ThrowsAsync<MySqlException>(() => Crear(conexion).MarcarAsync("original", default)));
        Assert.Equal(1, conexion.Comando.Inserciones);
        VerificarLiberacion(conexion);
    }

    [Fact]
    public async Task Errores_en_la_consulta_no_se_ocultan_aunque_su_codigo_sea_1062()
    {
        var conexion = new ConexionDePrueba();
        var error = ErrorMySql(1062);
        conexion.Comando.Error = error;

        Assert.Same(error, await Assert.ThrowsAsync<MySqlException>(() => Crear(conexion).YaProcesadoAsync("original", default)));
        Assert.Equal(1, conexion.Comando.Consultas);
        VerificarLiberacion(conexion);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Errores_de_apertura_se_propagan_sin_reintentar(bool consultar)
    {
        var intentos = 0;
        var error = new IOException("Error de conexión simulado.");
        var repositorio = new MySqlMensajesProcesadosRepository(_ => { intentos++; return Task.FromException<DbConnection>(error); });

        Assert.Same(error, await Assert.ThrowsAsync<IOException>(() => Ejecutar(repositorio, consultar, default)));
        Assert.Equal(1, intentos);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Cancelacion_previa_no_abre_la_conexion(bool consultar)
    {
        using var cancelacion = new CancellationTokenSource();
        cancelacion.Cancel();
        var repositorio = new MySqlMensajesProcesadosRepository(_ => throw new Xunit.Sdk.XunitException("No debe abrir una conexión."));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Ejecutar(repositorio, consultar, cancelacion.Token));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Cancelacion_despues_de_abrir_libera_recursos_sin_ejecutar_SQL(bool consultar)
    {
        using var cancelacion = new CancellationTokenSource();
        var conexion = new ConexionDePrueba();
        var repositorio = new MySqlMensajesProcesadosRepository(_ =>
        {
            cancelacion.Cancel();
            return Task.FromResult<DbConnection>(conexion);
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Ejecutar(repositorio, consultar, cancelacion.Token));
        Assert.Equal(0, conexion.Comando.Consultas + conexion.Comando.Inserciones);
        VerificarLiberacion(conexion);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Cancelacion_durante_la_operacion_se_propaga_y_libera_recursos(bool consultar)
    {
        using var cancelacion = new CancellationTokenSource();
        var conexion = new ConexionDePrueba();
        conexion.Comando.AlEjecutar = cancelacion.Cancel;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Ejecutar(Crear(conexion, cancelacion.Token), consultar, cancelacion.Token));
        Assert.Equal(1, conexion.Comando.Consultas + conexion.Comando.Inserciones);
        VerificarLiberacion(conexion);
    }

    [Fact]
    public void DI_registra_scoped_sin_duplicados_y_conserva_los_registros_anteriores()
    {
        var servicios = new ServiceCollection();
        var configuracion = new ConfigurationBuilder().Build();
        servicios.AddVentasInfrastructure(configuracion);
        servicios.AddVentasInfrastructure(configuracion);
        Assert.Equal(ServiceLifetime.Scoped,
            Assert.Single(servicios, s => s.ServiceType == typeof(IMensajesProcesadosRepository)).Lifetime);
        using var proveedor = servicios.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        using var primero = proveedor.CreateScope();
        using var segundo = proveedor.CreateScope();
        var repositorio = primero.ServiceProvider.GetRequiredService<IMensajesProcesadosRepository>();
        Assert.IsType<MySqlMensajesProcesadosRepository>(repositorio);
        Assert.Same(repositorio, primero.ServiceProvider.GetRequiredService<IMensajesProcesadosRepository>());
        Assert.NotSame(repositorio, segundo.ServiceProvider.GetRequiredService<IMensajesProcesadosRepository>());
        Assert.IsType<MySqlBitacoraSagaRepository>(primero.ServiceProvider.GetRequiredService<IBitacoraSagaRepository>());
        Assert.IsType<VentasDatabaseInitializer>(Assert.Single(proveedor.GetServices<IHostedService>()));
        Assert.Same(primero.ServiceProvider.GetRequiredService<ConexionMySql>(), segundo.ServiceProvider.GetRequiredService<ConexionMySql>());
    }

    private static Task Ejecutar(IMensajesProcesadosRepository repositorio, bool consultar, CancellationToken ct) =>
        consultar ? repositorio.YaProcesadoAsync("original", ct) : repositorio.MarcarAsync("original", ct);

    private static MySqlMensajesProcesadosRepository Crear(ConexionDePrueba conexion, CancellationToken ctEsperado = default) =>
        new(ct =>
        {
            Assert.Equal(ctEsperado, ct);
            return Task.FromResult<DbConnection>(conexion);
        });

    private static void VerificarParametroYRecursos(ConexionDePrueba conexion, string mensajeId, CancellationToken ct)
    {
        var parametro = Assert.Single(conexion.Comando.Parametros);
        Assert.Equal("@messageId", parametro.Nombre);
        Assert.Equal(MySqlDbType.VarChar, parametro.Tipo);
        Assert.Equal(mensajeId, parametro.Valor);
        Assert.DoesNotContain(mensajeId, conexion.Comando.SqlEjecutado);
        Assert.Equal(ct, conexion.Comando.TokenRecibido);
        VerificarLiberacion(conexion);
    }

    private static void VerificarLiberacion(ConexionDePrueba conexion)
    {
        Assert.True(conexion.Liberada);
        Assert.True(conexion.Comando.Liberado);
    }

    // MySql.Data no expone constructores públicos para sus excepciones.
    private static MySqlException ErrorMySql(int numero) => (MySqlException)Activator.CreateInstance(
        typeof(MySqlException), BindingFlags.Instance | BindingFlags.NonPublic, null,
        ["Error de MySQL simulado.", numero], null)!;

    private sealed class ConexionDePrueba : DbConnection
    {
        public ComandoDePrueba Comando { get; } = new();
        public bool Liberada { get; private set; }
        [AllowNull] public override string ConnectionString { get; set; } = "";
        public override string Database => "ventas_pruebas";
        public override string DataSource => "simulado";
        public override string ServerVersion => "8.4";
        public override ConnectionState State => ConnectionState.Open;
        public override void ChangeDatabase(string databaseName) => throw new NotSupportedException();
        public override void Close() => throw new NotSupportedException();
        public override void Open() => throw new NotSupportedException();
        protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel) => throw new NotSupportedException();
        protected override DbCommand CreateDbCommand() => Comando;
        public override ValueTask DisposeAsync() { Liberada = true; return ValueTask.CompletedTask; }
    }

    private sealed class ComandoDePrueba : DbCommand
    {
        private readonly MySqlCommand datos = new();
        public bool Liberado { get; private set; }
        public int Consultas { get; private set; }
        public int Inserciones { get; private set; }
        public object? Resultado { get; set; }
        public Exception? Error { get; set; }
        public Action? AlEjecutar { get; set; }
        public string SqlEjecutado { get; private set; } = "";
        public CancellationToken TokenRecibido { get; private set; }
        public (string Nombre, MySqlDbType Tipo, object Valor)[] Parametros { get; private set; } = [];
        [AllowNull] public override string CommandText { get; set; } = "";
        public override int CommandTimeout { get; set; }
        public override CommandType CommandType { get; set; }
        public override bool DesignTimeVisible { get; set; }
        public override UpdateRowSource UpdatedRowSource { get; set; }
        protected override DbConnection? DbConnection { get; set; }
        protected override DbTransaction? DbTransaction { get; set; }
        protected override DbParameterCollection DbParameterCollection => datos.Parameters;
        private void Ejecutar(CancellationToken ct)
        {
            SqlEjecutado = CommandText;
            TokenRecibido = ct;
            Parametros = datos.Parameters.Cast<MySqlParameter>().Select(p => (p.ParameterName, p.MySqlDbType, p.Value)).ToArray();
            AlEjecutar?.Invoke();
            ct.ThrowIfCancellationRequested();
            if (Error is not null) throw Error;
        }
        public override Task<object?> ExecuteScalarAsync(CancellationToken ct)
        {
            Consultas++;
            Ejecutar(ct);
            return Task.FromResult(Resultado);
        }
        public override Task<int> ExecuteNonQueryAsync(CancellationToken ct)
        {
            Inserciones++;
            Ejecutar(ct);
            return Task.FromResult(1);
        }
        public override ValueTask DisposeAsync() { Liberado = true; datos.Dispose(); return ValueTask.CompletedTask; }
        public override void Cancel() => throw new NotSupportedException();
        public override int ExecuteNonQuery() => throw new NotSupportedException();
        public override object? ExecuteScalar() => throw new NotSupportedException();
        public override void Prepare() => throw new NotSupportedException();
        protected override DbParameter CreateDbParameter() => throw new NotSupportedException();
        protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior) => throw new NotSupportedException();
    }
}
