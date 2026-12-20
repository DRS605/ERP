using AlxorCore.Tesoreria.Aplicacion;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Tesoreria.Tests;

/// <summary>La cuenta de cargo (ordenante) de una remesa de pagos y el BIC que va en el fichero.</summary>
public sealed class CuentaCargoPagoTests
{
    [Fact]
    public void El_BIC_es_el_escrito_en_la_cuenta()
        => new CuentaCargoPago(Guid.NewGuid(), "ES9121000418450200051332", " CAIXESBBXXX ").Bic.Should().Be("CAIXESBBXXX");

    [Fact]
    public void Sin_BIC_escrito_se_deduce_de_la_entidad_del_IBAN()
    {
        new CuentaCargoPago(Guid.NewGuid(), "ES9121000418450200051332").Bic.Should().Be("CAIXESBBXXX");
        new CuentaCargoPago(null, "ES9100491500051234567892", "  ").Bic.Should().Be("BSCHESMMXXX");
    }

    [Fact]
    public void Con_una_entidad_desconocida_no_hay_BIC_y_el_fichero_lleva_NOTPROVIDED()
        => new CuentaCargoPago(null, "DE89370400440532013000").Bic.Should().BeNull();
}
