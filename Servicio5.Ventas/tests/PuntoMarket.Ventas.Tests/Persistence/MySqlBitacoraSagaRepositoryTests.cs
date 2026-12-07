using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MySql.Data.MySqlClient;
using PuntoMarket.Ventas.Application.Ports;
using PuntoMarket.Ventas.Infrastructure;
using PuntoMarket.Ventas.Infrastructure.Persistence;
using Xunit;

namespace PuntoMarket.Ventas.Tests.Persistence;

public sealed class MySqlBitacoraSagaRepositoryTests
{
    [Fact]
    public async Task Implementa_el_puerto_y_parametriza_todos_los_datos_sin_sustituir_el_usuario()
    {
        var conexion = new ConexionDePrueba();
        using var cancelacion = new CancellationTokenSource();
        IBitacoraSagaRepository repositorio = new MySqlBitacoraSagaRepository(ct =>
        {
            Assert.Equal(cancelacion.Token, ct);
            return Task.FromResult<DbConnection>(conexion);
        });
        const string usuario = "caja.o'hara";
        const string detalle = "Detalle ñ '); SELECT 1; --";

        await repositorio.RegistrarAsync(12, "Paso recibido", "Estado recibido", usuario, detalle, cancelacion.Token);

        var comando = conexion.Comando;
        Assert.Contains("INSERT INTO BitacoraSaga (idVenta, paso, estado, usuario, detalle)", comando.SqlEjecutado);
        Assert.Contains("VALUES (@idVenta, @paso, @estado, @usuario, @detalle)", comando.SqlEjecutado);
        Assert.DoesNotContain("fecha", comando.SqlEjecutado, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(usuario, comando.SqlEjecutado);
        Assert.DoesNotContain(detalle, comando.SqlEjecutado);
        Assert.Equal(new[] { "@idVenta", "@paso", "@estado", "@usuario", "@detalle" }, comando.Parametros.Select(p => p.Nombre));
        Assert.Equal(new object[] { 12, "Paso recibido", "Estado recibido", usuario, detalle }, comando.Parametros.Select(p => p.Valor));
        Assert.Equal(MySqlDbType.Int32, comando.Parametros[0].Tipo);
        Assert.All(comando.Parametros.Skip(1), parametro => Assert.Equal(MySqlDbType.VarChar, parametro.Tipo));
        Assert.Equal(cancelacion.Token, comando.TokenRecibido);
        Assert.Equal(1, comando.Ejecuciones);
        VerificarLiberacion(conexion);
    }

    [Fact]
    public async Task Detalle_nulo_se_envia_como_DBNull()
    {
        var conexion = new ConexionDePrueba();

        await Crear(conexion).RegistrarAsync(1, "Paso", "Estado", "caja.prueba", null, default);

        Assert.Same(DBNull.Value, Assert.Single(conexion.Comando.Parametros, p => p.Nombre == "@detalle").Valor);
        VerificarLiberacion(conexion);
    }

    [Fact]
    public void DI_registra_el_puerto_como_scoped_y_conserva_la_fabrica_singleton()
    {
        var servicios = new ServiceCollection();
        servicios.AddVentasInfrastructure(new ConfigurationBuilder().Build());
        servicios.AddVentasInfrastructure(new ConfigurationBuilder().Build());
        Assert.Equal(ServiceLifetime.Scoped,
            Assert.Single(servicios, s => s.ServiceType == typeof(IBitacoraSagaRepository)).Lifetime);
        using var proveedor = servicios.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        using var primero = proveedor.CreateScope();
        using var segundo = proveedor.CreateScope();
        var repositorio = primero.ServiceProvider.GetRequiredService<IBitacoraSagaRepository>();

        Assert.IsType<MySqlBitacoraSagaRepository>(repositorio);
        Assert.Same(repositorio, primero.ServiceProvider.GetRequiredService<IBitacoraSagaRepository>());
        Assert.NotSame(repositorio, segundo.ServiceProvider.GetRequiredService<IBitacoraSagaRepository>());
        Assert.Same(primero.ServiceProvider.GetRequiredService<ConexionMySql>(), segundo.ServiceProvider.GetRequiredService<ConexionMySql>());
    }

    [Fact]
    public async Task Cancelacion_previa_impide_abrir_la_conexion()
    {
        using var cancelacion = new CancellationTokenSource();
        cancelacion.Cancel();
        var repositorio = new MySqlBitacoraSagaRepository(_ => throw new Xunit.Sdk.XunitException("No debe abrir una conexión."));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => repositorio.RegistrarAsync(1, "Paso", "Estado", "caja", null, cancelacion.Token));
    }

