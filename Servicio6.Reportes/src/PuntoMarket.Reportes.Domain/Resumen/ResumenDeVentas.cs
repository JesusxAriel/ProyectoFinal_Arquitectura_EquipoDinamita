namespace PuntoMarket.Reportes.Domain.Resumen;

public sealed record ResumenDeVentas(IReadOnlyList<FilaDeProducto> PorProducto, IReadOnlyList<PuntoDeTendencia> PorDia)
{
    public const int ProductosMaximos = 10;

    public static ResumenDeVentas Vacio() => new([], []);
}
