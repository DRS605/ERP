using AlxorCore.Nucleo.Comun;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Organizacion.Tests;

/// <summary>Cómo se reparte lo pagado de un documento entre sus plazos.</summary>
public sealed class RepartoPlazosTests
{
    private static readonly PlazoPendiente[] Tres = [new(1, new(2026, 2, 1), 100m), new(2, new(2026, 3, 1), 100m), new(3, new(2026, 4, 1), 50m)];

    private static decimal[] Queda(decimal pagado, params (int Plazo, decimal Importe)[] asignado) =>
        RepartoPlazos.Pendiente(Tres, pagado, asignado.ToDictionary(a => a.Plazo, a => a.Importe)).Select(p => p.Importe).ToArray();

    [Fact]
    public void Sin_decir_el_plazo_salda_los_que_vencen_antes()
    {
        Queda(0m).Should().Equal(100m, 100m, 50m);
        Queda(130m).Should().Equal(0m, 70m, 50m);
        Queda(250m).Should().Equal(0m, 0m, 0m);
    }

    [Fact]
    public void Lo_apuntado_a_un_plazo_salda_ese_y_el_resto_los_primeros()
    {
        Queda(100m, (2, 100m)).Should().Equal(100m, 0m, 50m);
        Queda(130m, (2, 100m)).Should().Equal(70m, 0m, 50m);
        Queda(120m, (3, 70m)).Should().Equal([30m, 100m, 0m], "lo que pasa del plazo va a los que vencen antes");
    }

    [Fact]
    public void Lo_pagado_de_mas_queda_a_favor_en_el_ultimo() => Queda(260m, (1, 100m)).Should().Equal(0m, 0m, -10m);

    [Fact]
    public void Un_abono_se_salda_con_lo_que_se_devuelve()
    {
        PlazoPendiente[] abono = [new(1, new(2026, 2, 1), -80m)];

        RepartoPlazos.Pendiente(abono, 0m).Single().Importe.Should().Be(-80m);
        RepartoPlazos.Pendiente(abono, -30m, new Dictionary<int, decimal> { [1] = -30m }).Single().Importe.Should().Be(-50m);
        RepartoPlazos.Pendiente(abono, -80m).Single().Importe.Should().Be(0m);
    }

    [Fact]
    public void Se_ordenan_por_fecha() =>
        RepartoPlazos.Pendiente([Tres[2], Tres[0], Tres[1]], 100m).Select(p => (p.Numero, p.Importe)).Should().Equal((1, 0m), (2, 100m), (3, 50m));
}
