using AlxorCore.Facturacion.Dominio;
using AlxorCore.Terceros.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Facturacion.Tests;

/// <summary>En qué periodo se factura cada entrega.</summary>
public sealed class PeriodosFacturaTests
{
    [Theory]
    [InlineData(PeriodicidadFactura.Mensual, "2026-02-10", "2026-02-01", "2026-02-28")]
    [InlineData(PeriodicidadFactura.Mensual, "2028-02-29", "2028-02-01", "2028-02-29")]
    [InlineData(PeriodicidadFactura.Quincenal, "2026-12-15", "2026-12-01", "2026-12-15")]
    [InlineData(PeriodicidadFactura.Quincenal, "2026-12-16", "2026-12-16", "2026-12-31")]
    [InlineData(PeriodicidadFactura.Semanal, "2026-12-14", "2026-12-14", "2026-12-20")]
    [InlineData(PeriodicidadFactura.Semanal, "2026-12-20", "2026-12-14", "2026-12-20")]
    [InlineData(PeriodicidadFactura.Diaria, "2026-12-23", "2026-12-23", "2026-12-23")]
    public void Cada_entrega_cae_en_su_periodo(PeriodicidadFactura periodicidad, string entrega, string desde, string hasta) =>
        PeriodosFactura.De(DateOnly.Parse(entrega), periodicidad).Should().Be((DateOnly.Parse(desde), DateOnly.Parse(hasta)));

    [Fact]
    public void La_semana_que_cae_entre_dos_meses_se_parte()
    {
        // Del lunes 28 de septiembre al domingo 4 de octubre de 2026.
        PeriodosFactura.De(new DateOnly(2026, 9, 30), PeriodicidadFactura.Semanal).Should().Be((new DateOnly(2026, 9, 28), new DateOnly(2026, 9, 30)));
        PeriodosFactura.De(new DateOnly(2026, 10, 1), PeriodicidadFactura.Semanal).Should().Be((new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 4)));
    }

    [Fact]
    public void Ningun_periodo_pasa_de_un_mes_a_otro()
    {
        foreach (var periodicidad in Enum.GetValues<PeriodicidadFactura>())
        {
            for (var dia = new DateOnly(2026, 1, 1); dia.Year == 2026; dia = dia.AddDays(1))
            {
                var (desde, hasta) = PeriodosFactura.De(dia, periodicidad);
                (desde <= dia && dia <= hasta && desde.Month == dia.Month && hasta.Month == dia.Month).Should().BeTrue("{0} del {1}", periodicidad, dia);
                PeriodosFactura.De(desde, periodicidad).Should().Be(PeriodosFactura.De(hasta, periodicidad));
            }
        }
    }

    [Theory]
    [InlineData("2026-11-30", "2026-12-15")]
    [InlineData("2026-12-31", "2027-01-15")]
    public void Se_factura_como_muy_tarde_el_15_del_mes_siguiente(string entrega, string limite) =>
        PeriodosFactura.UltimoDia(DateOnly.Parse(entrega)).Should().Be(DateOnly.Parse(limite));
}
