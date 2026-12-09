using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Terceros.Tests;

public class CondicionesTerceroTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid Empresa = Guid.NewGuid();

    [Fact]
    public void Establecer_guarda_cuenta_forma_y_dias()
    {
        var c = CondicionesTerceroEmpresa.Crear(Empresa, TipoTercero.Cliente, Guid.NewGuid(), Reloj).Valor;
        var forma = Guid.NewGuid();
        var r = c.Establecer("  43000001  ", forma, 30, 5, null, Reloj);

        r.EsCorrecto.Should().BeTrue();
        c.CuentaContable.Should().Be("43000001");
        c.FormaPagoId.Should().Be(forma);
        c.DiasVencimiento.Should().Be(30);
        c.DiaVencimientoFijo.Should().Be(5);
    }

    [Fact]
    public void Establecer_normaliza_iban_a_mayusculas_sin_espacios()
    {
        var c = CondicionesTerceroEmpresa.Crear(Empresa, TipoTercero.Cliente, Guid.NewGuid(), Reloj).Valor;
        c.Establecer(null, null, 0, 0, "es76 2100 0418 4502 0005 1332", Reloj);
        c.IbanDomiciliacion.Should().Be("ES7621000418450200051332");
    }

    [Fact]
    public void Establecer_rechaza_dias_fuera_de_rango()
    {
        var c = CondicionesTerceroEmpresa.Crear(Empresa, TipoTercero.Proveedor, Guid.NewGuid(), Reloj).Valor;
        c.Establecer(null, null, 400, 0, null, Reloj).EsFallo.Should().BeTrue();
    }

    [Fact]
    public void Establecer_rechaza_dia_fijo_invalido()
    {
        var c = CondicionesTerceroEmpresa.Crear(Empresa, TipoTercero.Proveedor, Guid.NewGuid(), Reloj).Valor;
        c.Establecer(null, null, 0, 40, null, Reloj).EsFallo.Should().BeTrue();
    }

    [Fact]
    public void Crear_rechaza_tercero_vacio()
    {
        CondicionesTerceroEmpresa.Crear(Empresa, TipoTercero.Cliente, Guid.Empty, Reloj).EsFallo.Should().BeTrue();
    }
}
