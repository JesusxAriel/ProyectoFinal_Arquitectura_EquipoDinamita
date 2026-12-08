using PuntoMarket.Productos.Application.Eventos;
using PuntoMarket.Productos.Application.Ports.Out;
using PuntoMarket.Productos.Application.UseCases;
using PuntoMarket.Productos.Domain;

namespace PuntoMarket.Productos.Tests.UseCases;

internal sealed class DoblesProcesamientoVentas
{
    public const string MensajeId = "A73CD2D3-8297-4CB4-8DD9-66328EBAD552";
    public const string Usuario = " caja.ñ ";
    public List<string> Orden { get; } = [];
    public List<(string Paso, CancellationToken Token)> Tokens { get; } = [];
    public StockFalso Stock { get; }
    public MensajesFalsos Mensajes { get; }
    public PublicadorFalso Publicador { get; }

    public DoblesProcesamientoVentas()
    {
        Stock = new StockFalso(this);
        Mensajes = new MensajesFalsos(this);
        Publicador = new PublicadorFalso(this);
    }

    public ProcesarVentaCreada CrearProcesador() => new(Stock, Publicador, Mensajes);
    public ProcesarVentaAnulada AnularProcesador() => new(Stock, Mensajes);
    public static VentaCreadaEvento Creada(params LineaEvento[] lineas) =>
        new(MensajeId, 12, Usuario, lineas.Length == 0 ? [new LineaEvento(3, 2)] : lineas);
    public static VentaAnuladaEvento Anulada(params LineaEvento[] lineas) =>
        new(MensajeId, 12, Usuario, "Corrección de digitación.", lineas.Length == 0 ? [new LineaEvento(3, 2)] : lineas);
    public static string IdRespuesta(object evento) => evento switch
    {
        StockDescontadoEvento descontado => descontado.MensajeId,
        StockFallidoEvento fallido => fallido.MensajeId,
        _ => throw new InvalidOperationException("La respuesta debe ser un evento contractual de stock.")
    };

    public static IEnumerable<object[]> CasosInvalidos()
    {
        foreach (var caso in new[] { "nulo", "id_nulo", "id_vacio", "id_espacios", "id_malformado", "guid_vacio",
            "venta_cero", "venta_negativa", "usuario_nulo", "usuario_vacio", "usuario_espacios", "lineas_nulas",
            "lineas_vacias", "linea_nula", "producto_cero", "producto_negativo", "cantidad_cero", "cantidad_negativa" })
            yield return [caso];
    }

    public static VentaCreadaEvento? CreadaInvalida(string caso)
    {
        var evento = Creada();
        return caso switch
        {
            "nulo" => null,
            "id_nulo" => evento with { MensajeId = null! },
            "id_vacio" => evento with { MensajeId = "" },
            "id_espacios" => evento with { MensajeId = " \t" },
            "id_malformado" => evento with { MensajeId = "no-es-guid" },
            "guid_vacio" => evento with { MensajeId = Guid.Empty.ToString() },
            "venta_cero" => evento with { VentaId = 0 },
            "venta_negativa" => evento with { VentaId = -1 },
            "usuario_nulo" => evento with { Usuario = null! },
            "usuario_vacio" => evento with { Usuario = "" },
            "usuario_espacios" => evento with { Usuario = " \t" },
            "lineas_nulas" => evento with { Lineas = null! },
            "lineas_vacias" => evento with { Lineas = [] },
            "linea_nula" => evento with { Lineas = [null!] },
            "producto_cero" => evento with { Lineas = [new LineaEvento(0, 1)] },
            "producto_negativo" => evento with { Lineas = [new LineaEvento(-1, 1)] },
            "cantidad_cero" => evento with { Lineas = [new LineaEvento(3, 0)] },
            "cantidad_negativa" => evento with { Lineas = [new LineaEvento(3, -1)] },
            _ => throw new ArgumentOutOfRangeException(nameof(caso))
        };
    }

    private void Registrar(string paso, CancellationToken ct)
    {
        Orden.Add(paso);
        Tokens.Add((paso, ct));
        ct.ThrowIfCancellationRequested();
    }

