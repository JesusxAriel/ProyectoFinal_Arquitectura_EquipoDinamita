using System.Net.Sockets;
using System.Reflection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using PuntoMarket.Productos.Adapters.In.Messaging;
using RabbitMQ.Client;
using RabbitMQ.Client.Exceptions;
using Xunit;

namespace PuntoMarket.Productos.Tests.Messaging;

public sealed class ConexionRabbitMqTests
{
    [Fact]
    public void Abre_una_sola_conexion_y_entrega_canales_independientes_con_el_exchange_contractual()
    {
        var broker = new BrokerSimulado();
        using var conexion = Crear(broker.Abrir);
        Assert.Equal(0, broker.Aperturas);

        using var primero = conexion.CrearCanal();
        using var segundo = conexion.CrearCanal();

        Assert.Equal(1, broker.Aperturas);
        Assert.NotSame(primero, segundo);
        Assert.Equal(2, broker.Canales.Count);
        Assert.All(broker.Canales, canal =>
        {
            var declaracion = Assert.Single(canal.Declaraciones);
            Assert.Equal("saga.exchange", declaracion[0]);
            Assert.Equal(ExchangeType.Topic, declaracion[1]);
            Assert.Equal(true, declaracion[2]);
            Assert.Equal(false, declaracion[3]);
            Assert.Null(declaracion[4]);
        });
        Assert.Equal(0, broker.Liberaciones);
    }

    [Theory]
    [InlineData("broker")]
    [InlineData("socket")]
    [InlineData("timeout")]
    [InlineData("io")]
    public void Reintenta_fallos_de_conexion_y_conserva_la_conexion_exitosa(string tipo)
    {
        Exception error = tipo switch
        {
            "broker" => new BrokerUnreachableException(new IOException("Fallo simulado.")),
            "socket" => new SocketException((int)SocketError.ConnectionRefused),
            "timeout" => new TimeoutException(),
            _ => new IOException()
        };
        var intentos = 0;
        var pausas = 0;
        var broker = new BrokerSimulado();
        using var conexion = Crear(() => ++intentos < 3 ? throw error : broker.Abrir(), (duracion, _) =>
        {
            Assert.Equal(TimeSpan.FromSeconds(2), duracion);
            pausas++;
        });

        using var canal = conexion.CrearCanal();

        Assert.Equal(3, intentos);
        Assert.Equal(2, pausas);
        Assert.Equal(1, broker.Aperturas);
    }

    [Fact]
    public void Agota_tres_intentos_y_propaga_el_error_original()
    {
        var error = new BrokerUnreachableException(new IOException("Fallo simulado."));
        var intentos = 0;
        var pausas = 0;
        using var conexion = Crear(() => { intentos++; throw error; }, (_, _) => pausas++);

        Assert.Same(error, Assert.Throws<BrokerUnreachableException>(() => conexion.CrearCanal()));
        Assert.Equal(3, intentos);
        Assert.Equal(2, pausas);
    }

    [Fact]
    public void No_reintenta_errores_ajenos_a_la_conexion()
    {
        var error = new InvalidOperationException("Configuración simulada inválida.");
        var intentos = 0;
        using var conexion = Crear(() => { intentos++; throw error; });

        Assert.Same(error, Assert.Throws<InvalidOperationException>(() => conexion.CrearCanal()));
        Assert.Equal(1, intentos);
    }

    [Fact]
    public void Fallo_al_declarar_el_exchange_libera_el_canal_y_no_reintenta_el_comando()
    {
        var error = new IOException("No se pudo declarar el exchange simulado.");
        var broker = new BrokerSimulado { ErrorDeclaracion = error };
        using var conexion = Crear(broker.Abrir);

        Assert.Same(error, Assert.Throws<IOException>(() => conexion.CrearCanal()));
        var canal = Assert.Single(broker.Canales);
        Assert.Equal(1, canal.Liberaciones);
        Assert.Single(canal.Declaraciones);
        Assert.Equal(1, broker.Aperturas);
    }

    [Fact]
    public void Conexion_cerrada_se_libera_y_se_reabre_para_el_siguiente_canal()
    {
        var primera = new BrokerSimulado();
        var segunda = new BrokerSimulado();
        var intentos = 0;
        using var conexion = Crear(() => ++intentos == 1 ? primera.Abrir() : segunda.Abrir());
        using var primero = conexion.CrearCanal();
        primera.Abierta = false;

        using var segundo = conexion.CrearCanal();

        Assert.Equal(2, intentos);
        Assert.Equal(1, primera.Liberaciones);
        Assert.Equal(1, segunda.Aperturas);
    }

