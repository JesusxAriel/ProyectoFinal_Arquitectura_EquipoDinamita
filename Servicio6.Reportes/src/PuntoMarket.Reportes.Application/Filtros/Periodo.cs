using System.Globalization;
using PuntoMarket.Reportes.Domain;

namespace PuntoMarket.Reportes.Application.Filtros;

public sealed record Periodo(DateOnly? Desde = null, DateOnly? Hasta = null)
{
    public const string MensajeDesdeNoValida = "La fecha «Desde» no es válida. Use el formato aaaa-mm-dd.";
    public const string MensajeHastaNoValida = "La fecha «Hasta» no es válida. Use el formato aaaa-mm-dd.";
    public const string MensajeOrden = "La fecha «Hasta» no puede ser anterior a la fecha «Desde».";

    public static Result<Periodo> Crear(string? desde, string? hasta)
    {
        if (!Leer(desde, out var inicio)) return Result<Periodo>.Fail(MensajeDesdeNoValida);
        if (!Leer(hasta, out var fin)) return Result<Periodo>.Fail(MensajeHastaNoValida);
        return inicio > fin ? Result<Periodo>.Fail(MensajeOrden) : Result<Periodo>.Ok(new Periodo(inicio, fin));
    }

    public DateTime? InicioUtc => Desde?.ToDateTime(TimeOnly.MinValue) - HoraBolivia.Desfase;

    public DateTime? FinUtcExclusivo => Hasta is { } fin && fin < DateOnly.MaxValue
        ? fin.AddDays(1).ToDateTime(TimeOnly.MinValue) - HoraBolivia.Desfase
        : null;

    public bool Incluye(DateTime fechaUtc)
    {
        var dia = DateOnly.FromDateTime(HoraBolivia.DesdeUtc(fechaUtc));
        return (Desde is null || dia >= Desde) && (Hasta is null || dia <= Hasta);
    }

    public string Texto => (Desde, Hasta) switch
    {
        ({ } d, { } h) => $"Del {Formato(d)} al {Formato(h)}",
        ({ } d, null) => $"Desde el {Formato(d)}",
        (null, { } h) => $"Hasta el {Formato(h)}",
        _ => "Todo el historial"
    };

    private static string Formato(DateOnly fecha) => fecha.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    private static bool Leer(string? texto, out DateOnly? fecha)
    {
        fecha = null;
        if (string.IsNullOrWhiteSpace(texto)) return true;
        if (!DateOnly.TryParseExact(texto.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var leida))
            return false;
        fecha = leida;
        return true;
    }
}
