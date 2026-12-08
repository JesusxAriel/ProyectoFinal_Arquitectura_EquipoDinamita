using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using PuntoMarket.Ventas.Application.Ports;
using PuntoMarket.Ventas.Infrastructure.Outbox;
using Xunit;

namespace PuntoMarket.Ventas.Tests.Outbox;

public class OutboxTests
{
    [Fact]
    public async Task Decorador_GuardaPayloadCamelCaseYNoPublica()
    {
        var repositorio = new RepositorioOutboxFalso();
        var publicadorReal = new PublicadorFalso();
        var servicios = new ServiceCollection();
        servicios.AddSingleton<IOutboxRepository>(repositorio);
        servicios.AddSingleton<IEventPublisher>(publicadorReal);
        servicios.AddVentasOutbox();
        using var proveedor = servicios.BuildServiceProvider();
        var mensajeId = Guid.NewGuid().ToString();

        await proveedor.GetRequiredService<IEventPublisher>().PublicarAsync(
            "venta.creada", new EventoPrueba(mensajeId, "Arroz"));

        var mensaje = Assert.Single(repositorio.Mensajes);
        Assert.Equal(mensajeId, mensaje.MensajeId);
        Assert.Equal("venta.creada", mensaje.RoutingKey);
        Assert.Contains("\"mensajeId\"", mensaje.Payload);
        Assert.Contains("\"descripcion\"", mensaje.Payload);
        Assert.Equal("PENDIENTE", repositorio.Estado(mensaje.Id));
        Assert.Empty(publicadorReal.Publicados);
    }

    [Fact]
    public async Task Dispatcher_PublicaYMarcaConfirmado()
    {
        var repositorio = await RepositorioConPendienteAsync();
        var publicador = new PublicadorFalso();
        var dispatcher = CrearDispatcher(repositorio, publicador);

        await dispatcher.ProcesarPendientesAsync();

        var publicado = Assert.Single(publicador.Publicados);
        Assert.Equal("venta.creada", publicado.RoutingKey);
        Assert.IsType<JsonElement>(publicado.Evento);
        Assert.Equal(JsonValueKind.Object, ((JsonElement)publicado.Evento).ValueKind);
        Assert.Equal("CONFIRMADO", repositorio.Estado(1));
    }

    [Fact]
    public async Task Dispatcher_QuintoFalloMarcaTerminalYNoReintenta()
    {
        var repositorio = await RepositorioConPendienteAsync();
        var publicador = new PublicadorFalso { FallosRestantes = 5 };
        var dispatcher = CrearDispatcher(repositorio, publicador);

        for (var intento = 0; intento < 5; intento++)
            await dispatcher.ProcesarPendientesAsync();

        Assert.Equal(5, publicador.Intentos);
        Assert.Equal(5, repositorio.Intentos(1));
        Assert.Equal("FALLIDO", repositorio.Estado(1));

        await dispatcher.ProcesarPendientesAsync();

        Assert.Equal(5, publicador.Intentos);
    }

    [Fact]
    public async Task Dispatcher_RecuperaPublicadorAntesDelQuintoFallo()
    {
        var repositorio = await RepositorioConPendienteAsync();
        var publicador = new PublicadorFalso { FallosRestantes = 2 };
        var dispatcher = CrearDispatcher(repositorio, publicador);

        await dispatcher.ProcesarPendientesAsync();
        await dispatcher.ProcesarPendientesAsync();
        Assert.Equal("PENDIENTE", repositorio.Estado(1));
        Assert.Equal(2, repositorio.Intentos(1));

        publicador.FallosRestantes = 0;
        await dispatcher.ProcesarPendientesAsync();

        Assert.Equal(3, publicador.Intentos);
        Assert.Equal("CONFIRMADO", repositorio.Estado(1));
    }

    [Fact]
    public async Task Dispatcher_UnErrorAlLeerLaBaseNoLoDetieneYReintentaEnElSiguienteCiclo()
    {
        var repositorio = new RepositorioQueFallaAlLeer(await RepositorioConPendienteAsync());
        var publicador = new PublicadorFalso();
        var dispatcher = CrearDispatcher(repositorio, publicador);

        await dispatcher.StartAsync(CancellationToken.None);
        try
        {
            await repositorio.Confirmado.Task.WaitAsync(TimeSpan.FromSeconds(15));
            Assert.False(dispatcher.ExecuteTask!.IsCompleted);
        }
        finally
        {
            await dispatcher.StopAsync(CancellationToken.None);
        }

        Assert.True(repositorio.Lecturas >= 2);
        Assert.Single(publicador.Publicados);
    }

