using PuntoMarket.Ventas.Application.Eventos;

namespace PuntoMarket.Ventas.Application.UseCases;

public interface IProcesarStockDescontado
{
    Task EjecutarAsync(StockDescontadoEvento evento, CancellationToken ct);
}
