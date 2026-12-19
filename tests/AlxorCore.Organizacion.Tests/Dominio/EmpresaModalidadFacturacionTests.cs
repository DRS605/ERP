using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Organizacion.Tests.Dominio;

/// <summary>B0-16: modalidad del sistema de facturación de la empresa (no VERI*FACTU, VERI*FACTU o SII).</summary>
public class EmpresaModalidadFacturacionTests
{
    private static readonly IReloj Reloj = new RelojFijo();

    private static Empresa NuevaEmpresa() =>
        Empresa.Crear(Guid.NewGuid(), Nif.Crear("B12345674").Valor, "Mi Empresa SL", Direccion.Vacia, RegimenIva.General, Reloj).Valor;

    [Fact]
    public void Una_empresa_nueva_es_no_verifactu()
    {
        NuevaEmpresa().ModalidadFacturacion.Should().Be(ModalidadFacturacion.NoVerifactu);
    }

    [Theory]
    [InlineData(ModalidadFacturacion.Verifactu)]
    [InlineData(ModalidadFacturacion.Sii)]
    [InlineData(ModalidadFacturacion.NoVerifactu)]
    public void Se_puede_elegir_cualquier_modalidad(ModalidadFacturacion modalidad)
    {
        var e = NuevaEmpresa();

        e.EstablecerModalidadFacturacion(modalidad, Reloj).EsCorrecto.Should().BeTrue();

        e.ModalidadFacturacion.Should().Be(modalidad);
    }

    [Fact]
    public void Rechaza_una_modalidad_que_no_existe()
    {
        var e = NuevaEmpresa();

        var r = e.EstablecerModalidadFacturacion((ModalidadFacturacion)9, Reloj);

        r.EsFallo.Should().BeTrue();
        r.Error.Codigo.Should().Be("empresa.modalidad_facturacion");
        e.ModalidadFacturacion.Should().Be(ModalidadFacturacion.NoVerifactu);
    }
}
