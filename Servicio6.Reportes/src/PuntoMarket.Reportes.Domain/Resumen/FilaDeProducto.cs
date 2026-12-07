namespace PuntoMarket.Reportes.Domain.Resumen;

public sealed record FilaDeProducto(int IdProducto, string NombreProducto, long UnidadesVendidas, decimal MontoVendido);
