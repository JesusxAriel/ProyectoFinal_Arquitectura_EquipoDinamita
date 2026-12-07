using PuntoMarket.Reportes.Domain.Resumen;

namespace PuntoMarket.Reportes.Application.Ports.Consultas;

/// <summary>Lee de las tablas locales Comprobante y ComprobanteLinea (solo CONFIRMADA).</summary>
public interface IConsultaProductosMasVendidos
{
    /// <summary>Los productos con mayor monto vendido, de mayor a menor, hasta <paramref name="limite"/>.</summary>
    Task<IReadOnlyList<FilaDeProducto>> ConsultarAsync(int limite, CancellationToken cancelacion);
}
