using PuntoMarket.Ventas.Domain;
using PuntoMarket.Ventas.Domain.Descuentos;
using Xunit;

namespace PuntoMarket.Ventas.Tests.Domain;

public class VentaTests
{
    private const int IdCliente = 4;
    private const string NitCi = "1234567";
    private const string RazonSocial = "Juan Pérez";
    private const string Usuario = "jperez";
    private const string Motivo = "Error de digitación";

    private static readonly DateTime Instante = new(2026, 12, 8, 14, 30, 0, DateTimeKind.Utc);

    private static IReadOnlyList<NuevaLineaVenta> UnaLinea() =>
        [new NuevaLineaVenta(3, "Arroz 1 kg", 2, 9.50m)];

    private static Result<Venta> Crear(
        IReadOnlyList<NuevaLineaVenta>? lineas = null,
        IEstrategiaDescuento? estrategia = null,
        int idCliente = IdCliente,
        string? nitCi = NitCi,
        string? razonSocial = RazonSocial,
        string? usuario = Usuario) =>
        Venta.Crear(idCliente, nitCi, razonSocial, lineas ?? UnaLinea(),
            estrategia ?? new DescuentoPreferencial(), usuario, Instante);

    private static Venta Confirmada()
    {
        var venta = Crear().Value;
        venta.Confirmar(Usuario, Instante);
        return venta;
    }

    [Fact]
    public void Una_venta_nueva_nace_pendiente_con_sus_totales_y_su_auditoria()
    {
        var resultado = Crear();

        Assert.True(resultado.IsOk);
        var venta = resultado.Value;
        Assert.Equal(EstadoVenta.Pendiente, venta.Estado);
        Assert.Equal(19.00m, venta.Subtotal);
        Assert.Equal(0.95m, venta.Descuento);
        Assert.Equal(18.05m, venta.Total);
        Assert.Equal(IdCliente, venta.IdCliente);
        Assert.Equal(NitCi, venta.NitCiCliente);
        Assert.Equal(RazonSocial, venta.RazonSocialCliente);
        Assert.Equal(Instante, venta.Fecha);
        Assert.Equal(Usuario, venta.UsuarioCreacion);
        Assert.Equal(Instante, venta.FechaCreacion);
        Assert.Null(venta.UsuarioModificacion);
        Assert.Null(venta.FechaModificacion);
        Assert.Null(venta.MotivoAnulacion);
        Assert.StartsWith("V-20261208-103000-", venta.NroComprobante, StringComparison.Ordinal);
    }

    [Fact]
    public void El_subtotal_de_cada_linea_es_el_producto_exacto_de_cantidad_por_precio()
    {
        var venta = Crear([new NuevaLineaVenta(3, "Arroz 1 kg", 3, 9.50m)]).Value;

        var linea = Assert.Single(venta.Lineas);
        Assert.Equal(28.50m, linea.Subtotal);
        Assert.Equal(28.50m, venta.Subtotal);
    }

    [Fact]
    public void Suma_todas_las_lineas_en_el_subtotal()
    {
        var venta = Crear(
        [
            new NuevaLineaVenta(3, "Arroz 1 kg", 2, 9.50m),
            new NuevaLineaVenta(7, "Azúcar 1 kg", 1, 7.00m)
        ]).Value;

        Assert.Equal(26.00m, venta.Subtotal);
        Assert.Equal(1.30m, venta.Descuento);
        Assert.Equal(24.70m, venta.Total);
    }

    [Fact]
    public void El_cliente_generico_no_recibe_descuento()
    {
        var venta = Crear(estrategia: new SinDescuento()).Value;

        Assert.Equal(decimal.Zero, venta.Descuento);
        Assert.Equal(venta.Subtotal, venta.Total);
    }

