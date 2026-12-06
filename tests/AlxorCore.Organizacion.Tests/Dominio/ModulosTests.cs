using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Organizacion.Tests.Dominio;

public sealed class ModulosTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid Empresa = Guid.NewGuid();

    [Fact]
    public void El_catalogo_tiene_inicio_y_ajustes_como_nucleo()
    {
        CatalogoModulos.Buscar("inicio")!.Nucleo.Should().BeTrue();
        CatalogoModulos.Buscar("ajustes")!.Nucleo.Should().BeTrue();
        CatalogoModulos.Buscar("agro")!.Nucleo.Should().BeFalse();
    }

    [Fact]
    public void Agro_entra_en_plan_pyme()
    {
        CatalogoModulos.Buscar("agro")!.PlanMinimo.Should().Be(2);
        CatalogoModulos.Buscar("produccion")!.PlanMinimo.Should().Be(3);
    }

    [Fact]
    public void Crear_override_de_un_modulo_valido()
    {
        var r = ModuloEmpresa.Crear(Empresa, "produccion", activo: false, Reloj);

        r.EsCorrecto.Should().BeTrue();
        r.Valor.Clave.Should().Be("produccion");
        r.Valor.Activo.Should().BeFalse();
    }

    [Fact]
    public void No_se_puede_crear_override_de_un_modulo_inexistente()
    {
        ModuloEmpresa.Crear(Empresa, "inventado", activo: true, Reloj).EsFallo.Should().BeTrue();
    }

    [Fact]
    public void No_se_puede_desactivar_un_modulo_nucleo()
    {
        ModuloEmpresa.Crear(Empresa, "ajustes", activo: false, Reloj).EsFallo.Should().BeTrue();
    }

    [Fact]
    public void Establecer_cambia_el_estado_del_override()
    {
        var m = ModuloEmpresa.Crear(Empresa, "proyectos", activo: false, Reloj).Valor;

        m.Establecer(true, Reloj).EsCorrecto.Should().BeTrue();
        m.Activo.Should().BeTrue();
    }
}
