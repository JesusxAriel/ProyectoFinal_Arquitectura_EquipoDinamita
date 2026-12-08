namespace PuntoMarket.Ventas.Domain.Descuentos;

public interface IEstrategiaDescuento
{
    string Nombre { get; }

    // Porcentaje entero: 0, 3 o 5.
    int Porcentaje { get; }

    // Texto que explica por qué se aplica este tramo.
    string Etiqueta { get; }

    decimal CalcularDescuento(decimal subtotal);
}
