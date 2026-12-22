using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Terceros.Tests;

public class CondicionesTerceroTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid Empresa = Guid.NewGuid();

    private static CondicionesTerceroEmpresa Nuevas(TipoTercero tipo = TipoTercero.Cliente) =>
        CondicionesTerceroEmpresa.Crear(Empresa, tipo, Guid.NewGuid(), Reloj).Valor;

    [Fact]
    public void Establecer_guarda_forma_dias_cuentas_y_banco_propio()
    {
        var c = Nuevas();
        var forma = Guid.NewGuid();
        var cuenta = Guid.NewGuid();
        var banco = Guid.NewGuid();

        var r = c.Establecer(forma, 30, [5], cuenta, banco, null, Reloj);

        r.EsCorrecto.Should().BeTrue();
        c.FormaPagoId.Should().Be(forma);
        c.DiasVencimiento.Should().Be(30);
        c.DiasPago.Should().Equal(5);
        c.CuentaBancariaSujetoId.Should().Be(cuenta);
        c.CuentaBancariaEmpresaId.Should().Be(banco);
    }

    [Fact]
    public void Los_dias_de_pago_se_ordenan_sin_repetidos_y_sin_ceros()
    {
        var c = Nuevas();
        c.Establecer(null, 0, [25, 0, 10, 25, 5], null, null, null, Reloj).EsCorrecto.Should().BeTrue();

        c.DiasPago.Should().Equal(5, 10, 25);
        (c.DiaPago1, c.DiaPago2, c.DiaPago3).Should().Be((5, 10, 25));
    }

    [Fact]
    public void Sin_dias_de_pago_quedan_vacios()
    {
        var c = Nuevas();
        c.Establecer(null, 0, [10], null, null, null, Reloj);
        c.Establecer(null, 0, null, null, null, null, Reloj);

        c.DiasPago.Should().BeEmpty();
        (c.DiaPago1, c.DiaPago2, c.DiaPago3).Should().Be((0, 0, 0));
    }

    [Theory]
    [InlineData(32)]
    [InlineData(-1)]
    public void Rechaza_un_dia_de_pago_que_no_es_del_mes(int dia)
    {
        var r = Nuevas().Establecer(null, 0, [5, dia], null, null, null, Reloj);
        r.Error.Codigo.Should().Be("condiciones.dia_pago_invalido");
    }

    [Fact]
    public void Rechaza_mas_de_tres_dias_de_pago()
    {
        var r = Nuevas().Establecer(null, 0, [1, 10, 20, 30], null, null, null, Reloj);
        r.Error.Codigo.Should().Be("condiciones.demasiados_dias_pago");
    }

    [Fact]
    public void Rechaza_dias_de_vencimiento_fuera_de_rango()
    {
        Nuevas(TipoTercero.Proveedor).Establecer(null, 400, null, null, null, null, Reloj).Error.Codigo.Should().Be("condiciones.dias_invalidos");
        Nuevas(TipoTercero.Proveedor).Establecer(null, -1, null, null, null, null, Reloj).Error.Codigo.Should().Be("condiciones.dias_invalidos");
    }

    [Fact]
    public void Un_error_no_cambia_lo_guardado()
    {
        var c = Nuevas();
        c.Establecer(null, 30, [5], null, null, null, Reloj);
        c.Establecer(null, 60, [40], null, null, null, Reloj).EsFallo.Should().BeTrue();

        c.DiasVencimiento.Should().Be(30);
        c.DiasPago.Should().Equal(5);
    }

    [Fact]
    public void La_cuenta_de_gasto_es_del_proveedor_y_de_los_grupos_6_o_2()
    {
        var p = Nuevas(TipoTercero.Proveedor);
        p.Establecer(null, 0, null, null, null, " 62900000 ", Reloj).EsCorrecto.Should().BeTrue();
        p.CuentaGasto.Should().Be("62900000");
        p.Establecer(null, 0, null, null, null, "213", Reloj).EsCorrecto.Should().BeTrue();

        p.Establecer(null, 0, null, null, null, "43000001", Reloj).Error.Codigo.Should().Be("condiciones.cuenta_gasto_invalida");
        p.Establecer(null, 0, null, null, null, "62A", Reloj).Error.Codigo.Should().Be("condiciones.cuenta_gasto_invalida");
        p.Establecer(null, 0, null, null, null, "62", Reloj).Error.Codigo.Should().Be("condiciones.cuenta_gasto_invalida");
        p.Establecer(null, 0, null, null, null, "6290000000000001", Reloj).Error.Codigo.Should().Be("condiciones.cuenta_gasto_invalida");
        p.CuentaGasto.Should().Be("213");
    }

    [Fact]
    public void La_cuenta_de_gasto_tiene_como_mucho_los_12_digitos_de_una_cuenta_del_plan()
    {
        // El plan contable admite códigos de hasta 12 dígitos: una cuenta de gasto más larga no podría darse de alta.
        var p = Nuevas(TipoTercero.Proveedor);
        CondicionesTerceroEmpresa.LongitudMaximaCuentaGasto.Should().Be(12);
        p.Establecer(null, 0, null, null, null, "629000000001", Reloj).EsCorrecto.Should().BeTrue();
        p.CuentaGasto.Should().Be("629000000001");

        p.Establecer(null, 0, null, null, null, "6290000000001", Reloj).Error.Codigo.Should().Be("condiciones.cuenta_gasto_invalida");
        p.CuentaGasto.Should().Be("629000000001");
    }

    [Fact]
    public void Un_cliente_no_tiene_cuenta_de_gasto()
    {
        Nuevas().EstablecerTarifa(Guid.NewGuid(), Reloj).EsCorrecto.Should().BeTrue();
        Nuevas(TipoTercero.Proveedor).EstablecerTarifa(Guid.NewGuid(), Reloj).Error.Codigo.Should().Be("condiciones.tarifa_solo_cliente");
        Nuevas().Establecer(null, 0, null, null, null, "62900000", Reloj).Error.Codigo.Should().Be("condiciones.cuenta_gasto_solo_proveedor");
        Nuevas().Establecer(null, 0, null, null, null, "  ", Reloj).EsCorrecto.Should().BeTrue();
    }

    [Fact]
    public void Ids_vacios_se_guardan_como_sin_fijar()
    {
        var c = Nuevas();
        c.Establecer(Guid.Empty, 0, null, Guid.Empty, Guid.Empty, null, Reloj);

        c.FormaPagoId.Should().BeNull();
        c.CuentaBancariaSujetoId.Should().BeNull();
        c.CuentaBancariaEmpresaId.Should().BeNull();
    }

    [Fact]
    public void Olvidar_la_cuenta_del_tercero_vuelve_a_la_predeterminada()
    {
        var c = Nuevas();
        c.Establecer(null, 0, null, Guid.NewGuid(), null, null, Reloj);
        c.OlvidarCuentaBancariaSujeto(Reloj);
        c.CuentaBancariaSujetoId.Should().BeNull();
    }

    [Fact]
    public void Crear_rechaza_tercero_vacio()
    {
        CondicionesTerceroEmpresa.Crear(Empresa, TipoTercero.Cliente, Guid.Empty, Reloj).EsFallo.Should().BeTrue();
    }
}