    internal sealed class StockFalso(DoblesProcesamientoVentas entorno) : IStockRepository
    {
        public Dictionary<int, int> Cantidades { get; } = new() { [3] = 10, [7] = 5 };
        public IReadOnlyList<LineaStock> UltimoDescuento { get; private set; } = [];
        public IReadOnlyList<LineaStock> UltimaRestauracion { get; private set; } = [];
        public Exception? ErrorDescuento { get; set; }
        public Exception? ErrorRestauracion { get; set; }
        public Error? RechazoDescuento { get; set; }
        public Action? DespuesDescuento { get; set; }
        public Action? DespuesRestauracion { get; set; }

        public List<string> Usuarios { get; } = [];

        public Task<Result> DescontarAsync(IReadOnlyList<LineaStock> lineas, string usuario, CancellationToken ct)
        {
            Usuarios.Add(usuario);
            entorno.Registrar("descontar", ct);
            UltimoDescuento = lineas.ToArray();
            if (ErrorDescuento is not null) throw ErrorDescuento;
            if (RechazoDescuento is not null) return Task.FromResult(Result.Failure(RechazoDescuento));
            var candidato = new Dictionary<int, int>(Cantidades);
            foreach (var linea in lineas)
            {
                if (!candidato.TryGetValue(linea.ProductoId, out var cantidad))
                    return Task.FromResult(Result.Failure(Error.NotFound("Stock.ProductoNoEncontrado", $"El producto {linea.ProductoId} no existe.")));
                if (cantidad < linea.Cantidad)
                    return Task.FromResult(Result.Failure(Error.Conflict("Stock.Insuficiente", $"Stock insuficiente del producto {linea.ProductoId}.")));
                candidato[linea.ProductoId] = cantidad - linea.Cantidad;
            }
            foreach (var cantidad in candidato) Cantidades[cantidad.Key] = cantidad.Value;
            DespuesDescuento?.Invoke();
            return Task.FromResult(Result.Success());
        }

        public Task RestaurarAsync(IReadOnlyList<LineaStock> lineas, string usuario, CancellationToken ct)
        {
            Usuarios.Add(usuario);
            entorno.Registrar("restaurar", ct);
            UltimaRestauracion = lineas.ToArray();
            if (ErrorRestauracion is not null) throw ErrorRestauracion;
            var candidato = new Dictionary<int, int>(Cantidades);
            foreach (var linea in lineas) candidato[linea.ProductoId] = checked(candidato[linea.ProductoId] + linea.Cantidad);
            foreach (var cantidad in candidato) Cantidades[cantidad.Key] = cantidad.Value;
            DespuesRestauracion?.Invoke();
            return Task.CompletedTask;
        }
    }

    internal sealed class MensajesFalsos(DoblesProcesamientoVentas entorno) : IMensajesProcesadosRepository
    {
        public HashSet<string> Procesados { get; } = new(StringComparer.Ordinal);
        public List<string> Consultados { get; } = [];
        public Exception? ErrorConsulta { get; set; }
        public Exception? ErrorRegistro { get; set; }
        public Action? DespuesConsulta { get; set; }
        public Action? DespuesRegistro { get; set; }

        public Task<bool> YaProcesadoAsync(string mensajeId, CancellationToken ct)
        {
            entorno.Registrar("consultar", ct);
            Consultados.Add(mensajeId);
            if (ErrorConsulta is not null) throw ErrorConsulta;
            var existe = Procesados.Contains(mensajeId);
            DespuesConsulta?.Invoke();
            return Task.FromResult(existe);
        }

        public Task MarcarAsync(string mensajeId, CancellationToken ct)
        {
            entorno.Registrar("marcar", ct);
            if (ErrorRegistro is not null) throw ErrorRegistro;
            Procesados.Add(mensajeId);
            DespuesRegistro?.Invoke();
            return Task.CompletedTask;
        }
    }

    internal sealed class PublicadorFalso(DoblesProcesamientoVentas entorno) : IEventPublisher
    {
        public List<(string RoutingKey, object Evento)> Intentos { get; } = [];
        public List<(string RoutingKey, object Evento)> Publicaciones { get; } = [];
        public Exception? ErrorPublicacion { get; set; }
        public Action? DespuesPublicacion { get; set; }
        public Task PublicarAsync(string routingKey, object evento, CancellationToken ct = default)
        {
            entorno.Registrar("publicar", ct);
            Intentos.Add((routingKey, evento));
            if (ErrorPublicacion is not null) throw ErrorPublicacion;
            Publicaciones.Add((routingKey, evento));
            DespuesPublicacion?.Invoke();
            return Task.CompletedTask;
        }
    }
}
