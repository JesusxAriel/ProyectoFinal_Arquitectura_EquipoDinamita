using PuntoMarket.Reportes.Application.ListaVentas;
using PuntoMarket.Reportes.Application.Ports;
using PuntoMarket.Reportes.Domain;

namespace PuntoMarket.Reportes.Tests.Fakes;

public sealed class FakeVentasClient : IVentasClient
{
    public Result<PaginaResultado<VentaListadoDto>> Respuesta { get; set; } =
        Result<PaginaResultado<VentaListadoDto>>.Ok(new PaginaResultado<VentaListadoDto>([], 1, 10, 0, 0));

    public List<(int Pagina, int TamanoPagina)> Llamadas { get; } = [];

    public Task<Result<PaginaResultado<VentaListadoDto>>> ListarAsync(int pagina, int tamanoPagina, CancellationToken ct)
    {
        Llamadas.Add((pagina, tamanoPagina));
        return Task.FromResult(Respuesta);
    }

    public Task<string?> EtiquetaDeDescuentoAsync(int ventaId, CancellationToken ct) => Task.FromResult<string?>(null);

    public static VentaListadoDto Venta(int id, DateTime fecha, string cliente = "Juan Pérez") =>
        new(id, $"V-{id:0000}", fecha, 4, cliente, 18.05m, "Confirmada", "jperez");
}
