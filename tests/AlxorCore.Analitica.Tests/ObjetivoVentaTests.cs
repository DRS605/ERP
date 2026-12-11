using AlxorCore.Analitica.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Analitica.Tests;

public class ObjetivoVentaTests
{
    private static readonly Guid Empresa = Guid.NewGuid();

    [Fact]
    public void Crear_un_objetivo_global_valido()
    {
        var r = ObjetivoVenta.Crear(Empresa, 2026, 3, null, 10000m);

        r.EsCorrecto.Should().BeTrue();
        r.Valor.Ejercicio.Should().Be(2026);
        r.Valor.Mes.Should().Be(3);
        r.Valor.ComercialId.Should().BeNull();
        r.Valor.Importe.Should().Be(10000m);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(13)]
    public void Un_mes_fuera_de_rango_falla(int mes)
    {
        var r = ObjetivoVenta.Crear(Empresa, 2026, mes, null, 1000m);
        r.EsFallo.Should().BeTrue();
        r.Error.Codigo.Should().Be("objetivo.mes_invalido");
    }

    [Fact]
    public void Un_importe_negativo_falla()
    {
        var r = ObjetivoVenta.Crear(Empresa, 2026, 1, null, -5m);
        r.EsFallo.Should().BeTrue();
        r.Error.Codigo.Should().Be("objetivo.importe_invalido");
    }

    [Fact]
    public void Establecer_importe_lo_actualiza()
    {
        var o = ObjetivoVenta.Crear(Empresa, 2026, 1, Guid.NewGuid(), 1000m).Valor;

        o.EstablecerImporte(2500m).EsCorrecto.Should().BeTrue();
        o.Importe.Should().Be(2500m);
    }

    [Fact]
    public void Establecer_importe_negativo_falla()
    {
        var o = ObjetivoVenta.Crear(Empresa, 2026, 1, null, 1000m).Valor;

        var r = o.EstablecerImporte(-1m);
        r.EsFallo.Should().BeTrue();
        o.Importe.Should().Be(1000m); // no cambia
    }
}
