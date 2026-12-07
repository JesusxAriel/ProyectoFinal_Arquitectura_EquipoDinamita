using PuntoMarket.Ventas.Application.Eventos;

namespace PuntoMarket.Ventas.Application.UseCases;

public interface IProcesarStockFallido
{
    Task EjecutarAsync(StockFallidoEvento evento, CancellationToken ct);
}
