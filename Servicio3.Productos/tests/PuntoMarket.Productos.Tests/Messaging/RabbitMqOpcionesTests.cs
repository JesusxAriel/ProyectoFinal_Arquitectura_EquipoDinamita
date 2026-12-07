using Microsoft.Extensions.Configuration;
using PuntoMarket.Productos.Adapters.In.Messaging;
using Xunit;

namespace PuntoMarket.Productos.Tests.Messaging;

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
        var error = Assert.Throws<InvalidOperationException>(() => new RabbitMqOpciones(Configuracion("Exchange", exchange)));
        Assert.DoesNotContain("valor-simulado", error.Message);
        Assert.DoesNotContain("usuario-simulado", error.Message);
        Assert.DoesNotContain(exchange, error.Message);
    }

    [Theory]
    [InlineData("http://rabbitmq")]
    [InlineData("rabbitmq:5672")]
    [InlineData("rabbit mq")]
    [InlineData(" rabbitmq")]
    [InlineData("rabbitmq ")]
    public void Rechaza_host_invalido_sin_exponer_su_valor(string host)
    {
        var error = Assert.Throws<InvalidOperationException>(() => new RabbitMqOpciones(Configuracion("Host", host)));

        Assert.Contains("RabbitMQ:Host", error.Message);
        Assert.DoesNotContain(host, error.Message);
        Assert.DoesNotContain("valor-simulado", error.Message);
        Assert.DoesNotContain("usuario-simulado", error.Message);
    }

    [Theory]
    [InlineData("rabbitmq")]
    [InlineData("127.0.0.1")]
    [InlineData("::1")]
    public void Acepta_host_DNS_o_IP_sin_abrir_conexiones(string host)
    {
        var opciones = new RabbitMqOpciones(Configuracion("Host", host));

        Assert.Equal(host, opciones.Host);
        Assert.Equal(host, opciones.CrearFabrica().HostName);
    }

    [Fact]
    public void Conserva_literalmente_la_contrasena_configurada()
    {
        const string clave = " clave-de-prueba-con-espacios ";
        var opciones = new RabbitMqOpciones(Configuracion("Password", clave));

        Assert.Equal(clave, opciones.Password);
        Assert.Equal(clave, opciones.CrearFabrica().Password);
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
