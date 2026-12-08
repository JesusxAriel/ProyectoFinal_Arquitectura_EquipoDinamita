using System.Globalization;

namespace PuntoMarket.Frontend.Compartido;

/// <summary>
/// Formato de lo que ve el usuario. Las API entregan las fechas en UTC y aquí se pasan a la hora de Bolivia;
/// lo que se guarda no cambia.
/// </summary>
public static class FormatoBolivia
{
    private static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("es-BO");
    private static readonly TimeZoneInfo Zona = BuscarZona();

    public static DateTime AHoraBolivia(DateTime fecha)
    {
        var utc = fecha.Kind == DateTimeKind.Local ? fecha.ToUniversalTime() : DateTime.SpecifyKind(fecha, DateTimeKind.Utc);
        return TimeZoneInfo.ConvertTimeFromUtc(utc, Zona);
    }

    public static string FechaHora(DateTime fecha) => AHoraBolivia(fecha).ToString("dd/MM/yyyy HH:mm", Cultura);

    public static string Numero(decimal monto) => monto.ToString("N2", Cultura);

    private static TimeZoneInfo BuscarZona()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById("America/La_Paz");
        }
        catch (TimeZoneNotFoundException)
        {
            return TimeZoneInfo.FindSystemTimeZoneById("SA Western Standard Time");
        }
    }
}
