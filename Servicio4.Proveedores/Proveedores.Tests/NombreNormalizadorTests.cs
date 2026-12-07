using Proveedores.Domain.Entities;

namespace Proveedores.Tests;

public class NombreNormalizadorTests
{
    [Fact]
    public void LimpiarYNormalizar_ConservanEmojiSinAlterarLaClaveDeComparacion()
    {
        const string nombre = "  Distribuidora 😊   Ándina  ";

        Assert.Equal("Distribuidora 😊 Ándina", NombreNormalizador.Limpiar(nombre));
        Assert.Equal("distribuidora 😊 andina", NombreNormalizador.Normalizar(nombre));
    }

    [Fact]
    public void LimpiarYNormalizar_NoTruncanNombresDeMilCaracteres()
    {
        var nombre = new string('A', 1000);

        Assert.Equal(nombre, NombreNormalizador.Limpiar(nombre));
        Assert.Equal(new string('a', 1000), NombreNormalizador.Normalizar(nombre));
    }
}
