namespace PuntoMarket.Ventas.Domain.Descuentos;

public sealed class CalculadoraDeDescuento
{
    private readonly IEstrategiaDescuento estrategia;

    public CalculadoraDeDescuento(IEstrategiaDescuento estrategia)
    {
        ArgumentNullException.ThrowIfNull(estrategia);
        this.estrategia = estrategia;
    }

    public string NombreDeLaEstrategia => estrategia.Nombre;

    public decimal Calcular(decimal subtotal) => estrategia.CalcularDescuento(subtotal);
}
