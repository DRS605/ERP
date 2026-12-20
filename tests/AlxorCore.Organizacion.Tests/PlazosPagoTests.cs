using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Organizacion.Tests;

/// <summary>Resolución de los plazos de pago de un documento (forma de pago + condiciones del tercero en la empresa).</summary>
public class PlazosPagoTests
{
    private static readonly DateOnly Fecha = new(2026, 3, 10);

    private static FormaPagoDto Forma(bool genera, int dias, int plazos = 1, int entre = 0, int? diaFijo = null, bool pagoAutomatico = false) =>
        new(Guid.NewGuid(), "FP", genera, dias, pagoAutomatico, true, plazos, entre, diaFijo, "");

    private static CondicionesTerceroEnEmpresa Condiciones(int dias = 0, params int[] diasPago) =>
        new(null, dias, diasPago, null, null, null);

    [Fact]
    public void Una_forma_aplazada_manda_en_dias_plazos_y_separacion()
    {
        var p = PlazosPago.Resolver(Forma(true, 30, 3, 30), Condiciones(dias: 90));

        p.Should().Be(new PlazosPago(true, 30, 3, 30, null));
        p.Calcular(90m, Fecha).Select(v => v.Fecha).Should().Equal(Fecha.AddDays(30), Fecha.AddDays(60), Fecha.AddDays(90));
    }

    [Fact]
    public void Una_forma_al_contado_no_se_aplaza_ni_se_lleva_a_los_dias_de_pago()
    {
        var p = PlazosPago.Resolver(Forma(false, 0, diaFijo: 25), Condiciones(30, 5, 20));

        p.GeneraVencimiento.Should().BeFalse();
        p.DiasPago.Should().BeNull();
        p.Calcular(100m, Fecha).Should().ContainSingle().Which.Fecha.Should().Be(Fecha);
    }

    [Fact]
    public void Los_dias_de_pago_de_las_condiciones_mandan_sobre_el_dia_fijo_de_la_forma()
    {
        var p = PlazosPago.Resolver(Forma(true, 30, diaFijo: 25), Condiciones(0, 5, 20));

        p.DiasPago.Should().Equal(5, 20);
        // 10/03 + 30 = 09/04 → el siguiente día de pago es el 20/04.
        p.PrimerVencimiento(Fecha).Should().Be(new DateOnly(2026, 4, 20));
    }

    [Fact]
    public void Sin_dias_de_pago_en_las_condiciones_vale_el_dia_fijo_de_la_forma()
    {
        var p = PlazosPago.Resolver(Forma(true, 30, diaFijo: 25), null);

        p.DiasPago.Should().Equal(25);
        p.PrimerVencimiento(Fecha).Should().Be(new DateOnly(2026, 4, 25));
    }

    [Fact]
    public void Sin_forma_de_pago_vence_a_los_dias_de_las_condiciones()
    {
        var p = PlazosPago.Resolver(null, Condiciones(45));

        p.Should().Be(new PlazosPago(true, 45, 1, 0, null));
        p.PrimerVencimiento(Fecha).Should().Be(Fecha.AddDays(45));
    }

    [Fact]
    public void Sin_forma_tener_dias_de_pago_ya_es_aplazar_aunque_no_haya_dias()
    {
        var p = PlazosPago.Resolver(null, Condiciones(0, 15));

        p.GeneraVencimiento.Should().BeTrue();
        p.PrimerVencimiento(Fecha).Should().Be(new DateOnly(2026, 3, 15));
    }

    [Fact]
    public void Sin_forma_ni_condiciones_vence_a_los_dias_indicados_o_al_contado()
    {
        PlazosPago.Resolver(null, null).Should().Be(PlazosPago.Contado);
        PlazosPago.Resolver(null, null, diasSinForma: 15).Should().Be(new PlazosPago(true, 15, 1, 0, null));
        PlazosPago.Resolver(null, Condiciones(0), diasSinForma: -4).Should().Be(PlazosPago.Contado);
    }

    [Fact]
    public void Los_plazos_reparten_el_total_y_el_ultimo_absorbe_el_redondeo()
    {
        var vtos = PlazosPago.Resolver(Forma(true, 30, 3, 30), null).Calcular(100m, Fecha);

        vtos.Select(v => v.Importe).Should().Equal(33.33m, 33.33m, 33.34m);
    }
}
