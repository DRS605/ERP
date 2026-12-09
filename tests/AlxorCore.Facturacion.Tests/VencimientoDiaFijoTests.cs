using AlxorCore.Facturacion.Aplicacion;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Facturacion.Tests;

public class VencimientoDiaFijoTests
{
    [Fact]
    public void Sin_dia_fijo_es_emision_mas_dias()
    {
        EmitirFactura.CalcularVencimiento(new DateOnly(2026, 1, 10), 30, 0)
            .Should().Be(new DateOnly(2026, 2, 9));
    }

    [Fact]
    public void Con_dia_fijo_traslada_al_dia_del_mes_si_no_ha_pasado()
    {
        // Emisión 10/01 + 30 días = 09/02; día fijo 20 → 20/02 (mismo mes, aún no pasado).
        EmitirFactura.CalcularVencimiento(new DateOnly(2026, 1, 10), 30, 20)
            .Should().Be(new DateOnly(2026, 2, 20));
    }

    [Fact]
    public void Con_dia_fijo_ya_pasado_va_al_mes_siguiente()
    {
        // Emisión 10/01 + 30 días = 09/02; día fijo 5 → ya pasó el 5/02 → 05/03.
        EmitirFactura.CalcularVencimiento(new DateOnly(2026, 1, 10), 30, 5)
            .Should().Be(new DateOnly(2026, 3, 5));
    }

    [Fact]
    public void Dia_fijo_31_se_ajusta_a_meses_cortos()
    {
        // Base 10/02; día fijo 31 → febrero no tiene 31 → 28/02 (2026 no bisiesto).
        EmitirFactura.CalcularVencimiento(new DateOnly(2026, 2, 10), 0, 31)
            .Should().Be(new DateOnly(2026, 2, 28));
    }

    [Fact]
    public void Contado_sin_dias_ni_dia_fijo_vence_el_mismo_dia()
    {
        EmitirFactura.CalcularVencimiento(new DateOnly(2026, 5, 3), 0, 0)
            .Should().Be(new DateOnly(2026, 5, 3));
    }
}
