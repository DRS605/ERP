using AlxorCore.Contabilidad.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Contabilidad.Tests;

public sealed class PresupuestoCuentaTests
{
    private static readonly Guid Empresa = Guid.NewGuid();

    [Fact]
    public void Se_crea_para_una_cuenta_de_gestion()
    {
        var r = PresupuestoCuenta.Crear(Empresa, 2026, "600", 12000m);

        r.EsCorrecto.Should().BeTrue();
        r.Valor.CuentaCodigo.Should().Be("600");
        r.Valor.Ejercicio.Should().Be(2026);
        r.Valor.ImporteAnual.Should().Be(12000m);
    }

    [Theory]
    [InlineData("430")] // activo, no es de gestión
    [InlineData("572")] // tesorería
    [InlineData("129")] // resultado
    public void No_se_presupuestan_cuentas_que_no_sean_de_gestion(string cuenta)
    {
        var r = PresupuestoCuenta.Crear(Empresa, 2026, cuenta, 1000m);

        r.EsFallo.Should().BeTrue();
        r.Error.Codigo.Should().Be("presupuesto.cuenta_no_gestion");
    }

    [Fact]
    public void No_admite_importe_negativo()
    {
        var r = PresupuestoCuenta.Crear(Empresa, 2026, "700", -1m);

        r.EsFallo.Should().BeTrue();
        r.Error.Codigo.Should().Be("presupuesto.importe_negativo");
    }

    [Fact]
    public void Cambiar_importe_actualiza_el_valor()
    {
        var p = PresupuestoCuenta.Crear(Empresa, 2026, "705", 5000m).Valor;

        p.CambiarImporte(8000m).EsCorrecto.Should().BeTrue();

        p.ImporteAnual.Should().Be(8000m);
    }
}
