namespace PuntoMarket.Reportes.Application.Comprobantes;

public interface IGeneradorComprobante
{
    string GenerarHtml(ComprobanteDto comprobante);
}