    [Fact]
    public async Task Cancelacion_despues_de_abrir_libera_recursos_sin_insertar()
    {
        using var cancelacion = new CancellationTokenSource();
        var conexion = new ConexionDePrueba();
        var repositorio = new MySqlBitacoraSagaRepository(_ =>
        {
            cancelacion.Cancel();
            return Task.FromResult<DbConnection>(conexion);
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => repositorio.RegistrarAsync(1, "Paso", "Estado", "caja", null, cancelacion.Token));

        Assert.Equal(0, conexion.Comando.Ejecuciones);
        VerificarLiberacion(conexion);
    }

    [Fact]
    public async Task Cancelacion_durante_el_comando_se_propaga_y_libera_recursos()
    {
        using var cancelacion = new CancellationTokenSource();
        var conexion = new ConexionDePrueba();
        conexion.Comando.AlEjecutar = cancelacion.Cancel;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Crear(conexion).RegistrarAsync(1, "Paso", "Estado", "caja", null, cancelacion.Token));

        Assert.Equal(1, conexion.Comando.Ejecuciones);
        VerificarLiberacion(conexion);
    }

    [Fact]
    public async Task Error_de_apertura_se_propaga_sin_reintentar()
    {
        var error = new IOException("Error de conexión simulado.");
        var intentos = 0;
        var repositorio = new MySqlBitacoraSagaRepository(_ => { intentos++; return Task.FromException<DbConnection>(error); });

        Assert.Same(error, await Assert.ThrowsAsync<IOException>(() => repositorio.RegistrarAsync(1, "Paso", "Estado", "caja", null, default)));
        Assert.Equal(1, intentos);
    }

    [Fact]
    public async Task Error_de_insercion_se_propaga_sin_reintentar_y_libera_recursos()
    {
        var error = new IOException("Error de persistencia simulado.");
        var conexion = new ConexionDePrueba();
        conexion.Comando.Error = error;

        Assert.Same(error, await Assert.ThrowsAsync<IOException>(() => Crear(conexion).RegistrarAsync(1, "Paso", "Estado", "caja", null, default)));
        Assert.Equal(1, conexion.Comando.Ejecuciones);
        VerificarLiberacion(conexion);
    }

    private static MySqlBitacoraSagaRepository Crear(ConexionDePrueba conexion) =>
        new(_ => Task.FromResult<DbConnection>(conexion));

    private static void VerificarLiberacion(ConexionDePrueba conexion)
    {
        Assert.True(conexion.Liberada);
        Assert.True(conexion.Comando.Liberado);
    }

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
        public int Ejecuciones { get; private set; }
        public CancellationToken TokenRecibido { get; private set; }
        public string SqlEjecutado { get; private set; } = "";
        public (string Nombre, MySqlDbType Tipo, object Valor)[] Parametros { get; private set; } = [];
        public Exception? Error { get; set; }
        public Action? AlEjecutar { get; set; }
        [AllowNull] public override string CommandText { get; set; } = "";
        public override int CommandTimeout { get; set; }
        public override CommandType CommandType { get; set; }
        public override bool DesignTimeVisible { get; set; }
        public override UpdateRowSource UpdatedRowSource { get; set; }
        protected override DbConnection? DbConnection { get; set; }
        protected override DbTransaction? DbTransaction { get; set; }
        protected override DbParameterCollection DbParameterCollection => datos.Parameters;
        public override Task<int> ExecuteNonQueryAsync(CancellationToken cancellationToken)
        {
            Ejecuciones++;
            TokenRecibido = cancellationToken;
            SqlEjecutado = CommandText;
            Parametros = datos.Parameters.Cast<MySqlParameter>().Select(p => (p.ParameterName, p.MySqlDbType, p.Value)).ToArray();
            AlEjecutar?.Invoke();
            cancellationToken.ThrowIfCancellationRequested();
            return Error is null ? Task.FromResult(1) : Task.FromException<int>(Error);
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
