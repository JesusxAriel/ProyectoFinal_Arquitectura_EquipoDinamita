namespace PuntoMarket.Frontend.Compartido;

public static class TextoDescuento
{
    public static string Para(decimal descuento) => descuento > 0
        ? "Descuento: cliente registrado (5 %)"
        : "Sin descuento (cliente genérico)";
}
