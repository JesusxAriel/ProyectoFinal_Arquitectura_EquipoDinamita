using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Microsoft.Extensions.Logging.Abstractions;
using MySql.Data.MySqlClient;
using PuntoMarket.Ventas.Infrastructure.Persistence.Initialization;
using Xunit;

namespace PuntoMarket.Ventas.Tests.Persistence.Initialization;

public sealed class VentasDatabaseInitializerTests
{
    [Fact]
    public async Task Ejecuta_el_recurso_completo_y_libera_los_recursos_en_cada_inicio()
    {
        var conexiones = new List<ConexionDePrueba>();
        using var cancelacion = new CancellationTokenSource();
        var inicializador = Crear(ct =>
        {
            Assert.Equal(cancelacion.Token, ct);
            var conexion = new ConexionDePrueba();
            conexiones.Add(conexion);
            return Task.FromResult<DbConnection>(conexion);
        });

        await inicializador.StartAsync(cancelacion.Token);
        await inicializador.StartAsync(cancelacion.Token);

        Assert.Equal(2, conexiones.Count);
        var sql = await VentasDatabaseInitializer.LeerScriptAsync(default);
        Assert.All(conexiones, conexion =>
        {
            Assert.Equal(sql, conexion.Comando.CommandText);
            Assert.Equal(cancelacion.Token, conexion.Comando.TokenRecibido);
            Assert.Equal(1, conexion.Comando.Ejecuciones);
            Assert.True(conexion.Liberada);
            Assert.True(conexion.Comando.Liberado);
        });
    }

    [Theory]
    [InlineData(1040)]
    [InlineData(1042)]
    [InlineData(1203)]
    [InlineData(2002)]
    [InlineData(2003)]
    [InlineData(2006)]
    [InlineData(2013)]
    public async Task Reintenta_una_apertura_transitoria_y_luego_ejecuta_el_script(int numero)
    {
        var intentos = 0;
        var pausas = 0;
        var conexion = new ConexionDePrueba();
        var inicializador = Crear(_ => ++intentos == 1
            ? Task.FromException<DbConnection>(ErrorMySql(numero))
            : Task.FromResult<DbConnection>(conexion), (duracion, _) =>
            {
                Assert.Equal(TimeSpan.FromSeconds(3), duracion);
                pausas++;
                return Task.CompletedTask;
            });

        await inicializador.StartAsync(default);

        Assert.Equal(2, intentos);
        Assert.Equal(1, pausas);
        Assert.Equal(1, conexion.Comando.Ejecuciones);
    }

    [Fact]
    public async Task Agota_cinco_intentos_y_propaga_el_error_original()
    {
        var intentos = 0;
        var pausas = 0;
        var error = new TimeoutException("Tiempo de conexión agotado.");
        var inicializador = Crear(_ =>
        {
            intentos++;
            return Task.FromException<DbConnection>(error);
        }, (_, _) => { pausas++; return Task.CompletedTask; });

        Assert.Same(error, await Assert.ThrowsAsync<TimeoutException>(() => inicializador.StartAsync(default)));
        Assert.Equal(5, intentos);
        Assert.Equal(4, pausas);
    }

    [Theory]
    [InlineData(1045)]
    [InlineData(1049)]
    [InlineData(1142)]
    [InlineData(1064)]
    public async Task No_reintenta_errores_permanentes(int numero)
    {
        var intentos = 0;
        var error = ErrorMySql(numero);
        var inicializador = Crear(_ =>
        {
            intentos++;
            return Task.FromException<DbConnection>(error);
        });

        Assert.Same(error, await Assert.ThrowsAsync<MySqlException>(() => inicializador.StartAsync(default)));
        Assert.Equal(1, intentos);
    }

