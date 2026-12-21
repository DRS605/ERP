using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Personalizacion.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Personalizacion.Tests;

public class ReglaCampoEstandarTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid Empresa = Guid.NewGuid();

    [Fact]
    public void Crear_marca_obligatorio_un_campo_de_serie_valido()
    {
        var r = ReglaCampoEstandar.Crear(Empresa, "cliente", "nif", true, Reloj);

        r.EsCorrecto.Should().BeTrue();
        r.Valor.Entidad.Should().Be("cliente");
        r.Valor.Clave.Should().Be("nif");
        r.Valor.Obligatorio.Should().BeTrue();
    }

    [Fact]
    public void Crear_falla_si_la_entidad_no_existe()
    {
        ReglaCampoEstandar.Crear(Empresa, "inventada", "nif", true, Reloj).EsFallo.Should().BeTrue();
    }

    [Fact]
    public void Crear_falla_si_el_campo_no_es_de_serie_en_esa_entidad()
    {
        // «iban» no está en el catálogo de artículos.
        ReglaCampoEstandar.Crear(Empresa, "articulo", "iban", true, Reloj).EsFallo.Should().BeTrue();
    }

    [Fact]
    public void Establecer_cambia_la_obligatoriedad()
    {
        var regla = ReglaCampoEstandar.Crear(Empresa, "familia", "iva_defecto", true, Reloj).Valor;

        regla.Establecer(false, Reloj);

        regla.Obligatorio.Should().BeFalse();
    }

    [Theory]
    [InlineData("cliente", "nif", true)]
    [InlineData("articulo", "referencia", true)]
    [InlineData("familia", "iva_defecto", true)]
    [InlineData("familia", "cuenta_compras", false)] // Sus cuentas son de cada empresa y se guardan aparte.
    [InlineData("cliente", "inexistente", false)]
    [InlineData("gasto", "nif", false)]
    public void El_catalogo_reconoce_los_campos_de_serie(string entidad, string clave, bool esperado) =>
        CamposEstandarCatalogo.EsValido(entidad, clave).Should().Be(esperado);

    [Fact]
    public void El_catalogo_devuelve_la_etiqueta_legible()
    {
        CamposEstandarCatalogo.Etiqueta("cliente", "nif").Should().Be("NIF / CIF");
        // Clave desconocida: devuelve la propia clave.
        CamposEstandarCatalogo.Etiqueta("cliente", "zzz").Should().Be("zzz");
    }

    [Fact]
    public void Las_entidades_sin_campos_de_serie_devuelven_lista_vacia()
    {
        CamposEstandarCatalogo.PorEntidad("gasto").Should().BeEmpty();
        CamposEstandarCatalogo.PorEntidad(null).Should().BeEmpty();
    }
}
