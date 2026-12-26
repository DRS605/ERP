using AlxorCore.Compras.Aplicacion;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Compras.Tests;

public sealed class CasacionDeRecibidaTests
{
    [Theory]
    [InlineData("Su pedido PC2026/00012 del 3 de diciembre", "PC2026/00012", true)]
    [InlineData("Su pedido: pc-2026-12", "PC2026/00012", true)]
    [InlineData("Pedido PC2026/00120", "PC2026/00012", false)]
    [InlineData("Albaranes: 4471, 4472 y 4473", "4472", true)]
    [InlineData("Importe 4.472,00 €", "4472", false)]
    [InlineData("Tel. 950447200", "4472", false)]
    [InlineData("Albarán A 55", "A-55", true)]
    [InlineData("Factura de 2026", "2026", false)]
    [InlineData("Lote 55", "55", false)]
    [InlineData("Obra nave norte", "nave norte", false)]
    [InlineData("Cualquier cosa", null, false)]
    public void Reconoce_el_numero_de_un_documento_aunque_se_escriba_de_otra_forma(string texto, string? numero, bool cita) => CasacionDeRecibida.Cita(texto, numero).Should().Be(cita);

    [Theory]
    [InlineData("A-9", "A/09", true)]
    [InlineData("55", "0055", true)]
    [InlineData("a 9", "A9", true)]
    [InlineData("A-9", "A-90", false)]
    [InlineData("A-1-2", "A-12", false)]
    [InlineData("--", null, false)]
    public void Un_numero_declarado_vale_aunque_sea_corto(string declarado, string? numero, bool mismo) => CasacionDeRecibida.EsElMismo(declarado, numero).Should().Be(mismo);

    private static IReadOnlyList<decimal> QueSuman(decimal total, out bool varias, params decimal[] importes) => CasacionDeRecibida.QueSuman(importes, i => i, total, out varias);

    [Fact]
    public void Busca_uno_todos_o_la_unica_combinacion_que_suma()
    {
        QueSuman(100m, out _, 40m, 100m, 60.5m).Should().Equal(100m);
        QueSuman(200.50m, out _, 40m, 100m, 60.5m).Should().Equal(40m, 100m, 60.5m);
        QueSuman(100.52m, out _, 40m, 7m, 60.5m).Should().Equal([40m, 60.5m], "unos céntimos son del redondeo");
        QueSuman(999m, out var varias, 40m, 7m).Should().BeEmpty();
        varias.Should().BeFalse();
    }

    [Fact]
    public void Si_hay_mas_de_una_forma_no_elige()
    {
        QueSuman(100m, out var iguales, 100m, 100m).Should().BeEmpty();
        iguales.Should().BeTrue();
        QueSuman(100m, out var combinadas, 60m, 40m, 30m, 70m).Should().BeEmpty();
        combinadas.Should().BeTrue();
    }
}
