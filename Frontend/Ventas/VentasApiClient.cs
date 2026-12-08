using PuntoMarket.Frontend.Catalogos;

namespace PuntoMarket.Frontend.Ventas;

public sealed class VentasApiClient(HttpClient http) : IVentasApiClient
{
    public Task<ResultadoOperacion<VentaCreadaVm>> CrearAsync(CrearVentaVm venta, CancellationToken ct) =>
        RespuestaGateway.Enviar<VentaCreadaVm>(http, HttpMethod.Post, "api/ventas", venta, ct);

    public Task<ResultadoOperacion<PaginaVentasVm>> ListarAsync(int pagina, int tamanoPagina, string? estado, CancellationToken ct) =>
        RespuestaGateway.Enviar<PaginaVentasVm>(
            http,
            HttpMethod.Get,
            $"api/ventas?pagina={pagina}&tamanoPagina={tamanoPagina}&estado={Uri.EscapeDataString(estado ?? "")}",
            null,
            ct);

    public Task<ResultadoOperacion<VentaDetalleVm>> ObtenerAsync(int id, CancellationToken ct) =>
        RespuestaGateway.Enviar<VentaDetalleVm>(http, HttpMethod.Get, $"api/ventas/{id}", null, ct);

    public Task<ResultadoOperacion<DescuentoEstimadoVm>> DescuentoEstimadoAsync(decimal subtotal, CancellationToken ct) =>
        RespuestaGateway.Enviar<DescuentoEstimadoVm>(
            http,
            HttpMethod.Get,
            FormattableString.Invariant($"api/ventas/descuento-estimado?subtotal={subtotal}"),
            null,
            ct);

    public Task<ResultadoOperacion<VentaAnuladaVm>> AnularAsync(int id, string motivo, CancellationToken ct) =>
        RespuestaGateway.Enviar<VentaAnuladaVm>(http, HttpMethod.Post, $"api/ventas/{id}/anular", new AnularVentaVm(motivo), ct);
}