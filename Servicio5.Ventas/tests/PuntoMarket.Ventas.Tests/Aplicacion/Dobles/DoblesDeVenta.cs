using PuntoMarket.Ventas.Application.Dtos;
using PuntoMarket.Ventas.Application.Ports;
using PuntoMarket.Ventas.Application.Ports.Comunes;
using PuntoMarket.Ventas.Domain;
using Xunit;

namespace PuntoMarket.Ventas.Tests.Aplicacion.Dobles;

internal sealed class RelojFijo(DateTime? ahora = null) : IReloj
{
    public DateTime Ahora { get; } = ahora ?? VentasDePrueba.Instante;
}

internal sealed class ClientesFalso : IClientesClient
{
    public Result<ClienteInfo> Resultado { get; set; } =
        Result<ClienteInfo>.Ok(new ClienteInfo(
            VentasDePrueba.IdCliente, VentasDePrueba.NitCi, VentasDePrueba.RazonSocial, EsGenerico: false));

    public List<int> Consultados { get; } = [];

    public Task<Result<ClienteInfo>> ObtenerActivoAsync(int clienteId, CancellationToken ct)
    {
        Consultados.Add(clienteId);
        return Task.FromResult(Resultado);
    }
}

internal sealed class RepositorioVentasFalso : IVentaRepository
{
    public int IdAsignado { get; set; } = VentasDePrueba.VentaId;
    public Venta? VentaEncontrada { get; set; }
    public PaginaResultado<VentaResumenDto> Pagina { get; set; } = new([], 1, 10, 0, 0);
    public List<Venta> Creadas { get; } = [];
    public List<int> IdsConsultados { get; } = [];
    public List<ListarVentasQuery> Consultas { get; } = [];
    public List<(int Id, EstadoVenta Estado, string Usuario, string? Motivo)> Cambios { get; } = [];

    public Task<int> CrearPendienteAsync(Venta venta, CancellationToken ct)
    {
        Creadas.Add(venta);
        return Task.FromResult(IdAsignado);
    }

    public Task<Venta?> ObtenerAsync(int id, CancellationToken ct)
    {
        IdsConsultados.Add(id);
        return Task.FromResult(VentaEncontrada);
    }

    public Task<PaginaResultado<VentaResumenDto>> ListarAsync(ListarVentasQuery consulta, CancellationToken ct)
    {
        Consultas.Add(consulta);
        return Task.FromResult(Pagina);
    }

    public Task CambiarEstadoAsync(int id, EstadoVenta estado, string usuario, string? motivo, CancellationToken ct)
    {
        Cambios.Add((id, estado, usuario, motivo));
        return Task.CompletedTask;
    }
}

internal sealed class BitacoraFalsa : IBitacoraSagaRepository
{
    public List<(int VentaId, string Paso, string Estado, string Usuario, string? Detalle)> Registros { get; } = [];

    public IReadOnlyList<string> Pasos => Registros.Select(registro => registro.Paso).ToArray();

    public Task RegistrarAsync(
        int ventaId, string paso, string estado, string usuario, string? detalle, CancellationToken ct)
    {
        Registros.Add((ventaId, paso, estado, usuario, detalle));
        return Task.CompletedTask;
    }
}

internal sealed class MensajesProcesadosFalso : IMensajesProcesadosRepository
{
    public HashSet<string> Procesados { get; } = [];
    public List<string> Marcados { get; } = [];

    public Task<bool> YaProcesadoAsync(string mensajeId, CancellationToken ct) =>
        Task.FromResult(Procesados.Contains(mensajeId));

    public Task MarcarAsync(string mensajeId, CancellationToken ct)
    {
        Marcados.Add(mensajeId);
        Procesados.Add(mensajeId);
        return Task.CompletedTask;
    }
}

internal sealed class PublicadorDeVentasFalso : IEventPublisher
{
    public Exception? ExcepcionAlPublicar { get; set; }
    public int Intentos { get; private set; }
    public List<(string RoutingKey, object Evento)> Publicados { get; } = [];

    public IReadOnlyList<string> RoutingKeys => Publicados.Select(publicado => publicado.RoutingKey).ToArray();

    public Task PublicarAsync(string routingKey, object evento, CancellationToken ct = default)
    {
        Intentos++;

        if (ExcepcionAlPublicar is not null)
            throw ExcepcionAlPublicar;

        Publicados.Add((routingKey, evento));
        return Task.CompletedTask;
    }

    public T Unico<T>() => Assert.IsType<T>(Assert.Single(Publicados).Evento);
}

internal static class VentasDePrueba
{
    public const int VentaId = 12;
    public const int IdCliente = 4;
    public const string NitCi = "1234567";
    public const string RazonSocial = "Juan Pérez";
    public const string Usuario = "jperez";
    public const string NroComprobante = "V-20261208-103000-0421";
    public const string MensajeId = "11111111-1111-1111-1111-111111111111";

    public static readonly DateTime Instante = new(2026, 12, 8, 14, 30, 0, DateTimeKind.Utc);

    public static Venta Con(EstadoVenta estado, int id = VentaId) =>
        Venta.Reconstruir(id, NroComprobante, IdCliente, NitCi, RazonSocial, Instante,
            19.00m, 0.95m, estado, null, null, null, Usuario, Instante, null, null,
            [DetalleVenta.Reconstruir(3, "Arroz 1 kg", 2, 9.50m)]);
}
