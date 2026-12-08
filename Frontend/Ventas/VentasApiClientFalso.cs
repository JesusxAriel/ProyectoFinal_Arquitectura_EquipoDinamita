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
        public bool TransicionPendienteHabilitada { get; init; }
    }

    private readonly ConcurrentDictionary<int, RegistroVentaFalsa> _ventas = new();
    private int _ultimoId = 12;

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
        Sembrar(4, "V-20261207-0004", baseFecha.AddHours(-5), 3, "ANA GARCÍA", "Pendiente", "cajero2", null,
        [
            new(4, "Leche entera 1 l", 2, 8.50m, 17.00m)
        ]);
        Sembrar(5, "V-20261207-0005", baseFecha.AddHours(-6), 4, "PEDRO FLORES", "Pendiente", "cajero2", null,
        [
            new(5, "Fideos 500 g", 3, 5.00m, 15.00m)
        ]);
        Sembrar(6, "V-20261207-0006", baseFecha.AddHours(-7), 5, "LUCÍA ROJAS", "Pendiente", "cajero1", null,
        [
            new(6, "Harina 1 kg", 1, 7.50m, 7.50m)
        ]);
        Sembrar(7, "V-20261207-0007", baseFecha.AddHours(-8), 3, "ANA GARCÍA", "Confirmada", "cajero2", null,
        [
            new(7, "Café molido 250 g", 1, 22.00m, 22.00m)
        ]);
        Sembrar(8, "V-20261207-0008", baseFecha.AddHours(-9), 4, "PEDRO FLORES", "Anulada", "admin", "Producto duplicado.",
        [
            new(8, "Detergente 1 kg", 2, 18.00m, 36.00m)
        ], 1.00m);
        Sembrar(9, "V-20261207-0009", baseFecha.AddHours(-10), 5, "LUCÍA ROJAS", "Anulada", "admin", "El cliente desistió.",
        [
            new(9, "Galletas surtidas", 2, 6.50m, 13.00m)
        ]);
        Sembrar(10, "V-20261207-0010", baseFecha.AddHours(-11), 6, "CARLOS MENDOZA", "Cancelada", "sistema", "Stock insuficiente.",
        [
            new(10, "Aceite 5 l", 1, 58.00m, 58.00m)
        ]);
        Sembrar(11, "V-20261207-0011", baseFecha.AddHours(-12), 7, "ROSA VARGAS", "Cancelada", "sistema", "Stock insuficiente.",
        [
            new(11, "Arroz 5 kg", 2, 34.00m, 68.00m)
        ]);
        Sembrar(12, "V-20261207-0012", baseFecha.AddHours(-13), 8, "MIGUEL TORRES", "Cancelada", "sistema", "Stock insuficiente.",
        [
            new(12, "Azúcar 5 kg", 1, 31.00m, 31.00m)
        ]);
    }

    private void Sembrar(int id, string nro, DateTime fecha, int idCliente, string cliente, string estado, string usuario, string? motivo, IReadOnlyList<LineaVentaDetalleVm> lineas, decimal descuento = 0m)
    {
        var subtotal = lineas.Sum(l => l.Subtotal);
        _ventas[id] = new RegistroVentaFalsa
        {
            Detalle = new VentaDetalleVm(id, nro, fecha, idCliente, cliente, subtotal, descuento, subtotal - descuento, estado, usuario, motivo, lineas,
                $"{1000000 + idCliente}",
                estado == "Anulada" ? "admin" : null,
                estado == "Anulada" ? fecha.AddMinutes(5) : null)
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
            DebeCancelarPorStock = superaStock,
            TransicionPendienteHabilitada = true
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

        if (registro.TransicionPendienteHabilitada && registro.Detalle.Estado == "Pendiente")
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

    // La regla del descuento vive solo en Ventas.
    public Task<ResultadoOperacion<DescuentoEstimadoVm>> DescuentoEstimadoAsync(decimal subtotal, CancellationToken ct) =>
        Task.FromResult(new ResultadoOperacion<DescuentoEstimadoVm>(false, 503, null, "No se pudo calcular el descuento."));

    public Task<ResultadoOperacion<VentaAnuladaVm>> AnularAsync(int id, string motivo, CancellationToken ct)
    {
        if (!_ventas.TryGetValue(id, out var registro))
            return Task.FromResult(new ResultadoOperacion<VentaAnuladaVm>(false, 404, null, "No se encontró la venta solicitada."));

        var motivoLimpio = (motivo ?? "").Trim();
        if (string.IsNullOrEmpty(motivoLimpio))
            return Task.FromResult(new ResultadoOperacion<VentaAnuladaVm>(false, 400, null, "El motivo de anulación es obligatorio."));

        if (registro.Detalle.Estado != "Confirmada")
            return Task.FromResult(new ResultadoOperacion<VentaAnuladaVm>(false, 409, null, "Solo se pueden anular ventas confirmadas."));

        registro.Detalle = registro.Detalle with
        {
            Estado = "Anulada",
            MotivoAnulacion = motivoLimpio,
            UsuarioAnulacion = "usuario.prueba",
            FechaAnulacion = DateTime.UtcNow
        };
        return Task.FromResult(new ResultadoOperacion<VentaAnuladaVm>(true, 202, new VentaAnuladaVm(id, "Anulada"), null));
    }
}