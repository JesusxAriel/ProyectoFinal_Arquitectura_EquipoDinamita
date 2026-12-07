using PuntoMarket.Reportes.Application.ListaVentas;
using PuntoMarket.Reportes.Application.Ports;
using PuntoMarket.Reportes.Domain;

namespace PuntoMarket.Reportes.Tests.Fakes;

/// <summary>Reemplaza a Ventas en las pruebas: devuelve la página configurada o un error.</summary>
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

    public static VentaListadoDto Venta(int id, DateTime fecha, string cliente = "Juan Pérez") =>
        new(id, $"V-{id:0000}", fecha, 4, cliente, 18.05m, "Confirmada", "jperez");
}
