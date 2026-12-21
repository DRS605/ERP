using AlxorCore.Catalogo.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Catalogo.Tests;

public sealed class PropuestaReposicionTests
{
    private static PropuestaReposicion Calcular(decimal stock, decimal pendiente = 0m, decimal consumo = 0m, int plazo = 0, decimal seguridad = 0m, decimal minimo = 0m, decimal maximo = 0m) =>
        PropuestaReposicion.Calcular(stock, pendiente, consumo, plazo, seguridad, minimo, maximo);

    [Fact]
    public void El_minimo_manda_si_es_mayor_que_el_punto_de_pedido()
    {
        // Con 12, mínimo 25 y 5 de seguridad no se proponía nada: el punto de pedido (5) tapaba el mínimo.
        Calcular(12m, seguridad: 5m, minimo: 25m).Should().Be(new PropuestaReposicion(5m, 25m, 13m, true));
        Calcular(12m, consumo: 4m, plazo: 7, seguridad: 5m, minimo: 25m).Should().Be(new PropuestaReposicion(33m, 33m, 21m, true));
    }

    [Fact]
    public void Repone_hasta_el_maximo_si_lo_hay()
    {
        Calcular(12m, minimo: 25m, maximo: 100m).Cantidad.Should().Be(88m);
        Calcular(26m, minimo: 25m, maximo: 100m).HayQuePedir.Should().BeFalse();
    }

    [Fact]
    public void Lo_que_ya_esta_pedido_cuenta()
    {
        Calcular(12m, pendiente: 5m, minimo: 25m, maximo: 100m).Should().Be(new PropuestaReposicion(0m, 25m, 83m, true));
        Calcular(12m, pendiente: 88m, minimo: 25m, maximo: 100m).HayQuePedir.Should().BeFalse();
    }

    [Fact]
    public void Sin_niveles_ni_consumo_no_se_propone_nada() => Calcular(0m).HayQuePedir.Should().BeFalse();

    [Fact]
    public void Un_stock_negativo_se_repone_entero() => Calcular(-4m, minimo: 10m).Cantidad.Should().Be(14m);
}
