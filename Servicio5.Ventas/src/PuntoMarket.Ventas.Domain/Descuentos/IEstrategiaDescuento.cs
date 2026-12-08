namespace PuntoMarket.Ventas.Domain.Descuentos;

public interface IEstrategiaDescuento
{
    string Nombre { get; }

    decimal CalcularDescuento(decimal subtotal);
}
