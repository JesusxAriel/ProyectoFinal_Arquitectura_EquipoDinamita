namespace PuntoMarket.Ventas.Application.Ports;

public interface IBitacoraSagaRepository
{
    Task RegistrarAsync(int ventaId, string paso, string estado, string usuario, string? detalle, CancellationToken ct);
}
