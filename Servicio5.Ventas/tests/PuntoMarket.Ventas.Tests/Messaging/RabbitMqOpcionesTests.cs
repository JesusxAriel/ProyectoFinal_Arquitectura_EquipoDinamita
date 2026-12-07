using Microsoft.Extensions.Configuration;
using PuntoMarket.Ventas.Infrastructure.Messaging;
using Xunit;

namespace PuntoMarket.Ventas.Tests.Messaging;

public sealed class RabbitMqOpcionesTests
{
    [Fact]
    public void Lee_las_claves_contractuales_y_configura_la_fabrica_sin_recuperacion_ilimitada()
    {
        var opciones = new RabbitMqOpciones(Configuracion());
        var fabrica = opciones.CrearFabrica();

        Assert.Equal("rabbitmq", opciones.Host);
        Assert.Equal("usuario-simulado", opciones.User);
        Assert.Equal("valor-simulado", opciones.Password);
        Assert.Equal("saga.exchange", opciones.Exchange);
        Assert.Equal(opciones.Host, fabrica.HostName);
        Assert.Equal(opciones.User, fabrica.UserName);
        Assert.Equal(opciones.Password, fabrica.Password);
        Assert.False(fabrica.AutomaticRecoveryEnabled);
        Assert.Equal(TimeSpan.FromSeconds(5), fabrica.RequestedConnectionTimeout);
        Assert.Equal(TimeSpan.FromSeconds(5), fabrica.HandshakeContinuationTimeout);
        Assert.Equal(TimeSpan.FromSeconds(5), fabrica.ContinuationTimeout);
        Assert.Equal(TimeSpan.FromSeconds(5), fabrica.SocketReadTimeout);
        Assert.Equal(TimeSpan.FromSeconds(5), fabrica.SocketWriteTimeout);
    }

    public static IEnumerable<object?[]> OpcionesAusentes()
    {
        foreach (var clave in new[] { "Host", "User", "Password", "Exchange" })
            foreach (var valor in new string?[] { null, "", " ", "\t" })
                yield return [clave, valor];
    }

    [Theory]
    [MemberData(nameof(OpcionesAusentes))]
    public void Rechaza_opciones_ausentes_sin_exponer_otros_valores(string clave, string? valor)
    {
        var error = Assert.Throws<InvalidOperationException>(() =>
            new RabbitMqOpciones(Configuracion(clave, valor)));

        Assert.Contains($"RabbitMQ:{clave}", error.Message);
        Assert.DoesNotContain("valor-simulado", error.Message);
        Assert.DoesNotContain("usuario-simulado", error.Message);
    }

    [Theory]
    [InlineData("otro.exchange")]
    [InlineData("Saga.Exchange")]
    [InlineData("saga.exchange ")]
    public void Rechaza_un_exchange_distinto_del_contrato(string exchange)
    {
        Assert.Throws<InvalidOperationException>(() => new RabbitMqOpciones(Configuracion("Exchange", exchange)));
    }

    [Fact]
    public void Rechaza_configuracion_nula()
    {
        Assert.Throws<ArgumentNullException>(() => new RabbitMqOpciones(null!));
    }

    internal static IConfiguration Configuracion(string? clave = null, string? valor = null)
    {
        var valores = new Dictionary<string, string?>
        {
            ["RabbitMQ:Host"] = "rabbitmq",
            ["RabbitMQ:User"] = "usuario-simulado",
            ["RabbitMQ:Password"] = "valor-simulado",
            ["RabbitMQ:Exchange"] = "saga.exchange"
        };
        if (clave is not null) valores[$"RabbitMQ:{clave}"] = valor;
        return new ConfigurationBuilder().AddInMemoryCollection(valores).Build();
    }
}
