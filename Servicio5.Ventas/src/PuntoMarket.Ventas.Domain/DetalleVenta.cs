namespace PuntoMarket.Ventas.Domain;

public sealed class DetalleVenta
{
    private const string CampoProducto = "El producto de la línea";
    private const string CampoDescripcion = "La descripción del producto";
    private const string CampoCantidad = "La cantidad";
    private const string CampoPrecio = "El precio unitario";

    private DetalleVenta(int productoId, string descripcion, int cantidad, decimal precioUnitario)
    {
        ProductoId = productoId;
        Descripcion = descripcion;
        Cantidad = cantidad;
        PrecioUnitario = precioUnitario;
    }

    public int ProductoId { get; }

    public string Descripcion { get; }

    public int Cantidad { get; }

    public decimal PrecioUnitario { get; }

    public decimal Subtotal => Cantidad * PrecioUnitario;

    public static Result<DetalleVenta> Crear(NuevaLineaVenta? linea)
    {
        if (linea is null)
            return Result<DetalleVenta>.Fail(ValidacionesVenta.SinLineas);

        var validacion = ValidacionesVenta.PrimerError(
            ValidacionesVenta.MayorACero(linea.ProductoId, CampoProducto),
            ValidacionesVenta.Texto(linea.Descripcion, ValidacionesVenta.LongitudMaximaDescripcion, CampoDescripcion),
            ValidacionesVenta.MayorACero(linea.Cantidad, CampoCantidad),
            ValidacionesVenta.NoNegativo(linea.PrecioUnitario, CampoPrecio));

        if (validacion.IsFail)
            return Result<DetalleVenta>.Fail(validacion.Error);

        return Result<DetalleVenta>.Ok(new DetalleVenta(
            linea.ProductoId,
            ValidacionesVenta.Normalizar(linea.Descripcion),
            linea.Cantidad,
            linea.PrecioUnitario));
    }

    public static DetalleVenta Reconstruir(int productoId, string descripcion, int cantidad, decimal precioUnitario) =>
        new(productoId, descripcion, cantidad, precioUnitario);
}
