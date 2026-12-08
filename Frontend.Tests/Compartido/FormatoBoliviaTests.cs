using PuntoMarket.Frontend.Compartido;
using Xunit;

namespace PuntoMarket.Frontend.Tests.Compartido;

public class FormatoBoliviaTests
{
    [Theory]
    [InlineData(DateTimeKind.Utc)]
    [InlineData(DateTimeKind.Unspecified)]
    public void Una_venta_de_las_23_30_en_Bolivia_conserva_su_dia(DateTimeKind tipo)
    {
        var guardada = new DateTime(2026, 12, 8, 3, 30, 0, tipo);

        Assert.Equal("07/12/2026 23:30", FormatoBolivia.FechaHora(guardada));
    }

    [Fact]
    public void Los_montos_usan_el_formato_de_Bolivia() =>
        Assert.Equal("1.234,50", FormatoBolivia.Numero(1234.5m));
}
