namespace PuntoMarket.Ventas.Application.UseCases;

public sealed record CrearVentaCommand(int IdCliente, IReadOnlyList<LineaVentaCommand> Lineas);
