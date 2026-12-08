using PuntoMarket.Reportes.Application.Comprobantes;
using PuntoMarket.Reportes.Domain;
using PuntoMarket.Reportes.Tests.Fakes;
using Xunit;

namespace PuntoMarket.Reportes.Tests.Comprobantes;

public class ComprobanteServiceTests
{
    private readonly FakeComprobanteRepository _repositorio = new();
    private readonly ComprobanteService _servicio;

    public ComprobanteServiceTests() => _servicio = new ComprobanteService(_repositorio);

    [Fact]
    public async Task Arma_el_comprobante_con_los_datos_locales_el_total_en_letras_y_el_usuario()
    {
        await _repositorio.GuardarAsync(ComprobanteEjemplo.Crear(), CancellationToken.None);

        var dto = await _servicio.ObtenerAsync(12);

        Assert.NotNull(dto);
        Assert.Equal(12, dto.VentaId);
        Assert.Equal("V-20261208-0012", dto.NroComprobante);
        Assert.Equal("1234567", dto.NitCiCliente);
        Assert.Equal("Juan Pérez", dto.RazonSocialCliente);
        Assert.Equal(19.00m, dto.Subtotal);
        Assert.Equal(0.95m, dto.Descuento);
        Assert.Equal(18.05m, dto.Total);
        Assert.Equal("Son Dieciocho 05/100 Bolivianos", dto.TotalEnLetras);
        Assert.Equal("jperez", dto.UsuarioVenta);
        Assert.False(dto.EstaAnulada);
        Assert.Null(dto.MotivoAnulacion);
    }

    [Fact]
    public async Task Convierte_la_fecha_guardada_en_UTC_a_la_hora_de_Bolivia()
    {
        await _repositorio.GuardarAsync(ComprobanteEjemplo.Crear(fecha: new DateTime(2026, 12, 8, 2, 30, 0, DateTimeKind.Utc)), CancellationToken.None);

        var dto = await _servicio.ObtenerAsync(12);

        Assert.Equal(new DateTime(2026, 12, 7, 22, 30, 0), dto!.FechaVenta);
    }

    [Fact]
    public async Task Une_las_lineas_del_mismo_producto_y_precio()
    {
        var c = Comprobante.Crear(5, "V-1", DateTime.UtcNow, "jperez", new ClienteComprobante(1, "1", "Ana"),
            [new LineaComprobante(3, "Arroz 1 kg", 2, 9.5m, 19m), new LineaComprobante(3, "Arroz 1 kg", 1, 9.5m, 9.5m),
             new LineaComprobante(7, "Aceite 1 l", 1, 12m, 12m)], 40.5m, 0m, 40.5m).Value;
        await _repositorio.GuardarAsync(c, CancellationToken.None);

        var dto = await _servicio.ObtenerAsync(5);

        Assert.Equal(2, dto!.Lineas.Count);
        Assert.Equal(3, dto.Lineas[0].Cantidad);
        Assert.Equal(28.5m, dto.Lineas[0].Importe);
    }

    [Fact]
    public async Task Un_comprobante_anulado_lleva_la_marca_y_el_motivo()
    {
        var c = ComprobanteEjemplo.Crear();
        c.Anular("Error de digitación");
        await _repositorio.GuardarAsync(c, CancellationToken.None);

        var dto = await _servicio.ObtenerAsync(12);

        Assert.True(dto!.EstaAnulada);
        Assert.Equal("Error de digitación", dto.MotivoAnulacion);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    [InlineData(999)]
    public async Task Devuelve_null_si_la_venta_no_existe_o_el_identificador_no_es_valido(int ventaId)
    {
        Assert.Null(await _servicio.ObtenerAsync(ventaId));
        Assert.Null(await _servicio.GenerarAsync(ventaId, "mlopez"));
    }

    [Fact]
    public async Task Generar_devuelve_el_identificador_y_el_numero_de_comprobante()
    {
        await _repositorio.GuardarAsync(ComprobanteEjemplo.Crear(), CancellationToken.None);

        var generado = await _servicio.GenerarAsync(12, "mlopez");

        Assert.Equal(new ComprobanteGeneradoDto(12, "V-20261208-0012"), generado);
    }

    [Fact]
    public async Task Regenerar_registra_quien_lo_hizo_y_cuando_en_hora_de_Bolivia()
    {
        var comprobante = ComprobanteEjemplo.Crear();
        comprobante.RegistrarGeneracion("jperez", new DateTime(2026, 12, 8, 10, 30, 0, DateTimeKind.Utc));
        await _repositorio.GuardarAsync(comprobante, CancellationToken.None);
        var servicio = new ComprobanteService(_repositorio, new RelojFijo(new DateTime(2026, 12, 9, 2, 15, 0, DateTimeKind.Utc)));

        await servicio.GenerarAsync(12, "mlopez");
        var dto = await servicio.ObtenerAsync(12);

        Assert.Equal("mlopez", dto!.GeneradoPor);
        Assert.Equal(new DateTime(2026, 12, 8, 22, 15, 0), dto.GeneradoEn);
        Assert.Equal("jperez", dto.UsuarioVenta);
    }

    private sealed class RelojFijo(DateTime momento) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(momento);
    }

    [Fact]
    public async Task Un_total_fuera_del_rango_de_MontoEnLetras_no_rompe_el_comprobante()
    {
        var c = Comprobante.Crear(8, "V-8", DateTime.UtcNow, "jperez", new ClienteComprobante(1, "1", "Ana"),
            [new LineaComprobante(1, "Lote", 1, 2_000_000_000m, 2_000_000_000m)], 2_000_000_000m, 0m, 2_000_000_000m).Value;
        await _repositorio.GuardarAsync(c, CancellationToken.None);

        var dto = await _servicio.ObtenerAsync(8);

        Assert.Equal(string.Empty, dto!.TotalEnLetras);
    }
}