    [Fact]
    public void Dispose_es_idempotente_y_no_permite_crear_mas_canales()
    {
        var broker = new BrokerSimulado();
        var conexion = Crear(broker.Abrir);
        using var canal = conexion.CrearCanal();

        conexion.Dispose();
        conexion.Dispose();

        Assert.Equal(1, broker.Liberaciones);
        Assert.Equal(1, broker.Abortos);
        Assert.Throws<ObjectDisposedException>(() => conexion.CrearCanal());
        Assert.Equal(1, broker.Aperturas);
    }

    [Fact]
    public void Dispose_sin_uso_no_abre_una_conexion()
    {
        var broker = new BrokerSimulado();
        var conexion = Crear(broker.Abrir);
        conexion.Dispose();

        Assert.Equal(0, broker.Aperturas);
        Assert.Throws<ObjectDisposedException>(() => conexion.CrearCanal());
    }

    [Fact]
    public async Task Solicitudes_concurrentes_comparten_conexion_y_obtienen_canales_distintos()
    {
        var broker = new BrokerSimulado();
        using var conexion = Crear(broker.Abrir);

        var canales = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => Task.Run(() => conexion.CrearCanal())));
        try
        {
            Assert.Equal(1, broker.Aperturas);
            Assert.Equal(20, canales.Distinct().Count());
            Assert.Equal(20, broker.Canales.Count);
        }
        finally
        {
            foreach (var canal in canales) canal.Dispose();
        }
        Assert.All(broker.Canales, canal => Assert.Equal(1, canal.Liberaciones));
    }

    [Fact]
    public async Task Dispose_concurrente_espera_la_creacion_del_canal_y_libera_una_sola_vez()
    {
        var broker = new BrokerSimulado();
        using var iniciada = new ManualResetEventSlim();
        using var continuar = new ManualResetEventSlim();
        using var conexion = Crear(() =>
        {
            iniciada.Set();
            if (!continuar.Wait(TimeSpan.FromSeconds(5))) throw new TimeoutException("La prueba no liberó la apertura.");
            return broker.Abrir();
        });
        var crearCanal = Task.Run(() => conexion.CrearCanal());
        try
        {
            Assert.True(iniciada.Wait(TimeSpan.FromSeconds(5)));
            var liberar = Task.Run(conexion.Dispose);
            continuar.Set();
            using var canal = await crearCanal;
            await liberar;
            Assert.Equal(1, broker.Aperturas);
            Assert.Equal(1, broker.Liberaciones);
            Assert.Throws<ObjectDisposedException>(() => conexion.CrearCanal());
        }
        finally
        {
            continuar.Set();
        }
    }

    [Fact]
    public void Cancelacion_previa_no_abre_conexiones()
    {
        var broker = new BrokerSimulado();
        using var cancelacion = new CancellationTokenSource();
        cancelacion.Cancel();
        using var conexion = Crear(broker.Abrir);

        Assert.ThrowsAny<OperationCanceledException>(() => conexion.CrearCanal(cancelacion.Token));
        Assert.Equal(0, broker.Aperturas);
    }

    [Fact]
    public void Cancelacion_en_la_pausa_impide_otro_intento()
    {
        using var cancelacion = new CancellationTokenSource();
        var intentos = 0;
        using var conexion = Crear(() => { intentos++; throw new TimeoutException(); }, (_, ct) =>
        {
            Assert.Equal(cancelacion.Token, ct);
            cancelacion.Cancel();
            ct.ThrowIfCancellationRequested();
        });

        Assert.ThrowsAny<OperationCanceledException>(() => conexion.CrearCanal(cancelacion.Token));
        Assert.Equal(1, intentos);
    }

    [Fact]
    public void Cancelacion_al_abrir_no_crea_canales_y_Dispose_libera_la_conexion()
    {
        using var cancelacion = new CancellationTokenSource();
        var broker = new BrokerSimulado();
        using var conexion = Crear(() =>
        {
            var abierta = broker.Abrir();
            cancelacion.Cancel();
            return abierta;
        });

        Assert.ThrowsAny<OperationCanceledException>(() => conexion.CrearCanal(cancelacion.Token));
        Assert.Empty(broker.Canales);

        conexion.Dispose();

        Assert.Equal(1, broker.Abortos);
        Assert.Equal(1, broker.Liberaciones);
    }

    [Fact]
    public void Dispose_libera_la_conexion_incluso_si_Abort_falla()
    {
        var error = new IOException("Fallo simulado de cierre.");
        var broker = new BrokerSimulado { ErrorAborto = error };
        using var conexion = Crear(broker.Abrir);
        using var canal = conexion.CrearCanal();

        Assert.Same(error, Assert.Throws<IOException>(conexion.Dispose));
        conexion.Dispose();

        Assert.Equal(1, broker.Liberaciones);
        Assert.Equal(1, broker.Abortos);
        Assert.Throws<ObjectDisposedException>(() => conexion.CrearCanal());
    }

    [Fact]
    public void Reintentos_no_registran_credenciales_ni_detalles_de_la_excepcion()
    {
        const string clave = "secreto-simulado-no-registrar";
        var logger = new RegistroPrueba();
        var error = new IOException($"Detalle interno: {clave} usuario-simulado");
        using var conexion = new ConexionRabbitMq(new RabbitMqOpciones(RabbitMqOpcionesTests.Configuracion("Password", clave)),
            () => throw error, (_, _) => { }, logger);

        Assert.Same(error, Assert.Throws<IOException>(() => conexion.CrearCanal()));

        Assert.Equal(2, logger.Mensajes.Count);
        Assert.All(logger.Mensajes, mensaje =>
        {
            Assert.Contains("RabbitMQ", mensaje);
            Assert.DoesNotContain(clave, mensaje);
            Assert.DoesNotContain("usuario-simulado", mensaje);
            Assert.DoesNotContain("Detalle interno", mensaje);
        });
        Assert.All(logger.Excepciones, excepcion => Assert.Null(excepcion));
    }

    private sealed class RegistroPrueba : ILogger<ConexionRabbitMq>
    {
        public List<string> Mensajes { get; } = [];
        public List<Exception?> Excepciones { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            Mensajes.Add(formatter(state, exception));
            Excepciones.Add(exception);
        }
    }

    private static ConexionRabbitMq Crear(Func<IConnection> abrir, Action<TimeSpan, CancellationToken>? esperar = null) =>
        new(new RabbitMqOpciones(RabbitMqOpcionesTests.Configuracion()), abrir,
            esperar ?? ((_, _) => throw new Xunit.Sdk.XunitException("No debe reintentar.")),
            NullLogger<ConexionRabbitMq>.Instance);

    private sealed class BrokerSimulado
    {
        public int Aperturas { get; private set; }
        public int Liberaciones { get; private set; }
        public int Abortos { get; private set; }
        public bool Abierta { get; set; } = true;
        public Exception? ErrorDeclaracion { get; init; }
        public Exception? ErrorAborto { get; init; }
        public List<CanalSimulado> Canales { get; } = [];

        public IConnection Abrir()
        {
            Aperturas++;
            return InterfazSimulada.Crear<IConnection>((metodo, argumentos) =>
            {
                switch (metodo.Name)
                {
                    case "get_IsOpen": return Abierta;
                    case "CreateModel":
                        var canal = new CanalSimulado(ErrorDeclaracion);
                        Canales.Add(canal);
                        return canal.Modelo;
                    case "Abort":
                        Assert.Equal(TimeSpan.FromSeconds(5), Assert.Single(argumentos!));
                        Abortos++;
                        Abierta = false;
                        if (ErrorAborto is not null) throw ErrorAborto;
                        return null;
                    case "Dispose": Liberaciones++; Abierta = false; return null;
                    default: throw new NotSupportedException(metodo.Name);
                }
            });
        }
    }

    private sealed class CanalSimulado
    {
        public IModel Modelo { get; }
        public int Liberaciones { get; private set; }
        public List<object?[]> Declaraciones { get; } = [];

        public CanalSimulado(Exception? error)
        {
            Modelo = InterfazSimulada.Crear<IModel>((metodo, argumentos) =>
            {
                if (metodo.Name == "Dispose") { Liberaciones++; return null; }
                if (metodo.Name != "ExchangeDeclare") throw new NotSupportedException(metodo.Name);
                Declaraciones.Add(argumentos!);
                if (error is not null) throw error;
                return null;
            });
        }
    }

    public class InterfazSimulada : DispatchProxy
    {
        private Func<MethodInfo, object?[]?, object?> ejecutar = null!;

        public static T Crear<T>(Func<MethodInfo, object?[]?, object?> ejecutar) where T : class
        {
            var interfaz = Create<T, InterfazSimulada>();
            ((InterfazSimulada)(object)interfaz).ejecutar = ejecutar;
            return interfaz;
        }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => ejecutar(targetMethod!, args);
    }
}
