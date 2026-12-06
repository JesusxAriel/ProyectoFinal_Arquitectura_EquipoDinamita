using System.Data;
using Microsoft.Extensions.Configuration;
using MySql.Data.MySqlClient;
using PuntoMarket.Ventas.Infrastructure.Persistence;
using Xunit;

namespace PuntoMarket.Ventas.Tests.Persistence;

public sealed class ConexionMySqlTests
{
    [Fact]
    public void Rechaza_configuracion_nula()
    {
        Assert.Throws<ArgumentNullException>(() => new ConexionMySql(null!));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Rechaza_cadena_ausente_sin_exponer_datos(string? cadena)
    {
        var fabrica = Crear(cadena);

        var error = Assert.Throws<InvalidOperationException>(() => fabrica.CrearConexion());

        Assert.Equal("Configure ConnectionStrings:MySqlConnection para la persistencia de ventas.", error.Message);
    }

    [Fact]
    public void Lee_clave_contractual_y_crea_conexiones_independientes_cerradas()
    {
        var fabrica = Crear("Server=localhost;Database=ventas_pruebas;Allow User Variables=false");

        using var primera = fabrica.CrearConexion();
        using var segunda = fabrica.CrearConexion();
        var opciones = new MySqlConnectionStringBuilder(primera.ConnectionString);

        Assert.NotSame(primera, segunda);
        Assert.Equal(ConnectionState.Closed, primera.State);
        Assert.Equal(ConnectionState.Closed, segunda.State);
        Assert.Equal("ventas_pruebas", opciones.Database);
        Assert.True(opciones.AllowUserVariables);
    }

    [Fact]
    public void Rechaza_cadena_con_formato_invalido()
    {
        var fabrica = Crear("cadena sin formato");

        Assert.Throws<ArgumentException>(() => fabrica.CrearConexion());
    }

    [Fact]
    public async Task Cancelacion_previa_no_intenta_crear_ni_abrir_conexion()
    {
        var fabrica = Crear(null);
        using var cancelacion = new CancellationTokenSource();
        cancelacion.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => fabrica.AbrirConexionAsync(cancelacion.Token));
    }

    private static ConexionMySql Crear(string? cadena)
    {
        var configuracion = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:MySqlConnection"] = cadena
            })
            .Build();
        return new ConexionMySql(configuracion);
    }
}
