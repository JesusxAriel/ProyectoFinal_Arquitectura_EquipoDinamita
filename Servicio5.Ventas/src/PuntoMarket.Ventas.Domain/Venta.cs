using PuntoMarket.Ventas.Domain.Descuentos;

namespace PuntoMarket.Ventas.Domain;

public sealed class Venta
{
    public const string SoloPendienteSeConfirma = "Solo se puede confirmar una venta pendiente.";
    public const string SoloPendienteSeCancela = "Solo se puede cancelar una venta pendiente.";
    public const string SoloConfirmadaSeAnula = "Solo se puede anular una venta confirmada.";
    public const string DescuentoInvalido = "El descuento calculado no es válido para el subtotal de la venta.";

    private const int SinAsignar = 0;
    private const string CampoCliente = "El cliente";
    private const string CampoNitCi = "El NIT o CI del cliente";
    private const string CampoRazonSocial = "La razón social del cliente";
    private const string CampoUsuario = "El usuario de la operación";
    private const string CampoMotivo = "El motivo de anulación";

    private readonly List<DetalleVenta> lineas;

    private Venta(
        int id,
        string nroComprobante,
        int idCliente,
        string nitCiCliente,
        string razonSocialCliente,
        DateTime fecha,
        decimal subtotal,
        decimal descuento,
        EstadoVenta estado,
        string? motivoAnulacion,
        string? usuarioAnulacion,
        DateTime? fechaAnulacion,
        string usuarioCreacion,
        DateTime fechaCreacion,
        string? usuarioModificacion,
        DateTime? fechaModificacion,
        List<DetalleVenta> lineas)
    {
        Id = id;
        NroComprobante = nroComprobante;
        IdCliente = idCliente;
        NitCiCliente = nitCiCliente;
        RazonSocialCliente = razonSocialCliente;
        Fecha = fecha;
        Subtotal = subtotal;
        Descuento = descuento;
        Estado = estado;
        MotivoAnulacion = motivoAnulacion;
        UsuarioAnulacion = usuarioAnulacion;
        FechaAnulacion = fechaAnulacion;
        UsuarioCreacion = usuarioCreacion;
        FechaCreacion = fechaCreacion;
        UsuarioModificacion = usuarioModificacion;
        FechaModificacion = fechaModificacion;
        this.lineas = lineas;
    }

    public int Id { get; }

    public string NroComprobante { get; }

    public int IdCliente { get; }

    public string NitCiCliente { get; }

    public string RazonSocialCliente { get; }

    public DateTime Fecha { get; }

    public decimal Subtotal { get; }

    public decimal Descuento { get; }

    public decimal Total => Subtotal - Descuento;

    public EstadoVenta Estado { get; private set; }

    public string? MotivoAnulacion { get; private set; }

    public string? UsuarioAnulacion { get; private set; }

    public DateTime? FechaAnulacion { get; private set; }

    public string UsuarioCreacion { get; }

    public DateTime FechaCreacion { get; }

    public string? UsuarioModificacion { get; private set; }

    public DateTime? FechaModificacion { get; private set; }

    public IReadOnlyList<DetalleVenta> Lineas => lineas;

    public static Result<Venta> Crear(
        int idCliente,
        string? nitCiCliente,
        string? razonSocialCliente,
        IReadOnlyList<NuevaLineaVenta>? lineasNuevas,
        IEstrategiaDescuento estrategia,
        string? usuarioCreacion,
        DateTime instanteUtc)
    {
        ArgumentNullException.ThrowIfNull(estrategia);

        var validacion = ValidacionesVenta.PrimerError(
            ValidacionesVenta.MayorACero(idCliente, CampoCliente),
            ValidacionesVenta.Texto(nitCiCliente, ValidacionesVenta.LongitudMaximaNitCi, CampoNitCi),
            ValidacionesVenta.Texto(razonSocialCliente, ValidacionesVenta.LongitudMaximaRazonSocial, CampoRazonSocial),
            ValidacionesVenta.Texto(usuarioCreacion, ValidacionesVenta.LongitudMaximaUsuario, CampoUsuario),
            ValidacionesVenta.AlMenosUnaLinea(lineasNuevas),
            ValidacionesVenta.SinProductosRepetidos(lineasNuevas));

        if (validacion.IsFail)
            return Result<Venta>.Fail(validacion.Error);

        var detalles = new List<DetalleVenta>();

        foreach (var lineaNueva in lineasNuevas!)
        {
            var detalle = DetalleVenta.Crear(lineaNueva);
            if (detalle.IsFail)
                return Result<Venta>.Fail(detalle.Error);

            detalles.Add(detalle.Value);
        }

        var subtotal = Sumar(detalles);
        var descuento = new CalculadoraDeDescuento(estrategia).Calcular(subtotal);

        if (descuento < decimal.Zero || descuento > subtotal)
            return Result<Venta>.Fail(DescuentoInvalido);

        return Result<Venta>.Ok(new Venta(
            SinAsignar,
            GeneradorNroComprobante.Generar(instanteUtc),
            idCliente,
            ValidacionesVenta.Normalizar(nitCiCliente),
            ValidacionesVenta.Normalizar(razonSocialCliente),
            instanteUtc,
            subtotal,
            descuento,
            EstadoVenta.Pendiente,
            motivoAnulacion: null,
            usuarioAnulacion: null,
            fechaAnulacion: null,
            ValidacionesVenta.Normalizar(usuarioCreacion),
            instanteUtc,
            usuarioModificacion: null,
            fechaModificacion: null,
            detalles));
    }

