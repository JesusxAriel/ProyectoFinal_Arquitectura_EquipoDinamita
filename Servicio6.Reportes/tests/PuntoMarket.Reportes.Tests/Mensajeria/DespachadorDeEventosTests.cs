using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using PuntoMarket.Reportes.Application.Mensajeria;
using PuntoMarket.Reportes.Application.Ports;
using PuntoMarket.Reportes.Domain;
using PuntoMarket.Reportes.Tests.Fakes;
using Xunit;

namespace PuntoMarket.Reportes.Tests.Mensajeria;

public class DespachadorDeEventosTests
{
    private const string Confirmada = """
        { "mensajeId": "11111111-1111-1111-1111-111111111111", "ventaId": 12, "usuario": "jperez", "nroComprobante": "V-20261208-0012",
          "fecha": "2026-12-08T10:30:00Z", "cliente": { "id": 4, "nitCi": "1234567", "razonSocial": "Juan Pérez" },
          "lineas": [ { "productoId": 3, "descripcion": "Arroz 1 kg", "cantidad": 2, "precioUnitario": 9.50, "subtotal": 19.00 } ],
          "subtotal": 19.00, "descuento": 0.95, "total": 18.05 }
        """;

    private const string Anulada = """
        { "mensajeId": "22222222-2222-2222-2222-222222222222", "ventaId": 12, "usuario": "jperez", "motivo": "Error de digitación",
          "lineas": [ { "productoId": 3, "cantidad": 2 } ] }
        """;

    private readonly FakeComprobanteRepository _comprobantes = new();
    private readonly FakeMensajesProcesadosRepository _procesados = new();

    private DespachadorDeEventos Crear(IComprobanteRepository? repositorio = null) =>
        new(new ManejadorEventosVenta(repositorio ?? _comprobantes, _procesados), NullLogger<DespachadorDeEventos>.Instance);

    private static byte[] Bytes(string texto) => Encoding.UTF8.GetBytes(texto);

    [Fact]
    public async Task Venta_confirmada_del_contrato_se_guarda_y_se_confirma()
    {
        var d = await Crear().DespacharAsync("venta.confirmada", Bytes(Confirmada), CancellationToken.None);

        Assert.Equal(DecisionMensaje.Confirmar, d);
        var c = await _comprobantes.ObtenerAsync(12, CancellationToken.None);
        Assert.Equal("V-20261208-0012", c!.NroComprobante);
        Assert.Equal(DateTimeKind.Utc, c.Fecha.Kind);
        Assert.Equal(new DateTime(2026, 12, 8, 10, 30, 0, DateTimeKind.Utc), c.Fecha);
        Assert.Equal(18.05m, c.Total);
    }

    [Fact]
    public async Task El_mismo_mensaje_publicado_dos_veces_no_duplica_y_se_confirma_ambas_veces()
    {
        var despachador = Crear();

        var primero = await despachador.DespacharAsync("venta.confirmada", Bytes(Confirmada), CancellationToken.None);
        var segundo = await despachador.DespacharAsync("venta.confirmada", Bytes(Confirmada), CancellationToken.None);

        Assert.Equal(DecisionMensaje.Confirmar, primero);
        Assert.Equal(DecisionMensaje.Confirmar, segundo);
        Assert.Equal(1, _comprobantes.VecesGuardado);
    }

    [Fact]
    public async Task Venta_anulada_del_contrato_marca_el_comprobante_como_anulado()
    {
        var despachador = Crear();
        await despachador.DespacharAsync("venta.confirmada", Bytes(Confirmada), CancellationToken.None);

        var d = await despachador.DespacharAsync("venta.anulada", Bytes(Anulada), CancellationToken.None);

        Assert.Equal(DecisionMensaje.Confirmar, d);
        var c = await _comprobantes.ObtenerAsync(12, CancellationToken.None);
        Assert.Equal(EstadoComprobante.Anulada, c!.Estado);
        Assert.Equal("Error de digitación", c.MotivoAnulacion);
    }

    [Fact]
    public async Task Venta_anulada_antes_del_comprobante_se_reintenta_y_no_se_pierde()
    {
        var d = await Crear().DespacharAsync("venta.anulada", Bytes(Anulada), CancellationToken.None);

        Assert.Equal(DecisionMensaje.Reintentar, d);
        Assert.Empty(_procesados.Ids);
    }

    [Theory]
    [InlineData("esto no es json")]
    [InlineData("{ \"mensajeId\": ")]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("[1,2,3]")]
    [InlineData("{ \"ventaId\": \"no-es-numero\" }")]
    public async Task Mensaje_malformado_se_descarta_sin_lanzar_excepcion(string cuerpo)
    {
        var d = await Crear().DespacharAsync("venta.confirmada", Bytes(cuerpo), CancellationToken.None);

        Assert.Equal(DecisionMensaje.Descartar, d);
        Assert.Empty(_comprobantes.Todos);
        Assert.Empty(_procesados.Ids);
    }

    [Fact]
    public async Task Mensaje_con_datos_invalidos_se_descarta()
    {
        var sinLineas = Confirmada.Replace("\"lineas\": [ { \"productoId\": 3, \"descripcion\": \"Arroz 1 kg\", \"cantidad\": 2, \"precioUnitario\": 9.50, \"subtotal\": 19.00 } ]", "\"lineas\": []");

        var d = await Crear().DespacharAsync("venta.confirmada", Bytes(sinLineas), CancellationToken.None);

        Assert.Equal(DecisionMensaje.Descartar, d);
    }

    [Fact]
    public async Task Routing_key_desconocida_se_descarta()
    {
        var d = await Crear().DespacharAsync("stock.descontado", Bytes("{}"), CancellationToken.None);

        Assert.Equal(DecisionMensaje.Descartar, d);
    }

    [Fact]
    public async Task Si_la_base_falla_el_mensaje_se_reintenta_y_no_se_marca()
    {
        var d = await Crear(new RepositorioCaido()).DespacharAsync("venta.confirmada", Bytes(Confirmada), CancellationToken.None);

        Assert.Equal(DecisionMensaje.Reintentar, d);
        Assert.Empty(_procesados.Ids);
    }

    [Fact]
    public async Task Tras_un_mensaje_malformado_el_siguiente_mensaje_valido_se_procesa()
    {
        var despachador = Crear();

        await despachador.DespacharAsync("venta.confirmada", Bytes("basura"), CancellationToken.None);
        var d = await despachador.DespacharAsync("venta.confirmada", Bytes(Confirmada), CancellationToken.None);

        Assert.Equal(DecisionMensaje.Confirmar, d);
        Assert.Single(_comprobantes.Todos);
    }

    private sealed class RepositorioCaido : IComprobanteRepository
    {
        public Task GuardarAsync(Comprobante comprobante, CancellationToken ct) => throw new InvalidOperationException("MySQL no responde.");
        public Task<Comprobante?> ObtenerAsync(int ventaId, CancellationToken ct) => throw new InvalidOperationException("MySQL no responde.");
        public Task RegistrarGeneracionAsync(int ventaId, string usuario, DateTime momento, CancellationToken ct) => throw new InvalidOperationException("MySQL no responde.");
        public Task<bool> MarcarAnuladoAsync(int ventaId, string motivo, string usuario, DateTime momento, CancellationToken ct) => throw new InvalidOperationException("MySQL no responde.");
    }
}
