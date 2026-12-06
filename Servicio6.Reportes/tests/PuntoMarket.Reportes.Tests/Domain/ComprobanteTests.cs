using PuntoMarket.Reportes.Domain;
using PuntoMarket.Reportes.Tests.Fakes;
using Xunit;

namespace PuntoMarket.Reportes.Tests.Domain;

public class ComprobanteTests
{
    private static readonly DateTime Fecha = new(2026, 12, 8, 10, 30, 0, DateTimeKind.Utc);
    private static readonly ClienteComprobante Cliente = new(4, "1234567", "Juan Pérez");
    private static readonly LineaComprobante[] Lineas = [new(3, "Arroz 1 kg", 2, 9.50m, 19.00m)];

    [Fact]
    public void Crear_con_datos_validos_queda_confirmado_y_sin_motivo()
    {
        var c = ComprobanteEjemplo.Crear();

        Assert.Equal(EstadoComprobante.Confirmada, c.Estado);
        Assert.Null(c.MotivoAnulacion);
        Assert.Equal(18.05m, c.Total);
        Assert.Single(c.Lineas);
    }

    [Fact]
    public void Crear_recorta_espacios_del_numero_usuario_y_cliente()
    {
        var r = Comprobante.Crear(12, "  V-1  ", Fecha, "  jperez ", new ClienteComprobante(4, " 123 ", "  Juan Pérez "), Lineas, 19m, 0m, 19m);

        Assert.True(r.IsOk);
        Assert.Equal("V-1", r.Value.NroComprobante);
        Assert.Equal("jperez", r.Value.Usuario);
        Assert.Equal("Juan Pérez", r.Value.Cliente.RazonSocial);
        Assert.Equal("123", r.Value.Cliente.NitCi);
    }

    [Theory]
    [InlineData(0, "V-1", "jperez")]
    [InlineData(12, " ", "jperez")]
    [InlineData(12, "V-1", "")]
    public void Crear_rechaza_identificador_numero_o_usuario_invalidos(int ventaId, string nro, string usuario)
    {
        var r = Comprobante.Crear(ventaId, nro, Fecha, usuario, Cliente, Lineas, 19m, 0m, 19m);

        Assert.True(r.IsFail);
        Assert.False(string.IsNullOrWhiteSpace(r.Error));
    }

    [Fact]
    public void Crear_rechaza_comprobante_sin_lineas()
    {
        Assert.True(Comprobante.Crear(12, "V-1", Fecha, "jperez", Cliente, [], 0m, 0m, 0m).IsFail);
        Assert.True(Comprobante.Crear(12, "V-1", Fecha, "jperez", Cliente, null, 0m, 0m, 0m).IsFail);
    }

    [Fact]
    public void Crear_rechaza_lineas_con_cantidad_cero_o_precio_negativo()
    {
        Assert.True(Comprobante.Crear(12, "V-1", Fecha, "jperez", Cliente, [new(3, "Arroz", 0, 9.5m, 0m)], 0m, 0m, 0m).IsFail);
        Assert.True(Comprobante.Crear(12, "V-1", Fecha, "jperez", Cliente, [new(3, "Arroz", 1, -1m, 0m)], 0m, 0m, 0m).IsFail);
    }

    [Fact]
    public void Crear_rechaza_montos_negativos_y_cliente_vacio()
    {
        Assert.True(Comprobante.Crear(12, "V-1", Fecha, "jperez", Cliente, Lineas, 19m, 0m, -1m).IsFail);
        Assert.True(Comprobante.Crear(12, "V-1", Fecha, "jperez", new ClienteComprobante(4, "", "Juan"), Lineas, 19m, 0m, 19m).IsFail);
        Assert.True(Comprobante.Crear(12, "V-1", Fecha, "jperez", null, Lineas, 19m, 0m, 19m).IsFail);
    }

    [Fact]
    public void Anular_cambia_el_estado_y_guarda_el_motivo_recortado()
    {
        var c = ComprobanteEjemplo.Crear();

        var r = c.Anular("  Error de digitación  ");

        Assert.True(r.IsOk);
        Assert.Equal(EstadoComprobante.Anulada, c.Estado);
        Assert.Equal("Error de digitación", c.MotivoAnulacion);
    }

    [Fact]
    public void Anular_sin_motivo_falla_y_no_cambia_el_estado()
    {
        var c = ComprobanteEjemplo.Crear();

        Assert.True(c.Anular("   ").IsFail);
        Assert.Equal(EstadoComprobante.Confirmada, c.Estado);
    }

    [Fact]
    public void Anular_dos_veces_conserva_el_primer_motivo()
    {
        var c = ComprobanteEjemplo.Crear();
        c.Anular("Primer motivo");

        var r = c.Anular("Segundo motivo");

        Assert.True(r.IsOk);
        Assert.Equal("Primer motivo", c.MotivoAnulacion);
    }

    [Fact]
    public void Anular_corta_motivos_mas_largos_que_la_columna()
    {
        var c = ComprobanteEjemplo.Crear();

        c.Anular(new string('x', 400));

        Assert.Equal(Comprobante.MotivoMaxLength, c.MotivoAnulacion!.Length);
    }
}