    private sealed class RepositorioQueFallaAlLeer(IOutboxRepository interno) : IOutboxRepository
    {
        public int Lecturas { get; private set; }
        public TaskCompletionSource Confirmado { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task GuardarAsync(string mensajeId, string routingKey, string payload, CancellationToken ct = default) =>
            interno.GuardarAsync(mensajeId, routingKey, payload, ct);

        public Task<IReadOnlyList<OutboxMensaje>> ObtenerPendientesAsync(int maximo, CancellationToken ct = default) =>
            ++Lecturas == 1
                ? throw new InvalidOperationException("Base de datos no disponible (simulado).")
                : interno.ObtenerPendientesAsync(maximo, ct);

        public async Task MarcarConfirmadoAsync(long id, CancellationToken ct = default)
        {
            await interno.MarcarConfirmadoAsync(id, ct);
            Confirmado.TrySetResult();
        }

        public Task MarcarFallidoAsync(long id, CancellationToken ct = default) => interno.MarcarFallidoAsync(id, ct);
    }

    private static OutboxDispatcher CrearDispatcher(IOutboxRepository repositorio, IEventPublisher publicador) =>
        new(repositorio, publicador, NullLogger<OutboxDispatcher>.Instance);

    private static async Task<RepositorioOutboxFalso> RepositorioConPendienteAsync()
    {
        var repositorio = new RepositorioOutboxFalso();
        await repositorio.GuardarAsync(
            Guid.NewGuid().ToString(),
            "venta.creada",
            "{\"mensajeId\":\"test\"}");
        return repositorio;
    }

    private sealed record EventoPrueba(string MensajeId, string Descripcion);

    private sealed class PublicadorFalso : IEventPublisher
    {
        public List<(string RoutingKey, object Evento)> Publicados { get; } = [];
        public int FallosRestantes { get; set; }
        public int Intentos { get; private set; }

        public Task PublicarAsync(string routingKey, object evento, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            Intentos++;
            if (FallosRestantes > 0)
            {
                FallosRestantes--;
                throw new InvalidOperationException("Fallo simulado.");
            }

            Publicados.Add((routingKey, evento));
            return Task.CompletedTask;
        }
    }

    private sealed class RepositorioOutboxFalso : IOutboxRepository
    {
        private readonly List<Fila> filas = [];

        public IReadOnlyList<OutboxMensaje> Mensajes => filas
            .Select(fila => new OutboxMensaje(fila.Id, fila.MensajeId, fila.RoutingKey, fila.Payload, fila.Intentos))
            .ToArray();

        public Task GuardarAsync(string mensajeId, string routingKey, string payload, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            var id = filas.Count + 1;
            filas.Add(new Fila(id, mensajeId, routingKey, payload));
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<OutboxMensaje>> ObtenerPendientesAsync(int maximo, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            IReadOnlyList<OutboxMensaje> pendientes = filas
                .Where(fila => fila.Estado == "PENDIENTE")
                .Take(maximo)
                .Select(fila => new OutboxMensaje(fila.Id, fila.MensajeId, fila.RoutingKey, fila.Payload, fila.Intentos))
                .ToArray();
            return Task.FromResult(pendientes);
        }

        public Task MarcarConfirmadoAsync(long id, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            ObtenerFila(id).Estado = "CONFIRMADO";
            return Task.CompletedTask;
        }

        public Task MarcarFallidoAsync(long id, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            var fila = ObtenerFila(id);
            fila.Intentos++;
            if (fila.Intentos >= 5) fila.Estado = "FALLIDO";
            return Task.CompletedTask;
        }

        public string Estado(long id) => ObtenerFila(id).Estado;
        public int Intentos(long id) => ObtenerFila(id).Intentos;

        private Fila ObtenerFila(long id) => filas.Single(fila => fila.Id == id);

        private sealed class Fila(long id, string mensajeId, string routingKey, string payload)
        {
            public long Id { get; } = id;
            public string MensajeId { get; } = mensajeId;
            public string RoutingKey { get; } = routingKey;
            public string Payload { get; } = payload;
            public int Intentos { get; set; }
            public string Estado { get; set; } = "PENDIENTE";
        }
    }
}
