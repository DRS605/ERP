using AlxorCore.Analitica.Aplicacion;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Analitica.Tests;

public class ConsolidacionTests
{
    private static FilaSociedadConsolidada Soc(string nombre, decimal ventas, decimal gastos, decimal tesoreria)
        => new(Guid.NewGuid(), nombre, ventas, gastos, ventas - gastos, tesoreria);

    [Fact]
    public void Suma_las_sociedades_visibles()
    {
        var filas = new[]
        {
            Soc("Alfa SL", 10000m, 6000m, 2500m),
            Soc("Beta SA", 4000m, 4500m, -300m),
        };

        var c = ConsolidadorGrupo.Construir(2026, sociedadesGrupo: 3, filas);

        c.Ejercicio.Should().Be(2026);
        c.SociedadesGrupo.Should().Be(3);
        c.SociedadesVisibles.Should().Be(2);
        c.Ventas.Should().Be(14000m);
        c.Gastos.Should().Be(10500m);
        c.Resultado.Should().Be(3500m);
        c.Tesoreria.Should().Be(2200m);
    }

    [Fact]
    public void Ordena_las_sociedades_por_ventas_descendentes()
    {
        var filas = new[]
        {
            Soc("Pequeña SL", 1000m, 500m, 0m),
            Soc("Grande SA", 9000m, 3000m, 0m),
            Soc("Media SL", 5000m, 2000m, 0m),
        };

        var c = ConsolidadorGrupo.Construir(2026, 3, filas);

        c.Sociedades.Select(s => s.Sociedad).Should().ContainInOrder("Grande SA", "Media SL", "Pequeña SL");
    }

    [Fact]
    public void Grupo_sin_sociedades_visibles_da_ceros()
    {
        var c = ConsolidadorGrupo.Construir(2026, sociedadesGrupo: 2, Array.Empty<FilaSociedadConsolidada>());

        c.SociedadesVisibles.Should().Be(0);
        c.Ventas.Should().Be(0m);
        c.Resultado.Should().Be(0m);
        c.Sociedades.Should().BeEmpty();
    }
}
