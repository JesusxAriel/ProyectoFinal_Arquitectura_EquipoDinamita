using System.Text;
using System.Text.RegularExpressions;
namespace PuntoMarket.Productos.Domain;

public sealed record DatosProducto(string? Codigo, string? Nombre, decimal Costo, decimal PrecioVenta,
    int CategoriaId, int EmpaqueId, string? ProveedorId, string? MotivoCambioPrecio = null, int? Stock = null)
{
    public DatosProducto Normalizar() => this with {
        Codigo = Codigo?.Trim().ToUpperInvariant(), Nombre = Nombre is null ? null : Regex.Replace(Nombre.Trim(), " {2,}", " "),
        ProveedorId = ProveedorId?.Trim(), MotivoCambioPrecio = MotivoCambioPrecio?.Trim()
    };
}
public static class ProductoReglas
{
    public static Result Validar(DatosProducto datos, decimal? precioAnterior = null, bool codigoOpcional = false)
    {
        var d = datos.Normalizar();
        // Sin código lo genera el servidor al crear y se conserva el actual al editar.
        if (!(codigoOpcional && string.IsNullOrEmpty(d.Codigo)) && !Regex.IsMatch(d.Codigo ?? "", "^[A-Z0-9][A-Z0-9._-]{0,49}$"))
            return Invalido("Codigo", "El código es obligatorio: hasta 50 letras ASCII, números, puntos, guiones o guiones bajos.");
        if (string.IsNullOrWhiteSpace(d.Nombre) || d.Nombre.Length > 150 || d.Nombre.Any(c => char.IsControl(c) || c is '<' or '>'))
            return Invalido("Nombre", "El nombre es obligatorio, admite hasta 150 caracteres sin caracteres de control ni HTML.");
        if (!d.Nombre.EnumerateRunes().Any(EsLetraODigitoVisible))
            return Invalido("Nombre", "El nombre debe contener al menos una letra o un dígito.");
        if (d.Costo <= 0 || d.Costo > 9999999999.99m || decimal.Round(d.Costo, 2) != d.Costo)
            return Invalido("Costo", "El costo debe ser positivo, con hasta 10 enteros y 2 decimales.");
        if (d.PrecioVenta < d.Costo)
            return Invalido("PrecioVenta", "El precio de venta no puede ser menor que el costo.");
        if (d.PrecioVenta > 9999999999.99m || decimal.Round(d.PrecioVenta, 2) != d.PrecioVenta)
            return Invalido("PrecioVenta", "El precio de venta admite hasta 10 enteros y 2 decimales.");
        if (d.Stock is < 0)
            return Invalido("Stock", "El stock debe ser un entero mayor o igual a cero.");
        if (d.CategoriaId <= 0) return Invalido("CategoriaId", "Seleccione una categoría válida.");
        if (d.EmpaqueId <= 0) return Invalido("EmpaqueId", "Seleccione un empaque válido.");
        if (string.IsNullOrWhiteSpace(d.ProveedorId) || d.ProveedorId.Length > 100 || d.ProveedorId.Any(char.IsControl))
            return Invalido("ProveedorId", "Seleccione un proveedor válido.");
        if (d.MotivoCambioPrecio is { Length: > 250 } || d.MotivoCambioPrecio?.Any(c => char.IsControl(c) || c is '<' or '>') == true)
            return Invalido("MotivoCambioPrecio", "El motivo admite hasta 250 caracteres sin caracteres de control ni HTML.");
        if (precioAnterior.HasValue && precioAnterior != d.PrecioVenta && string.IsNullOrWhiteSpace(d.MotivoCambioPrecio))
            return Invalido("MotivoCambioPrecio", "Indique el motivo del cambio de precio de venta.");
        return Result.Success();
    }
    public static Result ValidarStockEnEdicion(int? stockSolicitado, int stockActual) =>
        stockSolicitado.HasValue && stockSolicitado.Value != stockActual
            ? Result.Failure(Error.Conflict("Producto.StockDesactualizado",
                "El stock enviado no coincide con el actual. Recargue el producto. Los ajustes de stock requieren una operación específica todavía no habilitada."))
            : Result.Success();
    private static bool EsLetraODigitoVisible(Rune caracter) =>
        Rune.IsLetterOrDigit(caracter) && caracter.Value is not (0x115F or 0x1160 or 0x3164 or 0xFFA0);
    private static Result Invalido(string campo, string mensaje) => Result.Failure(
        Error.Validation("Producto." + campo + "Invalido", mensaje) with {
            Fields = new Dictionary<string, string[]> { [char.ToLowerInvariant(campo[0]) + campo[1..]] = [mensaje] }
        });
}
public sealed record Producto(int Id, string Codigo, string Nombre, decimal Costo, decimal PrecioVenta,
    int CategoriaId, int EmpaqueId, string ProveedorId, bool EstaActivo,
    string IdUsuarioCreacion, string? IdUsuarioActualizacion, DateTime FechaCreacion, DateTime? FechaActualizacion, int Stock = 0);
