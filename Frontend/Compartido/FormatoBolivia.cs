using System.Globalization;

namespace PuntoMarket.Frontend.Compartido;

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

    public static (string Desde, string Hasta) MesActual(DateTime utc)
    {
        var hoy = AHoraBolivia(utc);
        var primero = new DateOnly(hoy.Year, hoy.Month, 1);
        return (primero.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            primero.AddMonths(1).AddDays(-1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
    }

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
