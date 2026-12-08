using PuntoMarket.Frontend.Catalogos;
using PuntoMarket.Frontend.Ventas;

namespace PuntoMarket.Frontend.Reportes;

public sealed class ReportesApiClientFalso : IReportesApiClient
{
    public Task<ResultadoOperacion<ComprobanteGeneradoVm>> GenerarComprobanteAsync(int ventaId, CancellationToken ct) =>
        Task.FromResult(new ResultadoOperacion<ComprobanteGeneradoVm>(
            true,
            200,
            new ComprobanteGeneradoVm(ventaId, $"V-{DateTime.UtcNow:yyyyMMdd}-{ventaId:D4}"),
            null));

    public Task<ResultadoOperacion<string>> ObtenerComprobanteHtmlAsync(int ventaId, CancellationToken ct)
    {
        var nro = $"V-{DateTime.UtcNow:yyyyMMdd}-{ventaId:D4}";
        var html = $"""
            <article class="comprobante-imprimible">
                <header>
                    <h2>COMPROBANTE DE VENTA</h2>
                    <p><strong>N.º de comprobante:</strong> {nro}</p>
                    <p><strong>Fecha:</strong> {DateTime.Now:dd/MM/yyyy HH:mm}</p>
                    <p><strong>CI/NIT:</strong> 1234567 &nbsp;|&nbsp; <strong>Razón social:</strong> JUAN PÉREZ</p>
                </header>
                <table class="table table-bordered mt-3">
                    <thead>
                        <tr>
                            <th>Cantidad</th>
                            <th>Descripción</th>
                            <th>Precio unitario (Bs.)</th>
                            <th>Importe (Bs.)</th>
                        </tr>
                    </thead>
                    <tbody>
                        <tr><td>2</td><td>Arroz 1 kg</td><td>9,50</td><td>19,00</td></tr>
                        <tr><td>1</td><td>Aceite 900 ml</td><td>14,00</td><td>14,00</td></tr>
                    </tbody>
                </table>
                <div class="text-end mt-3">
                    <p><strong>Subtotal:</strong> Bs. 33,00</p>
                    <p><strong>Descuento:</strong> Bs. 1,65</p>
                    <p class="fs-5"><strong>Total:</strong> Bs. 31,35</p>
                </div>
            </article>
            """;

        return Task.FromResult(new ResultadoOperacion<string>(true, 200, html, null));
    }

    public Task<ResultadoOperacion<ListaVentasReporteVm>> ListarVentasAsync(
        FiltroListaVentas filtro, int pagina, int tamanoPagina, CancellationToken ct)
    {
        var baseFecha = DateTime.UtcNow;
        var todas = new List<VentaResumenVm>
        {
            new(1, "V-20261207-0001", baseFecha.AddHours(-5), 1, "JUAN PÉREZ", 31.35m, "Confirmada", "cajero1"),
            new(2, "V-20261207-0002", baseFecha.AddHours(-3), 2, "MARÍA LÓPEZ", 19.95m, "Confirmada", "cajero1"),
            new(3, "V-20261207-0003", baseFecha.AddHours(-1), 3, "CARLOS MAMANI", 45.00m, "Confirmada", "admin"),
            new(4, "V-20261207-0004", baseFecha.AddMinutes(-25), 1, "JUAN PÉREZ", 12.50m, "Confirmada", "cajero2")
        };

        var pag = Math.Max(1, pagina);
        var tam = Math.Max(1, tamanoPagina);
        var ordenadas = todas.OrderByDescending(venta => venta.Fecha).ToList();
        var items = ordenadas.Skip((pag - 1) * tam).Take(tam).ToList();
        var totalPaginas = Math.Max(1, (int)Math.Ceiling(todas.Count / (double)tam));

        return Task.FromResult(new ResultadoOperacion<ListaVentasReporteVm>(
            true,
            200,
            new ListaVentasReporteVm(items, pag, tam, todas.Count, totalPaginas),
            null));
    }

    public Task<ResultadoOperacion<VentasPorCategoriaVm>> VentasPorCategoriaAsync(
        FiltroVentasPorCategoria filtro, CancellationToken ct) =>
        Task.FromResult(new ResultadoOperacion<VentasPorCategoriaVm>(true, 200, new VentasPorCategoriaVm(
            171.00m, 18,
            [new("Abarrotes", 18, 171.00m, 100m)],
            [new(new DateOnly(2026, 12, 7), 171.00m)],
            [new("Arroz 1 kg", "Abarrotes", 18, 171.00m)],
            ["Abarrotes"],
            "Abarrotes"), null));

    public Task<ResultadoOperacion<PdfReporte>> PdfListaVentasAsync(FiltroListaVentas filtro, CancellationToken ct) =>
        PdfDeEjemplo("lista-ventas.pdf");

    public Task<ResultadoOperacion<PdfReporte>> PdfVentasPorCategoriaAsync(
        FiltroVentasPorCategoria filtro, CancellationToken ct) =>
        PdfDeEjemplo("ventas-por-categoria.pdf");

    private static Task<ResultadoOperacion<PdfReporte>> PdfDeEjemplo(string nombre) =>
        Task.FromResult(new ResultadoOperacion<PdfReporte>(true, 200, new PdfReporte("%PDF-1.7"u8.ToArray(), nombre), null));

    public string UrlComprobante(int ventaId) => $"/Reportes/Comprobante?ventaId={ventaId}";
}