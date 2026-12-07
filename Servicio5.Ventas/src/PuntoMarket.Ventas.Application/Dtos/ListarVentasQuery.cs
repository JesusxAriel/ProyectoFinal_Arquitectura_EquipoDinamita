namespace PuntoMarket.Ventas.Application.Dtos;

public sealed record ListarVentasQuery(int Pagina = 1, int TamanoPagina = 10, string? Estado = null);
