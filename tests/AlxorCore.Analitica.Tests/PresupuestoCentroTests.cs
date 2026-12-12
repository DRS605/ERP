using AlxorCore.Analitica.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Analitica.Tests;

public class PresupuestoCentroTests
{
    private static readonly Guid Empresa = Guid.NewGuid();
    private static readonly Guid Centro = Guid.NewGuid();

    [Fact]
    public void Se_crea_con_datos_validos()
    {
        var r = PresupuestoCentro.Crear(Empresa, Centro, 2026, 3, 1200m);
        r.EsCorrecto.Should().BeTrue();
        r.Valor.CentroCosteId.Should().Be(Centro);
        r.Valor.Mes.Should().Be(3);
        r.Valor.Importe.Should().Be(1200m);
    }

    [Fact]
    public void Rechaza_centro_vacio()
    {
        PresupuestoCentro.Crear(Empresa, Guid.Empty, 2026, 1, 100m).Error.Codigo.Should().Be("presupuesto.centro_vacio");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(13)]
    public void Rechaza_mes_fuera_de_rango(int mes)
    {
        PresupuestoCentro.Crear(Empresa, Centro, 2026, mes, 100m).Error.Codigo.Should().Be("presupuesto.mes_invalido");
    }

    [Fact]
    public void Rechaza_importe_negativo()
    {
        PresupuestoCentro.Crear(Empresa, Centro, 2026, 1, -5m).Error.Codigo.Should().Be("presupuesto.importe_invalido");
    }

    [Fact]
    public void Establecer_importe_cambia_el_valor()
    {
        var p = PresupuestoCentro.Crear(Empresa, Centro, 2026, 1, 100m).Valor;
        p.EstablecerImporte(250m).EsCorrecto.Should().BeTrue();
        p.Importe.Should().Be(250m);
        p.EstablecerImporte(-1m).Error.Codigo.Should().Be("presupuesto.importe_invalido");
    }
}
