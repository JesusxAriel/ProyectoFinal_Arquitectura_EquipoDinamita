namespace PuntoMarket.Ventas.Domain.Descuentos;

public sealed class SinDescuento : IEstrategiaDescuento
{
    public const string NombreDeLaEstrategia = "Sin descuento";

    public string Nombre => NombreDeLaEstrategia;

    public int Porcentaje => 0;

    public string Etiqueta => $"Sin descuento (compra menor a {Importes.Entero(DescuentoBasico.Desde)})";

    public decimal CalcularDescuento(decimal subtotal) => decimal.Zero;
}
