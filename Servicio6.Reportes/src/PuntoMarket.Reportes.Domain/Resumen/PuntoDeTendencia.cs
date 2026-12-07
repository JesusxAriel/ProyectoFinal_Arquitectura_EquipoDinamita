namespace PuntoMarket.Reportes.Domain.Resumen;

/// <summary>Total vendido en un día (hora de Bolivia).</summary>
public sealed record PuntoDeTendencia(DateOnly Fecha, decimal Monto);