    [Fact]
    public async Task Propaga_el_error_del_script_sin_reintentar_y_libera_recursos()
    {
        var error = new TimeoutException("Tiempo de ejecución agotado.");
        var conexion = new ConexionDePrueba();
        conexion.Comando.Error = error;
        var aperturas = 0;
        var inicializador = Crear(_ =>
        {
            aperturas++;
            return Task.FromResult<DbConnection>(conexion);
        });

        Assert.Same(error, await Assert.ThrowsAsync<TimeoutException>(() => inicializador.StartAsync(default)));
        Assert.Equal(1, aperturas);
        Assert.Equal(1, conexion.Comando.Ejecuciones);
        Assert.True(conexion.Liberada);
        Assert.True(conexion.Comando.Liberado);
    }

    [Fact]
    public async Task Cancelacion_previa_impide_abrir_la_conexion()
    {
        using var cancelacion = new CancellationTokenSource();
        cancelacion.Cancel();
        var inicializador = Crear(_ => throw new Xunit.Sdk.XunitException("No debe abrir una conexión."));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => inicializador.StartAsync(cancelacion.Token));
    }

    [Fact]
    public async Task Cancelacion_durante_la_espera_impide_otro_intento()
    {
        using var cancelacion = new CancellationTokenSource();
        var intentos = 0;
        var inicializador = Crear(_ =>
        {
            intentos++;
            return Task.FromException<DbConnection>(new TimeoutException());
        }, (duracion, ct) =>
        {
            Assert.Equal(cancelacion.Token, ct);
            cancelacion.Cancel();
            return Task.Delay(duracion, ct);
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => inicializador.StartAsync(cancelacion.Token));
        Assert.Equal(1, intentos);
    }

    [Fact]
    public async Task Cancelacion_del_comando_se_propaga_y_libera_recursos()
    {
        using var cancelacion = new CancellationTokenSource();
        var conexion = new ConexionDePrueba();
        conexion.Comando.AlEjecutar = cancelacion.Cancel;
        var inicializador = Crear(_ => Task.FromResult<DbConnection>(conexion));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => inicializador.StartAsync(cancelacion.Token));
        Assert.True(conexion.Liberada);
        Assert.True(conexion.Comando.Liberado);
    }

    private static VentasDatabaseInitializer Crear(Func<CancellationToken, Task<DbConnection>> abrir,
        Func<TimeSpan, CancellationToken, Task>? esperar = null) =>
        new(abrir, esperar ?? ((_, _) => throw new Xunit.Sdk.XunitException("No debe reintentar.")),
            NullLogger<VentasDatabaseInitializer>.Instance);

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
        public override string ServerVersion => "8.0";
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
        public bool Liberado { get; private set; }
        public int Ejecuciones { get; private set; }
        public CancellationToken TokenRecibido { get; private set; }
        public Exception? Error { get; set; }
        public Action? AlEjecutar { get; set; }
        [AllowNull] public override string CommandText { get; set; } = "";
        public override int CommandTimeout { get; set; }
        public override CommandType CommandType { get; set; }
        public override bool DesignTimeVisible { get; set; }
        public override UpdateRowSource UpdatedRowSource { get; set; }
        protected override DbConnection? DbConnection { get; set; }
        protected override DbTransaction? DbTransaction { get; set; }
        protected override DbParameterCollection DbParameterCollection => throw new NotSupportedException();
        public override Task<int> ExecuteNonQueryAsync(CancellationToken cancellationToken)
        {
            Ejecuciones++;
            TokenRecibido = cancellationToken;
            AlEjecutar?.Invoke();
            cancellationToken.ThrowIfCancellationRequested();
            return Error is null ? Task.FromResult(0) : Task.FromException<int>(Error);
        }
        public override ValueTask DisposeAsync() { Liberado = true; return ValueTask.CompletedTask; }
        public override void Cancel() => throw new NotSupportedException();
        public override int ExecuteNonQuery() => throw new NotSupportedException();
        public override object? ExecuteScalar() => throw new NotSupportedException();
        public override void Prepare() => throw new NotSupportedException();
        protected override DbParameter CreateDbParameter() => throw new NotSupportedException();
        protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior) => throw new NotSupportedException();
    }
}
