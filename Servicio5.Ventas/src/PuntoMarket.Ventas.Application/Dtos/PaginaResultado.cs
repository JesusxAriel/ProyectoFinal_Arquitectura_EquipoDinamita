namespace PuntoMarket.Ventas.Application.Dtos;

public sealed record PaginaResultado<T>(IReadOnlyList<T> Items, int Pagina, int TamanoPagina, long Total, int TotalPaginas);
