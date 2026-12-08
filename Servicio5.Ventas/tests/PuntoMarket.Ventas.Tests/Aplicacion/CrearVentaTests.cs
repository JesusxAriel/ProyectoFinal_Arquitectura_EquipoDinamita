using PuntoMarket.Ventas.Application.Eventos;
using PuntoMarket.Ventas.Application.Ports;
using PuntoMarket.Ventas.Application.UseCases;
using PuntoMarket.Ventas.Domain;
using PuntoMarket.Ventas.Tests.Aplicacion.Dobles;
using Xunit;

namespace PuntoMarket.Ventas.Tests.Aplicacion;

public class CrearVentaTests
{
    private static CrearVentaCommand Comando(IReadOnlyList<LineaVentaCommand>? lineas = null) =>
        new(VentasDePrueba.IdCliente, lineas ?? [new LineaVentaCommand(3, "Arroz 1 kg", 2, 9.50m)]);

    private sealed record Escenario(
        CrearVenta Caso,
        RepositorioVentasFalso Repositorio,
        ClientesFalso Clientes,
        BitacoraFalsa Bitacora,
        PublicadorDeVentasFalso Publicador);

    private static Escenario Preparar()
    {
        var repositorio = new RepositorioVentasFalso();
        var clientes = new ClientesFalso();
        var bitacora = new BitacoraFalsa();
        var publicador = new PublicadorDeVentasFalso();

        return new Escenario(
            new CrearVenta(repositorio, clientes, bitacora, publicador, new RelojFijo()),
            repositorio, clientes, bitacora, publicador);
    }

    [Fact]
    public async Task Registra_la_venta_pendiente_y_devuelve_su_comprobante()
    {
        var escenario = Preparar();

        var resultado = await escenario.Caso.EjecutarAsync(Comando(), VentasDePrueba.Usuario, CancellationToken.None);

        Assert.True(resultado.IsOk);
        Assert.Equal(VentasDePrueba.VentaId, resultado.Value.VentaId);
        Assert.Equal(nameof(EstadoVenta.Pendiente), resultado.Value.Estado);

        var guardada = Assert.Single(escenario.Repositorio.Creadas);
        Assert.Equal(EstadoVenta.Pendiente, guardada.Estado);
        Assert.Equal(resultado.Value.NroComprobante, guardada.NroComprobante);
        Assert.Equal(VentasDePrueba.Usuario, guardada.UsuarioCreacion);
        Assert.Equal(VentasDePrueba.Instante, guardada.Fecha);
    }

    [Fact]
    public async Task Guarda_la_foto_del_cliente_en_la_venta()
    {
        var escenario = Preparar();

        await escenario.Caso.EjecutarAsync(Comando(), VentasDePrueba.Usuario, CancellationToken.None);

        var guardada = Assert.Single(escenario.Repositorio.Creadas);
        Assert.Equal(VentasDePrueba.IdCliente, guardada.IdCliente);
        Assert.Equal(VentasDePrueba.NitCi, guardada.NitCiCliente);
        Assert.Equal(VentasDePrueba.RazonSocial, guardada.RazonSocialCliente);
        Assert.Equal(VentasDePrueba.IdCliente, Assert.Single(escenario.Clientes.Consultados));
    }

    [Theory]
    [InlineData(199.99, 0, false)]
    [InlineData(199.99, 0, true)]
    [InlineData(200.00, 6.00, false)]
    [InlineData(200.00, 6.00, true)]
    [InlineData(499.99, 15.00, false)]
    [InlineData(499.99, 15.00, true)]
    [InlineData(500.00, 25.00, false)]
    [InlineData(500.00, 25.00, true)]
    public async Task Aplica_el_descuento_por_volumen_igual_a_cualquier_cliente(
        decimal precio, decimal descuento, bool esGenerico)
    {
        var escenario = Preparar();
        escenario.Clientes.Resultado = Result<ClienteInfo>.Ok(
            new ClienteInfo(VentasDePrueba.IdCliente, VentasDePrueba.NitCi, VentasDePrueba.RazonSocial, esGenerico));

        await escenario.Caso.EjecutarAsync(
            Comando([new LineaVentaCommand(3, "Arroz 1 kg", 1, precio)]), VentasDePrueba.Usuario, CancellationToken.None);

        var guardada = Assert.Single(escenario.Repositorio.Creadas);
        Assert.Equal(precio, guardada.Subtotal);
        Assert.Equal(descuento, guardada.Descuento);
        Assert.Equal(precio - descuento, guardada.Total);
    }

