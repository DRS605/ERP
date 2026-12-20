using AlxorCore.Contabilidad.Aplicacion;
using AlxorCore.Contabilidad.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Resultados;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Contabilidad.Tests;

/// <summary>
/// Cuenta de gasto (o de ingreso) fijada en un documento pendiente —la del proveedor en esta empresa o la que elige el
/// contable— y las reglas del plan contable que deciden si se puede usar.
/// </summary>
public sealed class CuentaResultadoTests
{
    private static readonly Guid Empresa = Guid.NewGuid();
    private static readonly DateTimeOffset Ahora = new(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);

    private static DocumentoContabilizable Gasto(string? cuenta) => new(
        SentidoContable.Compra, "Gasto", Guid.NewGuid(), "Seguro nave", Guid.NewGuid(), "Mapfre",
        new DateOnly(2026, 12, 1), 300m, "IVA0", 0m, 0m, 0m, 300m, CuentaResultado: cuenta);

    [Fact]
    public void El_documento_guarda_la_cuenta_que_trae_y_una_en_blanco_es_que_no_hay()
    {
        DocumentoPendiente.Crear(Empresa, Gasto(" 62500001 "), Ahora).CuentaResultado.Should().Be("62500001");
        DocumentoPendiente.Crear(Empresa, Gasto("   "), Ahora).CuentaResultado.Should().BeNull();
        DocumentoPendiente.Crear(Empresa, Gasto(null), Ahora).CuentaResultado.Should().BeNull();
        DocumentoPendienteDto.Desde(DocumentoPendiente.Crear(Empresa, Gasto("625"), Ahora)).CuentaResultado.Should().Be("625");
    }

    [Fact]
    public void El_contable_cambia_o_quita_la_cuenta_mientras_esta_pendiente()
    {
        var doc = DocumentoPendiente.Crear(Empresa, Gasto("62500001"), Ahora);

        doc.CambiarCuentaResultado(" 629000000001 ").EsCorrecto.Should().BeTrue();
        doc.CuentaResultado.Should().Be("629000000001");
        doc.CambiarCuentaResultado("").EsCorrecto.Should().BeTrue();
        doc.CuentaResultado.Should().BeNull();
    }

    [Theory]
    [InlineData("62")]
    [InlineData("62a0001")]
    [InlineData("6290000000001")]
    [InlineData("629 0001")]
    public void Una_cuenta_mal_escrita_no_se_acepta(string cuenta)
    {
        var doc = DocumentoPendiente.Crear(Empresa, Gasto("62500001"), Ahora);

        doc.CambiarCuentaResultado(cuenta).Error.Codigo.Should().Be("pendiente.cuenta_invalida");
        doc.CuentaResultado.Should().Be("62500001");
    }

    [Fact]
    public void Contabilizado_ya_no_se_cambia_la_cuenta()
    {
        var doc = DocumentoPendiente.Crear(Empresa, Gasto("62500001"), Ahora);
        doc.MarcarContabilizado(Guid.NewGuid());

        var r = doc.CambiarCuentaResultado("62900001");

        r.Error.Codigo.Should().Be("pendiente.ya_contabilizado");
        r.Error.Tipo.Should().Be(TipoError.Conflicto);
        doc.CuentaResultado.Should().Be("62500001");
    }

    [Fact]
    public void La_columna_admite_el_codigo_mas_largo_del_plan()
        => DocumentoPendiente.LongitudMaximaCuenta.Should().Be(Cuenta.LongitudMaximaCodigo);

    [Fact]
    public void La_cuenta_o_la_mas_larga_de_la_que_cuelga()
    {
        var plan = new HashSet<string>(StringComparer.Ordinal) { "629", "6290001", "625" };

        PlanContable.CuentaOPadre(plan, "6290001").Should().Be("6290001");
        PlanContable.CuentaOPadre(plan, "62900012").Should().Be("6290001");
        PlanContable.CuentaOPadre(plan, "62900099").Should().Be("629");
        PlanContable.CuentaOPadre(plan, "62500001").Should().Be("625");
        PlanContable.CuentaOPadre(plan, "62").Should().BeNull();
        PlanContable.CuentaOPadre(plan, "6050001").Should().BeNull();
    }

    [Theory]
    [InlineData("62900077", true)]  // cuelga de la 629 del plan básico
    [InlineData("625", true)]       // cuenta del PGC: se da de alta al contabilizar
    [InlineData("62500001", true)]  // subcuenta de una del PGC
    [InlineData("21300001", true)]  // inmovilizado del PGC
    [InlineData("70000005", true)]  // cuelga de la 700 del plan básico
    [InlineData("6990000", true)]   // 699 «Pérdidas por deterioro de créditos a corto plazo» es del PGC
    [InlineData("6050001", false)]  // 605 no existe en el PGC ni en el plan
    [InlineData("8000001", false)]
    [InlineData("62", false)]
    [InlineData("62x", false)]
    [InlineData("", false)]
    public void Se_admite_si_esta_en_el_plan_cuelga_de_el_o_es_del_PGC(string codigo, bool admitida)
        => PlanContable.Admite([], codigo).Should().Be(admitida);

    [Fact]
    public void Una_subcuenta_propia_de_la_empresa_tambien_se_admite()
    {
        PlanContable.Admite(["6050"], "60500001").Should().BeTrue();
        PlanContable.Admite([], "60500001").Should().BeFalse();
    }

    [Fact]
    public void El_catalogo_del_PGC_es_de_cuentas_de_tres_digitos_de_los_grupos_2_y_6_con_su_nombre_oficial()
    {
        PlanGeneralContable.CuentasGastoEInversion.Should().NotBeEmpty();
        PlanGeneralContable.CuentasGastoEInversion.Keys.Should().OnlyContain(c => c.Length == 3 && (c[0] == '6' || c[0] == '2'));
        PlanGeneralContable.CuentasGastoEInversion.Values.Should().OnlyContain(n => n.Length > 0);
        PlanGeneralContable.CuentasGastoEInversion["625"].Should().Be("Primas de seguros");
        PlanGeneralContable.CuentasGastoEInversion["631"].Should().Be("Otros tributos");
    }
}
