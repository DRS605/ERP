using AlxorCore.Contabilidad.Aplicacion;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Contabilidad.Tests;

public class RaizAcreedorTests
{
    [Theory]
    [InlineData(TipoTerceroContable.Cliente, "430")]
    [InlineData(TipoTerceroContable.Proveedor, "400")]
    [InlineData(TipoTerceroContable.Acreedor, "410")]
    [InlineData(TipoTerceroContable.Trabajador, "465")]
    public void La_raiz_contable_depende_del_tipo_de_tercero(TipoTerceroContable tipo, string raiz) =>
        SubcuentasTerceros.Raiz(tipo).Should().Be(raiz);
}
