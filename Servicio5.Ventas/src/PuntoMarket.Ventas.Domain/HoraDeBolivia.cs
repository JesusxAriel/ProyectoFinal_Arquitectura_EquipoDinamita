namespace PuntoMarket.Ventas.Domain;

public static class HoraDeBolivia
{
    public const int DesfaseHoras = -4;

    public static DateTime Desde(DateTime instanteUtc) =>
        DateTime.SpecifyKind(instanteUtc, DateTimeKind.Unspecified).AddHours(DesfaseHoras);
}
