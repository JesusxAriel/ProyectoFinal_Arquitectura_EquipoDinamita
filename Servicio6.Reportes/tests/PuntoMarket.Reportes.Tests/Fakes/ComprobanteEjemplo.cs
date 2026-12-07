using PuntoMarket.Reportes.Domain;

namespace PuntoMarket.Reportes.Tests.Fakes;

/// <summary>Datos de ejemplo del contrato (docs/contratos/eventos.md) para las pruebas.</summary>
public static class ComprobanteEjemplo
{
    public static Comprobante Crear(int ventaId = 12, string nro = "V-20261208-0012", DateTime? fecha = null,
        string razonSocial = "Juan Pérez")
    {
        var resultado = Comprobante.Crear(ventaId, nro, fecha ?? new DateTime(2026, 12, 8, 10, 30, 0, DateTimeKind.Utc), "jperez",
            new ClienteComprobante(4, "1234567", razonSocial),
            [new LineaComprobante(3, "Arroz 1 kg", 2, 9.50m, 19.00m)], 19.00m, 0.95m, 18.05m);
        return resultado.IsOk ? resultado.Value : throw new InvalidOperationException(resultado.Error);
    }
}
