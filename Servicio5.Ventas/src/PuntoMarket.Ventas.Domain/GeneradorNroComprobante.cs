using System.Globalization;
using System.Security.Cryptography;

namespace PuntoMarket.Ventas.Domain;

public static class GeneradorNroComprobante
{
    public const string Prefijo = "V";
    public const int DigitosDelSufijo = 4;

    private const string FormatoDeFechaHora = "yyyyMMdd-HHmmss";
    private const char RellenoDelSufijo = '0';
    private const string Separador = "-";

    private static readonly int LimiteDelSufijo = (int)Math.Pow(10, DigitosDelSufijo);

    public static string Generar(DateTime instanteUtc)
    {
        var local = HoraDeBolivia.Desde(instanteUtc);
        var fechaHora = local.ToString(FormatoDeFechaHora, CultureInfo.InvariantCulture);
        var sufijo = RandomNumberGenerator.GetInt32(LimiteDelSufijo)
            .ToString(CultureInfo.InvariantCulture)
            .PadLeft(DigitosDelSufijo, RellenoDelSufijo);

        return string.Join(Separador, Prefijo, fechaHora, sufijo);
    }
}