    [Fact]
    public async Task El_tramo_se_decide_con_la_suma_de_todas_las_lineas()
    {
        var escenario = Preparar();

        await escenario.Caso.EjecutarAsync(
            Comando([new LineaVentaCommand(3, "Arroz 1 kg", 20, 12.50m), new LineaVentaCommand(7, "Azúcar 1 kg", 25, 10.00m)]),
            VentasDePrueba.Usuario, CancellationToken.None);

        var guardada = Assert.Single(escenario.Repositorio.Creadas);
        Assert.Equal(500.00m, guardada.Subtotal);
        Assert.Equal(25.00m, guardada.Descuento);
    }

    [Fact]
    public async Task Publica_venta_creada_con_las_lineas_para_que_productos_descuente()
    {
        var escenario = Preparar();

        await escenario.Caso.EjecutarAsync(
            Comando([new LineaVentaCommand(3, "Arroz 1 kg", 2, 9.50m), new LineaVentaCommand(7, "Azúcar 1 kg", 1, 7.00m)]),
            VentasDePrueba.Usuario,
            CancellationToken.None);

        Assert.Equal([RoutingKeysDeVentas.VentaCreada], escenario.Publicador.RoutingKeys);
        var evento = escenario.Publicador.Unico<VentaCreadaEvento>();
        Assert.Equal(VentasDePrueba.VentaId, evento.VentaId);
        Assert.Equal(VentasDePrueba.Usuario, evento.Usuario);
        Assert.False(string.IsNullOrWhiteSpace(evento.MensajeId));
        Assert.Equal([(3, 2), (7, 1)], evento.Lineas.Select(linea => (linea.ProductoId, linea.Cantidad)));
    }

    [Fact]
    public async Task Cada_venta_publica_un_mensaje_con_identificador_distinto()
    {
        var escenario = Preparar();

        await escenario.Caso.EjecutarAsync(Comando(), VentasDePrueba.Usuario, CancellationToken.None);
        await escenario.Caso.EjecutarAsync(Comando(), VentasDePrueba.Usuario, CancellationToken.None);

        var mensajes = escenario.Publicador.Publicados
            .Select(publicado => ((VentaCreadaEvento)publicado.Evento).MensajeId)
            .ToArray();

        Assert.Equal(2, mensajes.Distinct().Count());
    }

    [Fact]
    public async Task Registra_en_la_bitacora_la_venta_y_la_solicitud_de_stock()
    {
        var escenario = Preparar();

        await escenario.Caso.EjecutarAsync(Comando(), VentasDePrueba.Usuario, CancellationToken.None);

        Assert.Equal([PasosDeLaSaga.VentaRegistrada, PasosDeLaSaga.StockSolicitado], escenario.Bitacora.Pasos);
        Assert.Collection(
            escenario.Bitacora.Registros,
            primero =>
            {
                Assert.Equal(EstadosDelPaso.Exitoso, primero.Estado);
                Assert.Equal(VentasDePrueba.Usuario, primero.Usuario);
                Assert.Equal(VentasDePrueba.VentaId, primero.VentaId);
            },
            segundo =>
            {
                Assert.Equal(EstadosDelPaso.Iniciado, segundo.Estado);
                Assert.Equal(VentasDePrueba.Usuario, segundo.Usuario);
            });
    }

