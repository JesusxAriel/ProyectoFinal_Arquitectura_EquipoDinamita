using PuntoMarket.Reportes.Application.ListaVentas;
using PuntoMarket.Reportes.Application.VentasPorCategoria;

namespace PuntoMarket.Reportes.Application.Pdf;

public sealed record FirmaDeReporte(string Usuario, DateTime GeneradoEn);

public interface IGeneradorReportePdf
{
    byte[] ListaVentas(ReporteListaVentas reporte, FirmaDeReporte firma);

    byte[] VentasPorCategoria(VentasPorCategoriaDto reporte, FirmaDeReporte firma);
}
