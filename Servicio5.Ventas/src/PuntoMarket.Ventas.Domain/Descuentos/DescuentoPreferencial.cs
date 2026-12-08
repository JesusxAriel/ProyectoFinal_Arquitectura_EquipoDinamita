namespace PuntoMarket.Ventas.Domain.Descuentos;

// Compras con subtotal desde Bs. 500 (inclusive): 5 %.
public sealed class DescuentoPreferencial : IEstrategiaDescuento
{
    public const string NombreDeLaEstrategia = "Descuento preferencial";
    public const decimal Desde = 500m;

    public string Nombre => NombreDeLaEstrategia;

    public int Porcentaje => 5;

    public string Etiqueta => $"Descuento por compra de {Importes.Entero(Desde)} o más ({Porcentaje} %)";

    public decimal CalcularDescuento(decimal subtotal) => Importes.Porcentaje(subtotal, Porcentaje);
}
