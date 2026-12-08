namespace PuntoMarket.Reportes.Domain;

public static class HoraBolivia
{
    public const int DesfaseHoras = -4;

    public static readonly TimeSpan Desfase = TimeSpan.FromHours(DesfaseHoras);

    public static DateTime DesdeUtc(DateTime fecha)
    {
        var utc = fecha.Kind == DateTimeKind.Local ? fecha.ToUniversalTime() : DateTime.SpecifyKind(fecha, DateTimeKind.Utc);
        return DateTime.SpecifyKind(utc + Desfase, DateTimeKind.Unspecified);
    }
}
