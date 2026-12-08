using PuntoMarket.Reportes.Domain.Resumen;

namespace PuntoMarket.Reportes.Application.Ports.Consultas;

public interface IConsultaProductosMasVendidos
{
    Task<IReadOnlyList<FilaDeProducto>> ConsultarAsync(int limite, CancellationToken cancelacion);
}
