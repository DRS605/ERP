using AlxorCore.Gastos.Dominio;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Gastos.Tests;

public sealed class GastoModificacionTests
{
    private static readonly Guid Empresa = Guid.NewGuid();
    private static readonly IReloj Reloj = new RelojFijo();

    private static Gasto Nuevo() =>
        Gasto.Registrar(Empresa, null, "Prov SL", "Concepto", new DateOnly(2026, 6, 1), 100m, "IVA21", 0m, Reloj).Valor;

    [Fact]
    public void Modificar_cambia_los_datos_no_contables()
    {
        var g = Nuevo();
        var baseAntes = g.BaseImponible; var totalAntes = g.Total;
        var r = g.Modificar("Nuevo concepto", new DateOnly(2026, 7, 2), null, "Otro proveedor", Reloj);
        r.EsCorrecto.Should().BeTrue();
        g.Concepto.Should().Be("Nuevo concepto");
        g.Fecha.Should().Be(new DateOnly(2026, 7, 2));
        g.ProveedorTexto.Should().Be("Otro proveedor");
        // Los importes no se tocan.
        g.BaseImponible.Should().Be(baseAntes);
        g.Total.Should().Be(totalAntes);
    }

    [Fact]
    public void Modificar_exige_concepto()
    {
        var g = Nuevo();
        g.Modificar("  ", new DateOnly(2026, 7, 2), null, null, Reloj).EsFallo.Should().BeTrue();
    }

    [Fact]
    public void No_se_modifica_un_gasto_anulado()
    {
        var g = Nuevo();
        g.Anular(Reloj);
        var r = g.Modificar("X", new DateOnly(2026, 7, 2), null, null, Reloj);
        r.EsFallo.Should().BeTrue();
        r.Error.Codigo.Should().Be("gasto.no_modificable");
    }
}
