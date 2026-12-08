namespace PuntoMarket.Ventas.Domain.Descuentos;

// Compras con subtotal desde Bs. 200 (inclusive): 3 %.
public sealed class DescuentoBasico : IEstrategiaDescuento
{
    public const string NombreDeLaEstrategia = "Descuento básico";
    public const decimal Desde = 200m;

    public string Nombre => NombreDeLaEstrategia;

    public int Porcentaje => 3;

    public string Etiqueta => $"Descuento por compra de {Importes.Entero(Desde)} o más ({Porcentaje} %)";

    public decimal CalcularDescuento(decimal subtotal) => Importes.Porcentaje(subtotal, Porcentaje);
}
