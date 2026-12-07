namespace PuntoMarket.Reportes.Domain;

/// <summary>
/// Bolivia está en UTC-4 todo el año (sin horario de verano). Las fechas se guardan en UTC y se
/// muestran y agrupan por día en hora de Bolivia.
/// </summary>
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