    [Fact]
    public async Task Si_el_cliente_no_esta_disponible_no_guarda_ni_publica()
    {
        var escenario = Preparar();
        escenario.Clientes.Resultado = Result<ClienteInfo>.Fail("El cliente indicado no existe o está inactivo.");

        var resultado = await escenario.Caso.EjecutarAsync(Comando(), VentasDePrueba.Usuario, CancellationToken.None);

        Assert.True(resultado.IsFail);
        Assert.Equal("El cliente indicado no existe o está inactivo.", resultado.Error);
        Assert.Empty(escenario.Repositorio.Creadas);
        Assert.Empty(escenario.Publicador.Publicados);
        Assert.Empty(escenario.Bitacora.Registros);
    }

    [Theory]
    [InlineData(ErrorType.NoEncontrado)]
    [InlineData(ErrorType.Conflicto)]
    [InlineData(ErrorType.NoDisponible)]
    public async Task Conserva_el_tipo_de_error_que_informa_el_cliente(ErrorType tipo)
    {
        var escenario = Preparar();
        escenario.Clientes.Resultado = Result<ClienteInfo>.Fail("No se pudo validar al cliente.", tipo);

        var resultado = await escenario.Caso.EjecutarAsync(Comando(), VentasDePrueba.Usuario, CancellationToken.None);

        Assert.Equal(tipo, resultado.ErrorType);
    }

    [Theory]
    [InlineData(0, "Arroz 1 kg", 2, 9.50)]
    [InlineData(3, "   ", 2, 9.50)]
    [InlineData(3, "Arroz 1 kg", 0, 9.50)]
    [InlineData(3, "Arroz 1 kg", 2, -1)]
    public async Task Si_el_dominio_rechaza_la_linea_no_guarda_ni_publica(
        int productoId, string? descripcion, int cantidad, decimal precio)
    {
        var escenario = Preparar();

        var resultado = await escenario.Caso.EjecutarAsync(
            Comando([new LineaVentaCommand(productoId, descripcion!, cantidad, precio)]),
            VentasDePrueba.Usuario,
            CancellationToken.None);

        Assert.True(resultado.IsFail);
        Assert.Empty(escenario.Repositorio.Creadas);
        Assert.Empty(escenario.Publicador.Publicados);
    }

    [Fact]
    public async Task Rechaza_el_mismo_producto_repetido_porque_productos_no_suma_las_lineas()
    {
        var escenario = Preparar();

        var resultado = await escenario.Caso.EjecutarAsync(
            Comando([new LineaVentaCommand(3, "Arroz 1 kg", 2, 9.50m), new LineaVentaCommand(3, "Arroz 1 kg", 1, 9.50m)]),
            VentasDePrueba.Usuario,
            CancellationToken.None);

        Assert.Equal(ValidacionesVenta.ProductoRepetido, resultado.Error);
        Assert.Empty(escenario.Repositorio.Creadas);
    }

    [Fact]
    public async Task Si_el_repositorio_no_asigna_identificador_avisa_y_no_publica()
    {
        var escenario = Preparar();
        escenario.Repositorio.IdAsignado = 0;

        var resultado = await escenario.Caso.EjecutarAsync(Comando(), VentasDePrueba.Usuario, CancellationToken.None);

        Assert.True(resultado.IsFail);
        Assert.Equal(MensajesDeVenta.VentaNoGuardada, resultado.Error);
        Assert.Empty(escenario.Publicador.Publicados);
        Assert.Empty(escenario.Bitacora.Registros);
    }

    [Fact]
    public async Task Exige_el_usuario_de_la_operacion()
    {
        var escenario = Preparar();

        var resultado = await escenario.Caso.EjecutarAsync(Comando(), "   ", CancellationToken.None);

        Assert.True(resultado.IsFail);
        Assert.Empty(escenario.Repositorio.Creadas);
    }
}
