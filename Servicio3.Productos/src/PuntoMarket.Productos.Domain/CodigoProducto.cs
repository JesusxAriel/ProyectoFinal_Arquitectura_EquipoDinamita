using System.Globalization;
using System.Text;
namespace PuntoMarket.Productos.Domain;

// Código automático «PLA-001»: tres letras del nombre del producto y un correlativo por prefijo.
public static class CodigoProducto
{
    private const int Letras = 3;

    // Inicial de cada una de las primeras tres palabras, completando con las letras siguientes.
    public static string Prefijo(string? nombre)
    {
        var palabras = Palabras(nombre);
        if (palabras.Count == 0)
            return "PRD";

        var iniciales = palabras.Take(Letras).Select(palabra => palabra[0]);
        var relleno = palabras.SelectMany((palabra, indice) => indice < Letras ? palabra[1..] : palabra);
        return new string(iniciales.Concat(relleno).Take(Letras).ToArray()).PadRight(Letras, 'X');
    }

    public static string Formar(string prefijo, long numero) =>
        prefijo + "-" + numero.ToString("D3", CultureInfo.InvariantCulture);

    // Palabras en mayúscula y sin tildes (la Ñ queda como N); números y símbolos solo separan.
    private static List<string> Palabras(string? nombre)
    {
        var palabras = new List<string>();
        var actual = new StringBuilder();

        foreach (var caracter in (nombre ?? string.Empty).Normalize(NormalizationForm.FormD) + " ")
        {
            if (CharUnicodeInfo.GetUnicodeCategory(caracter) == UnicodeCategory.NonSpacingMark)
                continue;

            if (char.IsAsciiLetter(caracter))
            {
                actual.Append(char.ToUpperInvariant(caracter));
            }
            else if (actual.Length > 0)
            {
                palabras.Add(actual.ToString());
                actual.Clear();
            }
        }

        return palabras;
    }
}