    // Mismo cálculo que usa Crear, para elegir la estrategia antes de crear la venta.
    public static decimal CalcularSubtotal(IReadOnlyList<NuevaLineaVenta>? lineasNuevas) =>
        Sumar((lineasNuevas ?? []).Select(DetalleVenta.Crear).Where(d => d.IsOk).Select(d => d.Value));

    private static decimal Sumar(IEnumerable<DetalleVenta> detalles) => detalles.Sum(detalle => detalle.Subtotal);

    public static Venta Reconstruir(
        int id,
        string nroComprobante,
        int idCliente,
        string nitCiCliente,
        string razonSocialCliente,
        DateTime fecha,
        decimal subtotal,
        decimal descuento,
        EstadoVenta estado,
        string? motivoAnulacion,
        string? usuarioAnulacion,
        DateTime? fechaAnulacion,
        string usuarioCreacion,
        DateTime fechaCreacion,
        string? usuarioModificacion,
        DateTime? fechaModificacion,
        IReadOnlyList<DetalleVenta> lineas) =>
        new(id, nroComprobante, idCliente, nitCiCliente, razonSocialCliente, fecha, subtotal, descuento,
            estado, motivoAnulacion, usuarioAnulacion, fechaAnulacion, usuarioCreacion, fechaCreacion,
            usuarioModificacion, fechaModificacion, [.. lineas]);

    public Result Confirmar(string? usuario, DateTime instanteUtc)
    {
        var validacion = ValidacionesVenta.Texto(usuario, ValidacionesVenta.LongitudMaximaUsuario, CampoUsuario);
        if (validacion.IsFail)
            return validacion;

        if (Estado != EstadoVenta.Pendiente)
            return Result.Fail(SoloPendienteSeConfirma);

        Estado = EstadoVenta.Confirmada;
        RegistrarModificacion(usuario, instanteUtc);

        return Result.Ok();
    }

    public Result Cancelar(string? usuario, DateTime instanteUtc)
    {
        var validacion = ValidacionesVenta.Texto(usuario, ValidacionesVenta.LongitudMaximaUsuario, CampoUsuario);
        if (validacion.IsFail)
            return validacion;

        if (Estado != EstadoVenta.Pendiente)
            return Result.Fail(SoloPendienteSeCancela);

        Estado = EstadoVenta.Cancelada;
        RegistrarModificacion(usuario, instanteUtc);

        return Result.Ok();
    }

    public Result Anular(string? motivo, string? usuario, DateTime instanteUtc)
    {
        var validacion = ValidacionesVenta.PrimerError(
            ValidacionesVenta.Texto(usuario, ValidacionesVenta.LongitudMaximaUsuario, CampoUsuario),
            ValidacionesVenta.Texto(motivo, ValidacionesVenta.LongitudMaximaMotivo, CampoMotivo));

        if (validacion.IsFail)
            return validacion;

        if (Estado != EstadoVenta.Confirmada)
            return Result.Fail(SoloConfirmadaSeAnula, ErrorType.Conflicto);

        Estado = EstadoVenta.Anulada;
        MotivoAnulacion = ValidacionesVenta.Normalizar(motivo);
        UsuarioAnulacion = ValidacionesVenta.Normalizar(usuario);
        FechaAnulacion = instanteUtc;
        RegistrarModificacion(usuario, instanteUtc);

        return Result.Ok();
    }

    private void RegistrarModificacion(string? usuario, DateTime instanteUtc)
    {
        UsuarioModificacion = ValidacionesVenta.Normalizar(usuario);
        FechaModificacion = instanteUtc;
    }
}
