using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PuntoMarket.Reportes.Application.Ports;
using PuntoMarket.Reportes.Infrastructure.DependencyInjection;
using PuntoMarket.Reportes.Infrastructure.Persistence;
using PuntoMarket.Reportes.Tests.Fakes;
using Xunit;

namespace PuntoMarket.Reportes.Tests.Persistence;

public class PersistenciaTests
{
    [Theory]
    [InlineData("Comprobante")]
    [InlineData("ComprobanteLinea")]
    [InlineData("ProcessedMessages")]
    public void El_script_crea_cada_tabla_solo_si_no_existe(string tabla)
    {
        var sql = ReportesSql.LeerMigracionInicial();

        Assert.Contains($"CREATE TABLE IF NOT EXISTS {tabla} (", sql);
    }

    [Fact]
    public void El_script_es_repetible_y_no_borra_datos()
    {
        var sql = ReportesSql.LeerMigracionInicial().ToUpperInvariant();

        Assert.DoesNotContain("DROP ", sql);
        Assert.DoesNotContain("TRUNCATE", sql);
        Assert.DoesNotContain("DELETE ", sql);
    }

    [Fact]
    public void El_script_incrustado_coincide_con_el_archivo_de_Migrations()
    {
        var directorio = new DirectoryInfo(AppContext.BaseDirectory);
        while (directorio is not null && !File.Exists(Path.Combine(directorio.FullName, "Migrations", "001_reportes.sql")))
            directorio = directorio.Parent;

        Assert.NotNull(directorio);
        var enDisco = File.ReadAllText(Path.Combine(directorio!.FullName, "Migrations", "001_reportes.sql"));
        Assert.Equal(enDisco.ReplaceLineEndings(), ReportesSql.LeerMigracionInicial().ReplaceLineEndings());
    }

    [Fact]
    public void La_migracion_de_auditoria_agrega_las_columnas_solo_si_faltan_y_no_borra_datos()
    {
        var sql = ReportesSql.LeerMigraciones().Last();

        Assert.Contains("IF NOT EXISTS (SELECT 1 FROM information_schema.COLUMNS", sql);
        foreach (var columna in new[] { "generado_por", "generado_en", "anulado_por", "anulado_en" })
            Assert.Contains($"ADD COLUMN {columna} ", sql);
        Assert.DoesNotContain("DROP TABLE", sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("DROP COLUMN", sql, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Sin_cadena_de_conexion_el_registro_falla_con_un_mensaje_claro()
    {
        var configuracion = new ConfigurationBuilder().Build();

        var ex = Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddReportesInfrastructure(configuracion));

        Assert.Contains("ConnectionStrings__MySqlConnection", ex.Message);
    }

    [Fact]
    public void Con_cadena_de_conexion_registra_los_repositorios_como_puertos()
    {
        var configuracion = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:MySqlConnection"] = "Server=localhost;Database=reportes;User ID=u;Password=p"
        }).Build();
        var servicios = new ServiceCollection().AddReportesInfrastructure(configuracion);

        using var proveedor = servicios.BuildServiceProvider();
        using var ambito = proveedor.CreateScope();

        Assert.NotNull(ambito.ServiceProvider.GetRequiredService<IComprobanteRepository>());
        Assert.NotNull(ambito.ServiceProvider.GetRequiredService<IMensajesProcesadosRepository>());
    }

    [Fact]
    public async Task El_fake_de_comprobantes_reemplaza_la_version_existente_al_guardar_dos_veces()
    {
        var repositorio = new FakeComprobanteRepository();

        await repositorio.GuardarAsync(ComprobanteEjemplo.Crear(razonSocial: "Primero"), CancellationToken.None);
        await repositorio.GuardarAsync(ComprobanteEjemplo.Crear(razonSocial: "Segundo"), CancellationToken.None);

        Assert.Single(repositorio.Todos);
        Assert.Equal("Segundo", (await repositorio.ObtenerAsync(12, CancellationToken.None))!.Cliente.RazonSocial);
    }

    [Fact]
    public async Task El_fake_de_comprobantes_informa_si_la_venta_no_existe_al_anular()
    {
        var repositorio = new FakeComprobanteRepository();

        Assert.False(await repositorio.MarcarAnuladoAsync(99, "Motivo", "admin", DateTime.UtcNow, CancellationToken.None));
    }

    [Fact]
    public async Task El_fake_de_mensajes_recuerda_los_ids_marcados()
    {
        var repositorio = new FakeMensajesProcesadosRepository();

        Assert.False(await repositorio.YaProcesadoAsync("a", CancellationToken.None));
        await repositorio.MarcarAsync("a", CancellationToken.None);
        Assert.True(await repositorio.YaProcesadoAsync("a", CancellationToken.None));
    }
}
