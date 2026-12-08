namespace PuntoMarket.Reportes.Domain;

public enum EstadoComprobante
{
    Confirmada,
    Anulada
}

public sealed record ClienteComprobante(int Id, string NitCi, string RazonSocial);

public sealed record LineaComprobante(int ProductoId, string Descripcion, int Cantidad, decimal PrecioUnitario, decimal Subtotal);

public sealed class Comprobante
{
    public const int MotivoMaxLength = 255;

    public int VentaId { get; }
    public string NroComprobante { get; }
    public DateTime Fecha { get; }
    public string Usuario { get; }
    public ClienteComprobante Cliente { get; }
    public IReadOnlyList<LineaComprobante> Lineas { get; }
    public decimal Subtotal { get; }
    public decimal Descuento { get; }
    public decimal Total { get; }
    public EstadoComprobante Estado { get; private set; }
    public string? MotivoAnulacion { get; private set; }
    public string? GeneradoPor { get; private set; }
    public DateTime? GeneradoEn { get; private set; }
    public string? AnuladoPor { get; private set; }
    public DateTime? AnuladoEn { get; private set; }

    private Comprobante(int ventaId, string nroComprobante, DateTime fecha, string usuario, ClienteComprobante cliente,
        IReadOnlyList<LineaComprobante> lineas, decimal subtotal, decimal descuento, decimal total,
        EstadoComprobante estado, string? motivoAnulacion)
    {
        VentaId = ventaId;
        NroComprobante = nroComprobante;
        Fecha = fecha;
        Usuario = usuario;
        Cliente = cliente;
        Lineas = lineas;
        Subtotal = subtotal;
        Descuento = descuento;
        Total = total;
        Estado = estado;
        MotivoAnulacion = motivoAnulacion;
    }

    public static Result<Comprobante> Crear(int ventaId, string? nroComprobante, DateTime fecha, string? usuario,
        ClienteComprobante? cliente, IReadOnlyList<LineaComprobante>? lineas, decimal subtotal, decimal descuento, decimal total)
    {
        if (ventaId <= 0) return Result<Comprobante>.Fail("El identificador de la venta no es válido.");
        if (string.IsNullOrWhiteSpace(nroComprobante)) return Result<Comprobante>.Fail("El número de comprobante es obligatorio.");
        if (string.IsNullOrWhiteSpace(usuario)) return Result<Comprobante>.Fail("El usuario de la venta es obligatorio.");
        if (cliente is null || string.IsNullOrWhiteSpace(cliente.NitCi) || string.IsNullOrWhiteSpace(cliente.RazonSocial))
            return Result<Comprobante>.Fail("Los datos del cliente son obligatorios.");
        if (lineas is null || lineas.Count == 0) return Result<Comprobante>.Fail("El comprobante debe tener al menos una línea.");
        if (lineas.Any(l => l.Cantidad <= 0 || l.PrecioUnitario < 0 || l.Subtotal < 0 || string.IsNullOrWhiteSpace(l.Descripcion)))
            return Result<Comprobante>.Fail("Las líneas del comprobante no son válidas.");
        if (subtotal < 0 || descuento < 0 || total < 0) return Result<Comprobante>.Fail("Los montos del comprobante no pueden ser negativos.");

        return Result<Comprobante>.Ok(new Comprobante(ventaId, nroComprobante.Trim(), fecha, usuario.Trim(),
            cliente with { NitCi = cliente.NitCi.Trim(), RazonSocial = cliente.RazonSocial.Trim() },
            lineas.ToList(), subtotal, descuento, total, EstadoComprobante.Confirmada, null));
    }

    public static Comprobante Restaurar(int ventaId, string nroComprobante, DateTime fecha, string usuario,
        ClienteComprobante cliente, IReadOnlyList<LineaComprobante> lineas, decimal subtotal, decimal descuento,
        decimal total, EstadoComprobante estado, string? motivoAnulacion, string? generadoPor = null,
        DateTime? generadoEn = null, string? anuladoPor = null, DateTime? anuladoEn = null) =>
        new(ventaId, nroComprobante, fecha, usuario, cliente, lineas, subtotal, descuento, total, estado, motivoAnulacion)
        {
            GeneradoPor = generadoPor,
            GeneradoEn = generadoEn,
            AnuladoPor = anuladoPor,
            AnuladoEn = anuladoEn
        };

    public void RegistrarGeneracion(string usuario, DateTime momento)
    {
        GeneradoPor = usuario;
        GeneradoEn = momento;
    }

    public Result Anular(string? motivo, string? usuario = null, DateTime? momento = null)
    {
        if (string.IsNullOrWhiteSpace(motivo)) return Result.Fail("El motivo de la anulación es obligatorio.");
        if (Estado == EstadoComprobante.Anulada) return Result.Ok();

        var limpio = motivo.Trim();
        MotivoAnulacion = limpio.Length > MotivoMaxLength ? limpio[..MotivoMaxLength] : limpio;
        Estado = EstadoComprobante.Anulada;
        AnuladoPor = usuario;
        AnuladoEn = momento;
        return Result.Ok();
    }
}
