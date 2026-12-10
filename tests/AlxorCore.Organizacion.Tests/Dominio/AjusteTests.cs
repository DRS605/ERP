using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Organizacion.Tests.Dominio;

/// <summary>Pruebas de dominio del registro de <b>ajustes</b> (catálogo tipado + validación de valor).</summary>
public class AjusteTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid Grupo = Guid.NewGuid();

    [Fact]
    public void El_catalogo_define_las_claves_esperadas()
    {
        CatalogoAjustes.Buscar(CatalogoAjustes.DecimalesPrecios).Should().NotBeNull();
        CatalogoAjustes.Buscar(CatalogoAjustes.DivisaFuncional)!.Tipo.Should().Be(TipoAjuste.Texto);
        CatalogoAjustes.Buscar(CatalogoAjustes.VentasPreciosIvaIncluido)!.Tipo.Should().Be(TipoAjuste.Booleano);
        CatalogoAjustes.Buscar("inexistente").Should().BeNull();
    }

    [Fact]
    public void Crear_con_clave_desconocida_falla()
    {
        Ajuste.Crear(Grupo, null, "no.existe", "x", Reloj).EsFallo.Should().BeTrue();
    }

    [Fact]
    public void Un_entero_con_valor_no_numerico_falla()
    {
        Ajuste.Crear(Grupo, null, CatalogoAjustes.DecimalesPrecios, "abc", Reloj).EsFallo.Should().BeTrue();
    }

    [Fact]
    public void Un_entero_valido_se_normaliza()
    {
        var r = Ajuste.Crear(Grupo, null, CatalogoAjustes.DecimalesPrecios, " 3 ", Reloj);
        r.EsCorrecto.Should().BeTrue();
        r.Valor.Valor.Should().Be("3");
        r.Valor.EmpresaId.Should().BeNull();
    }

    [Fact]
    public void Un_booleano_acepta_1_y_0_y_los_normaliza()
    {
        Ajuste.Crear(Grupo, null, CatalogoAjustes.VentasPreciosIvaIncluido, "1", Reloj).Valor.Valor.Should().Be("true");
        Ajuste.Crear(Grupo, null, CatalogoAjustes.VentasPreciosIvaIncluido, "0", Reloj).Valor.Valor.Should().Be("false");
        Ajuste.Crear(Grupo, null, CatalogoAjustes.VentasPreciosIvaIncluido, "noesbool", Reloj).EsFallo.Should().BeTrue();
    }

    [Fact]
    public void Establecer_valor_valida_contra_el_tipo()
    {
        var a = Ajuste.Crear(Grupo, null, CatalogoAjustes.DecimalesPrecios, "2", Reloj).Valor;
        a.EstablecerValor("abc", Reloj).EsFallo.Should().BeTrue();
        a.EstablecerValor("4", Reloj).EsCorrecto.Should().BeTrue();
        a.Valor.Should().Be("4");
    }

    [Fact]
    public void Un_override_de_empresa_conserva_la_empresa()
    {
        var empresa = Guid.NewGuid();
        var r = Ajuste.Crear(Grupo, empresa, CatalogoAjustes.DivisaFuncional, "USD", Reloj);
        r.EsCorrecto.Should().BeTrue();
        r.Valor.EmpresaId.Should().Be(empresa);
        r.Valor.GrupoId.Should().Be(Grupo);
    }
}
