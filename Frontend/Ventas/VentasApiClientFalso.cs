using System.Collections.Concurrent;
using PuntoMarket.Frontend.Catalogos;

namespace PuntoMarket.Frontend.Ventas;

public sealed class VentasApiClientFalso : IVentasApiClient
{
    private sealed class RegistroVentaFalsa
    {
        public required VentaDetalleVm Detalle { get; set; }
        public int ConsultasPendientes { get; set; }
        public bool DebeCancelarPorStock { get; init; }
    }

    private readonly ConcurrentDictionary<int, RegistroVentaFalsa> _ventas = new();
    private int _ultimoId = 3;

    public VentasApiClientFalso()
    {
        var baseFecha = DateTime.UtcNow;
        Sembrar(1, "V-20261207-0001", baseFecha.AddHours(-4), 1, "JUAN PÉREZ", "Confirmada", "cajero1", null,
        [
            new(1, "Arroz 1 kg", 2, 9.50m, 19.00m),
            new(2, "Aceite 900 ml", 1, 14.00m, 14.00m)
        ]);
        Sembrar(2, "V-20261207-0002", baseFecha.AddHours(-2), 2, "MARÍA LÓPEZ", "Confirmada", "cajero1", null,
        [
            new(3, "Azúcar 1 kg", 3, 7.00m, 21.00m)
        ]);
        Sembrar(3, "V-20261207-0003", baseFecha.AddHours(-1), 1, "JUAN PÉREZ", "Anulada", "admin", "Error de digitación.",
        [
            new(1, "Arroz 1 kg", 1, 9.50m, 9.50m)
        ]);
    }

    private void Sembrar(int id, string nro, DateTime fecha, int idCliente, string cliente, string estado, string usuario, string? motivo, IReadOnlyList<LineaVentaDetalleVm> lineas)
    {
        var subtotal = lineas.Sum(l => l.Subtotal);
        _ventas[id] = new RegistroVentaFalsa
        {
            Detalle = new VentaDetalleVm(id, nro, fecha, idCliente, cliente, subtotal, 0m, subtotal, estado, usuario, motivo, lineas)
        };
    }

    public Task<ResultadoOperacion<VentaCreadaVm>> CrearAsync(CrearVentaVm venta, CancellationToken ct)
    {
        if (venta.IdCliente <= 0)
            return Task.FromResult(new ResultadoOperacion<VentaCreadaVm>(false, 400, null, "Seleccione un cliente válido."));

        if (venta.Lineas.Count == 0)
            return Task.FromResult(new ResultadoOperacion<VentaCreadaVm>(false, 400, null, "Agregue al menos un producto a la venta."));

        var id = Interlocked.Increment(ref _ultimoId);
        var nro = $"V-{DateTime.UtcNow:yyyyMMdd}-{id:D4}";
        var lineasDetalle = venta.Lineas
            .Select(l => new LineaVentaDetalleVm(l.ProductoId, l.Descripcion.Trim(), l.Cantidad, l.PrecioUnitario, l.Cantidad * l.PrecioUnitario))
            .ToList();

        var subtotal = lineasDetalle.Sum(l => l.Subtotal);
        var superaStock = venta.Lineas.Any(l => l.Cantidad > 50);

        _ventas[id] = new RegistroVentaFalsa
        {
            Detalle = new VentaDetalleVm(
                id,
                nro,
                DateTime.UtcNow,
                venta.IdCliente,
                $"Cliente #{venta.IdCliente}",
                subtotal,
                0m,
                subtotal,
                "Pendiente",
                "usuario.prueba",
                null,
                lineasDetalle),
            ConsultasPendientes = 0,
            DebeCancelarPorStock = superaStock
        };

        return Task.FromResult(new ResultadoOperacion<VentaCreadaVm>(true, 202, new VentaCreadaVm(id, nro, "Pendiente"), null));
    }

    public Task<ResultadoOperacion<PaginaVentasVm>> ListarAsync(int pagina, int tamanoPagina, string? estado, CancellationToken ct)
    {
        var query = _ventas.Values.Select(v => v.Detalle).AsEnumerable();
        if (!string.IsNullOrWhiteSpace(estado))
            query = query.Where(v => string.Equals(v.Estado, estado.Trim(), StringComparison.OrdinalIgnoreCase));

        var ordenados = query.OrderByDescending(v => v.Fecha).ToList();
        var total = ordenados.Count;
        var pag = Math.Max(1, pagina);
        var tam = Math.Max(1, tamanoPagina);
        var items = ordenados
            .Skip((pag - 1) * tam)
            .Take(tam)
            .Select(v => new VentaResumenVm(v.Id, v.NroComprobante, v.Fecha, v.IdCliente, v.RazonSocialCliente, v.Total, v.Estado, v.Usuario))
            .ToList();
        var totalPaginas = Math.Max(1, (int)Math.Ceiling(total / (double)tam));

        return Task.FromResult(new ResultadoOperacion<PaginaVentasVm>(true, 200, new PaginaVentasVm(items, pag, tam, total, totalPaginas), null));
    }

    public Task<ResultadoOperacion<VentaDetalleVm>> ObtenerAsync(int id, CancellationToken ct)
    {
        if (!_ventas.TryGetValue(id, out var registro))
            return Task.FromResult(new ResultadoOperacion<VentaDetalleVm>(false, 404, null, "No se encontró la venta solicitada."));

        if (registro.Detalle.Estado == "Pendiente")
        {
            registro.ConsultasPendientes++;
            if (registro.ConsultasPendientes >= 2)
            {
                registro.Detalle = registro.DebeCancelarPorStock
                    ? registro.Detalle with { Estado = "Cancelada", MotivoAnulacion = "Stock insuficiente para completar la venta." }
                    : registro.Detalle with { Estado = "Confirmada" };
            }
        }

        return Task.FromResult(new ResultadoOperacion<VentaDetalleVm>(true, 200, registro.Detalle, null));
    }

    public Task<ResultadoOperacion<VentaAnuladaVm>> AnularAsync(int id, string motivo, CancellationToken ct)
    {
        if (!_ventas.TryGetValue(id, out var registro))
            return Task.FromResult(new ResultadoOperacion<VentaAnuladaVm>(false, 404, null, "No se encontró la venta solicitada."));

        var motivoLimpio = (motivo ?? "").Trim();
        if (string.IsNullOrEmpty(motivoLimpio))
            return Task.FromResult(new ResultadoOperacion<VentaAnuladaVm>(false, 400, null, "El motivo de anulación es obligatorio."));

        if (registro.Detalle.Estado != "Confirmada")
            return Task.FromResult(new ResultadoOperacion<VentaAnuladaVm>(false, 409, null, "Solo se pueden anular ventas confirmadas."));

        registro.Detalle = registro.Detalle with { Estado = "Anulada", MotivoAnulacion = motivoLimpio };
        return Task.FromResult(new ResultadoOperacion<VentaAnuladaVm>(true, 202, new VentaAnuladaVm(id, "Anulada"), null));
    }
}