using PuntoMarket.Ventas.Application.Dtos;
using PuntoMarket.Ventas.Application.UseCases;
using PuntoMarket.Ventas.Domain;
using PuntoMarket.Ventas.Tests.Aplicacion.Dobles;
using Xunit;

namespace PuntoMarket.Ventas.Tests.Aplicacion;

public class ConsultarVentasTests
{
    private static (ConsultarVentas Caso, RepositorioVentasFalso Repositorio) Preparar(Venta? venta = null)
    {
        var repositorio = new RepositorioVentasFalso { VentaEncontrada = venta };
        return (new ConsultarVentas(repositorio), repositorio);
    }

    [Fact]
    public async Task Lista_delegando_la_consulta_al_repositorio()
    {
        var (caso, repositorio) = Preparar();
        var pagina = new PaginaResultado<VentaResumenDto>(
            [new VentaResumenDto(VentasDePrueba.VentaId, VentasDePrueba.NroComprobante, VentasDePrueba.Instante,
                VentasDePrueba.IdCliente, VentasDePrueba.RazonSocial, 18.05m,
                nameof(EstadoVenta.Confirmada), VentasDePrueba.Usuario)],
            1, 10, 1, 1);
        repositorio.Pagina = pagina;
        var consulta = new ListarVentasQuery(Pagina: 2, TamanoPagina: 5, Estado: nameof(EstadoVenta.Confirmada));

        var resultado = await caso.ListarAsync(consulta, CancellationToken.None);

        Assert.True(resultado.IsOk);
        Assert.Same(pagina, resultado.Value);
        Assert.Equal(consulta, Assert.Single(repositorio.Consultas));
    }

    [Fact]
    public async Task Lista_sin_resultados_devuelve_una_pagina_vacia_y_no_un_fallo()
    {
        var (caso, _) = Preparar();

        var resultado = await caso.ListarAsync(new ListarVentasQuery(), CancellationToken.None);

        Assert.True(resultado.IsOk);
        Assert.Empty(resultado.Value.Items);
    }

    [Fact]
    public async Task Obtener_devuelve_el_detalle_completo_de_la_venta()
    {
        var (caso, repositorio) = Preparar(VentasDePrueba.Con(EstadoVenta.Confirmada));

        var resultado = await caso.ObtenerAsync(VentasDePrueba.VentaId, CancellationToken.None);

        Assert.True(resultado.IsOk);
        var detalle = resultado.Value;
        Assert.Equal(VentasDePrueba.VentaId, detalle.Id);
        Assert.Equal(VentasDePrueba.NroComprobante, detalle.NroComprobante);
        Assert.Equal(VentasDePrueba.Instante, detalle.Fecha);
        Assert.Equal(VentasDePrueba.IdCliente, detalle.IdCliente);
        Assert.Equal(VentasDePrueba.RazonSocial, detalle.RazonSocialCliente);
        Assert.Equal(19.00m, detalle.Subtotal);
        Assert.Equal(0.95m, detalle.Descuento);
        Assert.Equal(18.05m, detalle.Total);
        Assert.Equal(nameof(EstadoVenta.Confirmada), detalle.Estado);
        Assert.Equal(VentasDePrueba.Usuario, detalle.Usuario);
        Assert.Null(detalle.MotivoAnulacion);
        Assert.False(string.IsNullOrWhiteSpace(detalle.NitCiCliente));
        Assert.Null(detalle.UsuarioAnulacion);
        Assert.Null(detalle.FechaAnulacion);
        Assert.Equal(VentasDePrueba.VentaId, Assert.Single(repositorio.IdsConsultados));
    }

    [Fact]
    public async Task El_detalle_de_una_venta_anulada_dice_quien_y_cuando_la_anulo()
    {
        var anuladaEn = VentasDePrueba.Instante.AddHours(1);
        var (caso, _) = Preparar(Venta.Reconstruir(VentasDePrueba.VentaId, VentasDePrueba.NroComprobante,
            VentasDePrueba.IdCliente, VentasDePrueba.NitCi, VentasDePrueba.RazonSocial, VentasDePrueba.Instante,
            19.00m, 0.95m, EstadoVenta.Anulada, "Error de cobro.", "admin", anuladaEn, VentasDePrueba.Usuario,
            VentasDePrueba.Instante, null, null, [DetalleVenta.Reconstruir(3, "Arroz 1 kg", 2, 9.50m)]));

        var resultado = await caso.ObtenerAsync(VentasDePrueba.VentaId, CancellationToken.None);

        Assert.Equal("admin", resultado.Value.UsuarioAnulacion);
        Assert.Equal(anuladaEn, resultado.Value.FechaAnulacion);
    }

    [Fact]
    public async Task El_detalle_incluye_las_lineas_con_su_subtotal()
    {
        var (caso, _) = Preparar(VentasDePrueba.Con(EstadoVenta.Confirmada));

        var resultado = await caso.ObtenerAsync(VentasDePrueba.VentaId, CancellationToken.None);

        var linea = Assert.Single(resultado.Value.Lineas);
        Assert.Equal(3, linea.ProductoId);
        Assert.Equal("Arroz 1 kg", linea.Descripcion);
        Assert.Equal(2, linea.Cantidad);
        Assert.Equal(9.50m, linea.PrecioUnitario);
        Assert.Equal(19.00m, linea.Subtotal);
    }

    [Theory]
    [InlineData(EstadoVenta.Pendiente)]
    [InlineData(EstadoVenta.Confirmada)]
    [InlineData(EstadoVenta.Anulada)]
    [InlineData(EstadoVenta.Cancelada)]
    public async Task El_estado_viaja_con_el_nombre_del_contrato(EstadoVenta estado)
    {
        var (caso, _) = Preparar(VentasDePrueba.Con(estado));

        var resultado = await caso.ObtenerAsync(VentasDePrueba.VentaId, CancellationToken.None);

        Assert.Equal(estado.ToString(), resultado.Value.Estado);
    }

    [Fact]
    public async Task Obtener_una_venta_que_no_existe_avisa_con_su_mensaje()
    {
        var (caso, _) = Preparar();

        var resultado = await caso.ObtenerAsync(99, CancellationToken.None);

        Assert.True(resultado.IsFail);
        Assert.Equal(ErrorType.NoEncontrado, resultado.ErrorType);
        Assert.Equal(MensajesDeVenta.VentaNoEncontrada, resultado.Error);
        Assert.Null(resultado.Value);
    }
}