    [Fact]
    public void Recorta_y_normaliza_los_textos_del_cliente_y_de_las_lineas()
    {
        var venta = Crear(
            [new NuevaLineaVenta(3, "  Arroz   1 kg  ", 2, 9.50m)],
            nitCi: "  1234567  ",
            razonSocial: "  Juan   Pérez  ").Value;

        Assert.Equal("1234567", venta.NitCiCliente);
        Assert.Equal("Juan Pérez", venta.RazonSocialCliente);
        Assert.Equal("Arroz 1 kg", Assert.Single(venta.Lineas).Descripcion);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Rechaza_un_cliente_sin_identificador(int idCliente)
    {
        var resultado = Crear(idCliente: idCliente);

        Assert.True(resultado.IsFail);
        Assert.Null(resultado.Value);
    }

    [Theory]
    [InlineData(null, RazonSocial, Usuario)]
    [InlineData("   ", RazonSocial, Usuario)]
    [InlineData(NitCi, null, Usuario)]
    [InlineData(NitCi, "   ", Usuario)]
    [InlineData(NitCi, RazonSocial, null)]
    [InlineData(NitCi, RazonSocial, "   ")]
    public void Rechaza_los_datos_obligatorios_vacios(string? nitCi, string? razonSocial, string? usuario)
    {
        var resultado = Crear(nitCi: nitCi, razonSocial: razonSocial, usuario: usuario);

        Assert.True(resultado.IsFail);
        Assert.NotEmpty(resultado.Error);
    }

    [Fact]
    public void Rechaza_una_venta_sin_lineas()
    {
        Assert.Equal(ValidacionesVenta.SinLineas, Crear([]).Error);
    }

    [Fact]
    public void Rechaza_el_mismo_producto_repetido_en_dos_lineas()
    {
        var resultado = Crear(
        [
            new NuevaLineaVenta(3, "Arroz 1 kg", 2, 9.50m),
            new NuevaLineaVenta(3, "Arroz 1 kg", 1, 9.50m)
        ]);

        Assert.Equal(ValidacionesVenta.ProductoRepetido, resultado.Error);
    }

    [Theory]
    [InlineData(0, 3, "Arroz 1 kg", 9.50)]
    [InlineData(3, 0, "Arroz 1 kg", 9.50)]
    [InlineData(3, -2, "Arroz 1 kg", 9.50)]
    [InlineData(3, 2, "   ", 9.50)]
    [InlineData(3, 2, null, 9.50)]
    [InlineData(3, 2, "Arroz 1 kg", -0.01)]
    public void Rechaza_una_linea_invalida(int productoId, int cantidad, string? descripcion, decimal precio)
    {
        var resultado = Crear([new NuevaLineaVenta(productoId, descripcion, cantidad, precio)]);

        Assert.True(resultado.IsFail);
        Assert.NotEmpty(resultado.Error);
    }

    [Fact]
    public void Acepta_un_precio_unitario_en_cero()
    {
        var resultado = Crear([new NuevaLineaVenta(3, "Promoción", 1, decimal.Zero)]);

        Assert.True(resultado.IsOk);
        Assert.Equal(decimal.Zero, resultado.Value.Total);
    }

    [Fact]
    public void No_acepta_una_estrategia_nula_porque_es_un_fallo_tecnico()
    {
        Assert.Throws<ArgumentNullException>(() =>
            Venta.Crear(IdCliente, NitCi, RazonSocial, UnaLinea(), null!, Usuario, Instante));
    }

    [Fact]
    public void Confirmar_desde_pendiente_registra_la_modificacion()
    {
        var venta = Crear().Value;
        var despues = Instante.AddMinutes(1);

        var resultado = venta.Confirmar(Usuario, despues);

        Assert.True(resultado.IsOk);
        Assert.Equal(EstadoVenta.Confirmada, venta.Estado);
        Assert.Equal(Usuario, venta.UsuarioModificacion);
        Assert.Equal(despues, venta.FechaModificacion);
    }

    [Fact]
    public void Cancelar_desde_pendiente_registra_la_modificacion()
    {
        var venta = Crear().Value;

        var resultado = venta.Cancelar(Usuario, Instante);

        Assert.True(resultado.IsOk);
        Assert.Equal(EstadoVenta.Cancelada, venta.Estado);
        Assert.Equal(Usuario, venta.UsuarioModificacion);
    }

    [Fact]
    public void No_se_puede_confirmar_una_venta_que_ya_no_esta_pendiente()
    {
        var venta = Confirmada();

        var resultado = venta.Confirmar(Usuario, Instante);

        Assert.True(resultado.IsFail);
        Assert.Equal(Venta.SoloPendienteSeConfirma, resultado.Error);
        Assert.Equal(EstadoVenta.Confirmada, venta.Estado);
    }

    [Fact]
    public void No_se_puede_cancelar_una_venta_confirmada()
    {
        var venta = Confirmada();

        var resultado = venta.Cancelar(Usuario, Instante);

        Assert.True(resultado.IsFail);
        Assert.Equal(Venta.SoloPendienteSeCancela, resultado.Error);
        Assert.Equal(EstadoVenta.Confirmada, venta.Estado);
    }

    [Fact]
    public void Anular_una_venta_confirmada_guarda_el_motivo_el_usuario_y_la_fecha()
    {
        var venta = Confirmada();
        var despues = Instante.AddHours(2);

        var resultado = venta.Anular($"  {Motivo}  ", Usuario, despues);

        Assert.True(resultado.IsOk);
        Assert.Equal(EstadoVenta.Anulada, venta.Estado);
        Assert.Equal(Motivo, venta.MotivoAnulacion);
        Assert.Equal(Usuario, venta.UsuarioAnulacion);
        Assert.Equal(despues, venta.FechaAnulacion);
        Assert.Equal(despues, venta.FechaModificacion);
    }

    [Fact]
    public void No_se_puede_anular_una_venta_pendiente()
    {
        var venta = Crear().Value;

        var resultado = venta.Anular(Motivo, Usuario, Instante);

        Assert.True(resultado.IsFail);
        Assert.Equal(Venta.SoloConfirmadaSeAnula, resultado.Error);
        Assert.Equal(EstadoVenta.Pendiente, venta.Estado);
    }

    [Fact]
    public void No_se_puede_anular_dos_veces()
    {
        var venta = Confirmada();
        venta.Anular(Motivo, Usuario, Instante);

        var resultado = venta.Anular(Motivo, Usuario, Instante);

        Assert.Equal(Venta.SoloConfirmadaSeAnula, resultado.Error);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Anular_exige_un_motivo_con_contenido(string? motivo)
    {
        var venta = Confirmada();

        var resultado = venta.Anular(motivo, Usuario, Instante);

        Assert.True(resultado.IsFail);
        Assert.Equal(EstadoVenta.Confirmada, venta.Estado);
        Assert.Null(venta.MotivoAnulacion);
    }

    [Fact]
    public void Anular_rechaza_un_motivo_mas_largo_que_la_columna()
    {
        var venta = Confirmada();
        var largo = new string('a', ValidacionesVenta.LongitudMaximaMotivo + 1);

        Assert.True(venta.Anular(largo, Usuario, Instante).IsFail);
    }

    [Fact]
    public void Las_transiciones_exigen_el_usuario_de_la_operacion()
    {
        var pendiente = Crear().Value;
        var confirmada = Confirmada();

        Assert.True(pendiente.Confirmar("   ", Instante).IsFail);
        Assert.True(pendiente.Cancelar(null, Instante).IsFail);
        Assert.True(confirmada.Anular(Motivo, "   ", Instante).IsFail);
    }

    [Fact]
    public void Reconstruir_devuelve_la_venta_tal_como_esta_en_la_base_sin_recalcular()
    {
        var lineas = new List<DetalleVenta> { DetalleVenta.Reconstruir(3, "Arroz 1 kg", 2, 9.50m) };

        var venta = Venta.Reconstruir(12, "V-20261208-103000-0421", IdCliente, NitCi, RazonSocial,
            Instante, 100.00m, 90.00m, EstadoVenta.Anulada, Motivo, Usuario, Instante,
            Usuario, Instante, Usuario, Instante, lineas);

        Assert.Equal(12, venta.Id);
        Assert.Equal(100.00m, venta.Subtotal);
        Assert.Equal(90.00m, venta.Descuento);
        Assert.Equal(10.00m, venta.Total);
        Assert.Equal(EstadoVenta.Anulada, venta.Estado);
        Assert.Equal(Motivo, venta.MotivoAnulacion);
        Assert.Single(venta.Lineas);
    }

    [Fact]
    public void Reconstruir_copia_las_lineas_para_que_nadie_las_cambie_por_fuera()
    {
        var lineas = new List<DetalleVenta> { DetalleVenta.Reconstruir(3, "Arroz 1 kg", 2, 9.50m) };

        var venta = Venta.Reconstruir(12, "V-20261208-103000-0421", IdCliente, NitCi, RazonSocial,
            Instante, 19.00m, 0.95m, EstadoVenta.Confirmada, null, null, null,
            Usuario, Instante, null, null, lineas);
        lineas.Add(DetalleVenta.Reconstruir(7, "Azúcar 1 kg", 1, 7.00m));

        Assert.Single(venta.Lineas);
    }
}
