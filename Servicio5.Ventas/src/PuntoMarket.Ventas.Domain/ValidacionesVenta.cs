namespace PuntoMarket.Ventas.Domain;

public static class ValidacionesVenta
{
    public const int LongitudMaximaNroComprobante = 50;
    public const int LongitudMaximaDescripcion = 150;
    public const int LongitudMaximaMotivo = 255;
    public const int LongitudMaximaNitCi = 30;
    public const int LongitudMaximaRazonSocial = 150;
    public const int LongitudMaximaUsuario = 100;

    public const string SinLineas = "La venta debe tener al menos una línea.";
    public const string ProductoRepetido = "El producto está repetido en la venta; modifique la cantidad.";

    public static string Normalizar(string? valor) =>
        string.Join(" ", (valor ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    public static Result NoVacio(string? valor, string campo) =>
        string.IsNullOrWhiteSpace(valor)
            ? Result.Fail(MensajeObligatorio(campo))
            : Result.Ok();

    private static string MensajeObligatorio(string campo) =>
        campo.StartsWith("La ", StringComparison.Ordinal)
            ? $"{campo} es obligatoria."
            : $"{campo} es obligatorio.";

    public static Result LongitudMaxima(string? valor, int maximo, string campo) =>
        Normalizar(valor).Length > maximo
            ? Result.Fail($"{campo} admite hasta {maximo} caracteres.")
            : Result.Ok();

    public static Result SinCaracteresDeControl(string? valor, string campo) =>
        (valor ?? "").Any(char.IsControl)
            ? Result.Fail($"{campo} contiene caracteres no permitidos.")
            : Result.Ok();

    public static Result Texto(string? valor, int maximo, string campo) =>
        PrimerError(
            NoVacio(valor, campo),
            SinCaracteresDeControl(valor, campo),
            LongitudMaxima(valor, maximo, campo));

    public static Result MayorACero(int valor, string campo) =>
        valor <= 0
            ? Result.Fail($"{campo} debe ser mayor que cero.")
            : Result.Ok();

    public static Result NoNegativo(decimal valor, string campo) =>
        valor < decimal.Zero
            ? Result.Fail($"{campo} no puede ser negativo.")
            : Result.Ok();

    public static Result AlMenosUnaLinea(IReadOnlyList<NuevaLineaVenta>? lineas) =>
        lineas is null || lineas.Count == 0
            ? Result.Fail(SinLineas)
            : Result.Ok();

    public static Result SinProductosRepetidos(IReadOnlyList<NuevaLineaVenta>? lineas)
    {
        if (lineas is null)
            return Result.Ok();

        var productos = new HashSet<int>();

        foreach (var linea in lineas)
        {
            if (linea is not null && !productos.Add(linea.ProductoId))
                return Result.Fail(ProductoRepetido);
        }

        return Result.Ok();
    }

    public static Result PrimerError(params Result[] resultados)
    {
        foreach (var resultado in resultados)
        {
            if (resultado.IsFail)
                return resultado;
        }

        return Result.Ok();
    }
}
