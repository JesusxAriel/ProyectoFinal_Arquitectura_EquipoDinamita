using System.Globalization;
using System.Text;
namespace PuntoMarket.Productos.Domain;

// Código automático «LAC-004»: tres letras de la categoría, sin tildes, y un correlativo.
public static class CodigoProducto
{
    public static string Prefijo(string categoria)
    {
        var letras = categoria.Normalize(NormalizationForm.FormD).Where(char.IsAsciiLetter).Take(3).ToArray();
        return letras.Length == 3 ? new string(letras).ToUpperInvariant() : "PRO";
    }

    public static string Formar(string prefijo, long numero) =>
        prefijo + "-" + numero.ToString("D3", CultureInfo.InvariantCulture);
}
