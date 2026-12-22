using AlxorCore.Catalogo.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Catalogo.Tests;

/// <summary>Los precios que salen de un coste o de otro precio, y cómo se redondean.</summary>
public class CalculoPrecioVentaTests
{
    private static decimal? Calcular(double partida, ModoCalculoPrecio modo, double valor) => CalculoPrecioVenta.Calcular((decimal)partida, modo, (decimal)valor, default);

    [Theory]
    [InlineData(100, ModoCalculoPrecio.Porcentaje, 5, 105)]
    [InlineData(100, ModoCalculoPrecio.Porcentaje, -12.5, 87.5)]
    [InlineData(100, ModoCalculoPrecio.Importe, 0.25, 100.25)]
    [InlineData(7, ModoCalculoPrecio.Margen, 30, 10)] // el margen es sobre la venta: 3 de 10
    [InlineData(7, ModoCalculoPrecio.MargenFamilia, 65, 20)]
    [InlineData(10, ModoCalculoPrecio.Margen, -25, 8)] // vender por debajo del coste
    [InlineData(0.0333, ModoCalculoPrecio.Porcentaje, 10, 0.0366)]
    public void Calcula_el_precio_desde_el_de_partida(double partida, ModoCalculoPrecio modo, double valor, double esperado) => Calcular(partida, modo, valor).Should().Be((decimal)esperado);

    [Fact]
    public void No_sale_un_precio_negativo_ni_con_un_margen_del_cien_por_cien()
    {
        Calcular(5, ModoCalculoPrecio.Importe, -5.01).Should().BeNull();
        Calcular(5, ModoCalculoPrecio.Importe, -5).Should().Be(0m);
        Calcular(5, ModoCalculoPrecio.Margen, 100).Should().BeNull();
    }

    [Theory]
    [InlineData(12.3456789, 0, 0, false, 12.3457)]
    [InlineData(12.32, 0.05, 0, false, 12.30)]
    [InlineData(12.33, 0.05, 0, false, 12.35)]
    [InlineData(12.31, 0.05, 0, true, 12.35)]
    [InlineData(12.30, 0.05, 0, true, 12.30)] // el que ya está redondo no sube
    [InlineData(12.40, 1, 0.01, false, 11.99)]
    [InlineData(12.60, 1, 0.01, false, 12.99)]
    [InlineData(12.40, 1, 0.01, true, 12.99)]
    [InlineData(11.99, 1, 0.01, true, 11.99)]
    [InlineData(0.20, 1, 0.01, false, 0.99)] // uno mayor que cero no se queda en cero
    [InlineData(0.01, 0.05, 0, false, 0.05)]
    [InlineData(0, 0.05, 0, true, 0)]
    public void Redondea_a_multiplos_o_a_una_terminacion(double precio, double multiplo, double menos, bool arriba, double esperado) =>
        new RedondeoComercial((decimal)multiplo, (decimal)menos, arriba).Aplicar((decimal)precio).Should().Be((decimal)esperado);

    [Fact]
    public void El_redondeo_no_puede_ser_negativo_ni_quitar_mas_que_su_multiplo()
    {
        new RedondeoComercial(-1m).EsValido.Should().BeFalse();
        new RedondeoComercial(1m, 1m).EsValido.Should().BeFalse();
        new RedondeoComercial(0m, 0.01m).EsValido.Should().BeFalse();
        new RedondeoComercial(1m, 0.05m).EsValido.Should().BeTrue();
    }
}
