using AlxorCore.Organizacion.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Organizacion.Tests;

public class FormaPagoPlazosTests
{
    private static readonly Guid Empresa = Guid.NewGuid();
    private static readonly DateOnly Base = new(2025, 1, 15);

    private static FormaPago Crear(bool genera, int dias, int plazos, int entre, int? diaFijo = null) =>
        FormaPago.Crear(Empresa, "FP", genera, dias, false, plazos, entre, diaFijo).Valor;

    [Fact]
    public void Contado_genera_un_unico_vencimiento_en_la_fecha_base_por_el_total()
    {
        var fp = Crear(false, 0, 1, 0);

        var vtos = fp.CalcularVencimientos(100m, Base);

        vtos.Should().ContainSingle();
        vtos[0].Fecha.Should().Be(Base);
        vtos[0].Importe.Should().Be(100m);
    }

    [Fact]
    public void Treinta_sesenta_noventa_genera_tres_vencimientos_con_fechas_correctas()
    {
        var fp = Crear(true, 30, 3, 30);

        var vtos = fp.CalcularVencimientos(90m, Base);

        vtos.Should().HaveCount(3);
        vtos[0].Fecha.Should().Be(Base.AddDays(30));
        vtos[1].Fecha.Should().Be(Base.AddDays(60));
        vtos[2].Fecha.Should().Be(Base.AddDays(90));
    }

    [Fact]
    public void Reparte_a_partes_iguales_y_el_ultimo_absorbe_el_redondeo()
    {
        var fp = Crear(true, 30, 3, 30);

        var vtos = fp.CalcularVencimientos(100m, Base);

        vtos.Select(v => v.Importe).Should().ContainInOrder(33.33m, 33.33m, 33.34m);
        vtos.Sum(v => v.Importe).Should().Be(100m);
    }

    [Fact]
    public void Dia_de_pago_fijo_ajusta_cada_vencimiento_a_ese_dia_del_mes()
    {
        var fp = Crear(true, 30, 2, 30, diaFijo: 5);

        var vtos = fp.CalcularVencimientos(100m, new DateOnly(2025, 1, 10));

        // 10/01 + 30 = 09/02 -> día 5 ya pasó ese mes -> 05/03; +30 -> 11/03 -> 05/04
        vtos[0].Fecha.Day.Should().Be(5);
        vtos[1].Fecha.Day.Should().Be(5);
        vtos[0].Fecha.Should().BeOnOrAfter(new DateOnly(2025, 1, 10).AddDays(30));
    }

    [Fact]
    public void FechaUltimoVencimiento_es_la_del_ultimo_plazo()
    {
        var fp = Crear(true, 30, 3, 30);

        fp.FechaUltimoVencimiento(Base).Should().Be(Base.AddDays(90));
    }

    [Fact]
    public void ResumenPlazos_describe_los_plazos()
    {
        Crear(true, 30, 3, 30).ResumenPlazos.Should().Be("30/60/90 días");
        Crear(false, 0, 1, 0).ResumenPlazos.Should().Be("Contado");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(37)]
    public void Crear_falla_con_numero_de_plazos_invalido(int plazos)
    {
        FormaPago.Crear(Empresa, "FP", true, 30, false, plazos, 30, null).EsFallo.Should().BeTrue();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(32)]
    public void Crear_falla_con_dia_de_pago_fijo_invalido(int dia)
    {
        FormaPago.Crear(Empresa, "FP", true, 30, false, 1, 0, dia).EsFallo.Should().BeTrue();
    }
}
