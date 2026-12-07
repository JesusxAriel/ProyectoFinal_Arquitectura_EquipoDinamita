using PuntoMarket.Reportes.Application.Ports.Consultas;
using PuntoMarket.Reportes.Domain.Resumen;

namespace PuntoMarket.Reportes.Tests.Fakes;

/// <summary>Reemplaza las consultas MySQL del gráfico con listas en memoria.</summary>
public sealed class FakeConsultasResumen : IConsultaProductosMasVendidos, IConsultaTendenciaDeVentas
{
    public List<FilaDeProducto> Productos { get; } = [];
    public List<PuntoDeTendencia> Dias { get; } = [];
    public int? LimitePedido { get; private set; }

    public Task<IReadOnlyList<FilaDeProducto>> ConsultarAsync(int limite, CancellationToken cancelacion)
    {
        LimitePedido = limite;
        return Task.FromResult<IReadOnlyList<FilaDeProducto>>(Productos.ToList());
    }

    Task<IReadOnlyList<PuntoDeTendencia>> IConsultaTendenciaDeVentas.ConsultarAsync(CancellationToken cancelacion) =>
        Task.FromResult<IReadOnlyList<PuntoDeTendencia>>(Dias.ToList());
}
