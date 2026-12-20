using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Comun;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Facturacion.Tests;

/// <summary>Vencimientos llevados a los días de pago del cliente (hasta tres al mes).</summary>
public class VencimientoDiasPagoTests
{
    [Theory]
    [InlineData(3, 5)]    // antes del primer día → el primero
    [InlineData(5, 5)]    // en un día de pago → ese mismo
    [InlineData(6, 15)]   // entre el primero y el segundo → el segundo
    [InlineData(16, 25)]  // entre el segundo y el tercero → el tercero
    public void Lleva_la_fecha_al_siguiente_dia_de_pago_del_mes(int dia, int esperado)
    {
        CalendarioVencimientos.AjustarADiasPago(new DateOnly(2026, 3, dia), [25, 5, 15])
            .Should().Be(new DateOnly(2026, 3, esperado));
    }

    [Fact]
    public void Si_ya_pasaron_todos_va_al_primero_del_mes_siguiente()
    {
        CalendarioVencimientos.AjustarADiasPago(new DateOnly(2026, 12, 26), [5, 15, 25])
            .Should().Be(new DateOnly(2027, 1, 5));
    }

    [Fact]
    public void En_un_mes_corto_el_dia_que_no_existe_es_el_ultimo()
    {
        CalendarioVencimientos.AjustarADiasPago(new DateOnly(2026, 2, 20), [10, 30])
            .Should().Be(new DateOnly(2026, 2, 28));
        CalendarioVencimientos.AjustarADiasPago(new DateOnly(2026, 1, 31), [31])
            .Should().Be(new DateOnly(2026, 1, 31));
    }

    [Fact]
    public void Sin_dias_validos_no_se_ajusta()
    {
        CalendarioVencimientos.AjustarADiasPago(new DateOnly(2026, 3, 7), null).Should().Be(new DateOnly(2026, 3, 7));
        CalendarioVencimientos.AjustarADiasPago(new DateOnly(2026, 3, 7), [0, 40]).Should().Be(new DateOnly(2026, 3, 7));
    }

    [Fact]
    public void La_factura_suma_los_dias_y_luego_ajusta()
    {
        // 10/01 + 30 = 09/02 → días 10 y 25 → 10/02.
        EmitirFactura.CalcularVencimiento(new DateOnly(2026, 1, 10), 30, [10, 25]).Should().Be(new DateOnly(2026, 2, 10));
    }

    [Fact]
    public void Cada_plazo_se_lleva_a_los_dias_de_pago_y_el_importe_cuadra()
    {
        // 3 plazos a 30/60/90 desde el 10/01: 09/02, 11/03, 10/04 → días 5 y 20 → 20/02, 20/03, 20/04.
        var plazos = CalendarioVencimientos.CalcularConDiasPago(100m, new DateOnly(2026, 1, 10), true, 30, 3, 30, [20, 5]);

        plazos.Select(p => p.Fecha).Should().Equal(new DateOnly(2026, 2, 20), new DateOnly(2026, 3, 20), new DateOnly(2026, 4, 20));
        plazos.Sum(p => p.Importe).Should().Be(100m);
    }

    [Fact]
    public void Con_un_solo_dia_coincide_con_el_dia_fijo_de_siempre()
    {
        var conLista = CalendarioVencimientos.CalcularConDiasPago(90m, new DateOnly(2026, 1, 10), true, 30, 2, 30, [5]);
        var conDiaFijo = CalendarioVencimientos.Calcular(90m, new DateOnly(2026, 1, 10), true, 30, 2, 30, 5);
        conLista.Should().Equal(conDiaFijo);
    }

    [Fact]
    public void Al_contado_no_se_mueve_a_los_dias_de_pago()
    {
        var plazos = CalendarioVencimientos.CalcularConDiasPago(50m, new DateOnly(2026, 1, 10), false, 30, 3, 30, [15]);
        plazos.Should().ContainSingle().Which.Should().Be(new Vencimiento(new DateOnly(2026, 1, 10), 50m));
    }
}
