namespace PuntoMarket.Reportes.Domain.Resumen;

/// <summary>Datos del gráfico: productos más vendidos y total por día. Solo cuentan los comprobantes CONFIRMADOS.</summary>
public sealed record ResumenDeVentas(IReadOnlyList<FilaDeProducto> PorProducto, IReadOnlyList<PuntoDeTendencia> PorDia)
{
    public const int ProductosMaximos = 10;

    public static ResumenDeVentas Vacio() => new([], []);
}
