using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Terceros.Tests;

/// <summary>Catálogo de claves de retención (190/115) y su uso en la ficha del proveedor.</summary>
public class ClaveRetencionTests
{
    private static readonly IReloj Reloj = new RelojFijo();

    [Fact]
    public void El_catalogo_cubre_profesionales_actividades_agrarias_y_alquileres()
    {
        ClaveRetencion.Todas.Select(c => c.Codigo).Should().Equal("G01", "G02", "G03", "H01", "H02", "H03", "H04", "ARR");
        ClaveRetencion.Todas.Where(c => c.Codigo != "ARR").Should().OnlyContain(c => c.Modelo == ModeloRetencion.Modelo111);
        ClaveRetencion.PorCodigoClave("ARR").Valor.Modelo.Should().Be(ModeloRetencion.Modelo115);
        ClaveRetencion.PorDefecto.Codigo.Should().Be("G01");
    }

    [Fact]
    public void Las_subclaves_H_son_las_del_diseno_de_registro_del_190()
    {
        // AEAT, diseño del 190: 01 agrícola o ganadera, 02 porcino y avicultura, 03 forestal, 04 estimación objetiva.
        ClaveRetencion.AgricolaGanadera.Codigo.Should().Be("H01");
        ClaveRetencion.PorcinoAvicultura.Codigo.Should().Be("H02");
        ClaveRetencion.Forestal.Codigo.Should().Be("H03");
        ClaveRetencion.EstimacionObjetiva.Codigo.Should().Be("H04");
        ClaveRetencion.Todas.Where(c => c.Clave == "H").Should().OnlyContain(c => c.Codigo == c.Clave + c.Subclave);
    }

    [Theory]
    [InlineData("H02", "H", "02")]
    [InlineData("g03", "G", "03")]
    [InlineData(" H04 ", "H", "04")]
    public void Separa_clave_y_subclave_del_190(string codigo, string clave, string subclave)
    {
        var c = ClaveRetencion.PorCodigoClave(codigo);

        c.EsCorrecto.Should().BeTrue();
        c.Valor.Clave.Should().Be(clave);
        c.Valor.Subclave.Should().Be(subclave);
    }

    [Fact]
    public void Normalizar_deja_vacio_como_null_y_rechaza_lo_desconocido()
    {
        ClaveRetencion.Normalizar(null).Valor.Should().BeNull();
        ClaveRetencion.Normalizar("  ").Valor.Should().BeNull();
        ClaveRetencion.Normalizar("h01").Valor.Should().Be("H01");

        var mal = ClaveRetencion.Normalizar("G9");
        mal.EsFallo.Should().BeTrue();
        mal.Error.Codigo.Should().Be("retencion.clave_invalida");
        mal.Error.Mensaje.Should().Contain("G01").And.Contain("ARR");
    }

    [Fact]
    public void DeCodigoOPorDefecto_cae_en_G01()
    {
        ClaveRetencion.DeCodigoOPorDefecto(null).Codigo.Should().Be("G01");
        ClaveRetencion.DeCodigoOPorDefecto("XX").Codigo.Should().Be("G01");
        ClaveRetencion.DeCodigoOPorDefecto("arr").Codigo.Should().Be("ARR");
    }

    [Fact]
    public void La_ficha_del_proveedor_guarda_su_clave_y_rechaza_una_invalida()
    {
        var p = Proveedor.Crear(Guid.NewGuid(), "Inmuebles Centro SL", "B11111111", null, Direccion.Vacia, 19m, FormaPago.Transferencia, Reloj).Valor;

        p.EstablecerClaveRetencion("arr").EsCorrecto.Should().BeTrue();
        p.ClaveRetencion.Should().Be("ARR");

        p.EstablecerClaveRetencion("Z1").EsFallo.Should().BeTrue();
        p.ClaveRetencion.Should().Be("ARR");

        p.EstablecerClaveRetencion(null).EsCorrecto.Should().BeTrue();
        p.ClaveRetencion.Should().BeNull();
    }
}
