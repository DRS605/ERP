using AlxorCore.Inventario.Dominio;
using AlxorCore.Nucleo.Comun;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Inventario.Tests;

/// <summary>Valoración de las existencias de un artículo repasando sus movimientos (A3c1).</summary>
public class ValoradorExistenciasTests
{
    private static ExistenciasValoradas Valorar(MetodoValoracion metodo, params (decimal Cantidad, decimal? Coste)[] pasos) =>
        ValoradorExistencias.Valorar(metodo, 2.5m, pasos.Select(p => new PasoValoracion(p.Cantidad, p.Coste)));

    [Fact]
    public void El_estandar_vale_al_coste_de_la_ficha()
    {
        var v = Valorar(MetodoValoracion.Estandar, (100m, 2m), (-40m, null));

        v.Should().Be(new ExistenciasValoradas(60m, 150m, 2.5m));
        v.CosteUnitario.Should().Be(2.5m);
    }

    [Fact]
    public void La_ultima_compra_ignora_las_entradas_sin_coste()
    {
        Valorar(MetodoValoracion.UltimaCompra, (100m, 2m), (50m, 4m), (10m, null), (-60m, null))
            .Should().Be(new ExistenciasValoradas(100m, 400m, 4m));
    }

    [Fact]
    public void El_medio_se_recalcula_con_lo_que_quedaba_al_entrar()
    {
        // 100 a 2; salen 80; entran 20 a 4: (20×2 + 20×4) / 40 = 3. El medio de todas las compras daría 2,33.
        var v = Valorar(MetodoValoracion.Pmp, (100m, 2m), (-80m, null), (20m, 4m));

        v.Should().Be(new ExistenciasValoradas(40m, 120m, 3m));
    }

    [Fact]
    public void Sin_existencias_el_medio_empieza_de_nuevo_con_la_entrada()
    {
        Valorar(MetodoValoracion.Pmp, (10m, 2m), (-15m, null), (20m, 5m)).Should().Be(new ExistenciasValoradas(15m, 75m, 5m));
    }

    [Fact]
    public void Lo_que_entra_sin_coste_entra_al_medio_y_si_no_hay_al_de_la_ficha()
    {
        Valorar(MetodoValoracion.Pmp, (10m, null), (10m, null)).Should().Be(new ExistenciasValoradas(20m, 50m, 2.5m));
        Valorar(MetodoValoracion.Pmp, (10m, 4m), (10m, null)).Should().Be(new ExistenciasValoradas(20m, 80m, 4m));
        Valorar(MetodoValoracion.Pmp, (10m, 4m), (10m, 0m)).Should().Be(new ExistenciasValoradas(20m, 40m, 2m), "lo que entra a 0 € (una muestra) sí abarata el medio");
    }

    [Fact]
    public void Fifo_gasta_las_capas_mas_antiguas()
    {
        // Quedan 20 de la segunda capa (a 3) y 50 de la tercera (a 5): 60 + 250.
        var v = Valorar(MetodoValoracion.Fifo, (100m, 2m), (50m, 3m), (-130m, null), (50m, 5m));

        v.Cantidad.Should().Be(70m);
        v.Valor.Should().Be(310m);
        v.CosteSalida.Should().Be(3m, "la próxima unidad que sale es de la capa más antigua");
        v.CosteUnitario.Should().Be(4.4286m);
    }

    [Fact]
    public void Fifo_cubre_con_la_siguiente_entrada_lo_que_se_vendio_sin_tenerlo()
    {
        Valorar(MetodoValoracion.Fifo, (10m, 2m), (-15m, null), (20m, 3m)).Should().Be(new ExistenciasValoradas(15m, 45m, 3m));
        Valorar(MetodoValoracion.Fifo, (10m, 2m), (-15m, null)).Should().Be(new ExistenciasValoradas(-5m, -10m, 2m));
    }

    [Theory]
    [InlineData(MetodoValoracion.Estandar)]
    [InlineData(MetodoValoracion.UltimaCompra)]
    [InlineData(MetodoValoracion.Pmp)]
    [InlineData(MetodoValoracion.Fifo)]
    public void Sin_movimientos_no_hay_nada_y_el_coste_es_el_de_la_ficha(MetodoValoracion metodo)
    {
        Valorar(metodo).Should().Be(new ExistenciasValoradas(0m, 0m, 2.5m));
    }

    [Fact]
    public void Con_miles_de_entradas_y_salidas_el_fifo_cuadra_con_lo_que_queda()
    {
        var pasos = Enumerable.Range(1, 20_000).SelectMany(i => new (decimal, decimal?)[] { (2m, i), (-1m, null) }).ToArray();

        // Quedan 20.000 unidades: las de las 10.000 últimas entradas.
        Valorar(MetodoValoracion.Fifo, pasos).Should().Be(new ExistenciasValoradas(20_000m, 2m * Enumerable.Range(10_001, 10_000).Sum(i => (decimal)i), 10_001m));
    }

    [Theory]
    [InlineData(MetodoValoracion.Fifo, 5, 2)]
    [InlineData(MetodoValoracion.Fifo, 20, 2.5)] // 10 a 2 y 10 a 3
    [InlineData(MetodoValoracion.Fifo, 99, 2)] // no hay tanto: el de la capa más antigua
    [InlineData(MetodoValoracion.Pmp, 20, 2.75)] // (10×2 + 30×3) / 40
    [InlineData(MetodoValoracion.UltimaCompra, 20, 3)]
    [InlineData(MetodoValoracion.Estandar, 20, 2.5)]
    public void Lo_que_sale_cuesta_lo_que_dice_el_metodo(MetodoValoracion metodo, decimal cantidad, decimal coste) =>
        ValoradorExistencias.CosteDeSalida(metodo, 2.5m, [new(10m, 2m), new(30m, 3m)], cantidad).Should().Be(coste);
}
