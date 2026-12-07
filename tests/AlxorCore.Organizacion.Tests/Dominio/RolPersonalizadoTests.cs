using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Organizacion.Tests.Dominio;

public sealed class RolPersonalizadoTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid Empresa = Guid.NewGuid();

    [Fact]
    public void Crear_con_nombre_y_permisos_validos()
    {
        var r = RolPersonalizado.Crear(Empresa, "  Almacén  ", [Permisos.InventarioLeer, Permisos.InventarioGestionar], Reloj);

        r.EsCorrecto.Should().BeTrue();
        r.Valor.Nombre.Should().Be("Almacén");
        r.Valor.Permisos.Should().BeEquivalentTo(new[] { Permisos.InventarioLeer, Permisos.InventarioGestionar });
    }

    [Fact]
    public void Crear_descarta_permisos_desconocidos()
    {
        var r = RolPersonalizado.Crear(Empresa, "Mixto", [Permisos.FacturaLeer, "permiso.inventado", Permisos.FacturaLeer], Reloj);

        r.EsCorrecto.Should().BeTrue();
        r.Valor.Permisos.Should().Equal(Permisos.FacturaLeer); // sin duplicados ni desconocidos
    }

    [Fact]
    public void Crear_falla_sin_nombre_o_sin_permisos_validos()
    {
        RolPersonalizado.Crear(Empresa, "  ", [Permisos.FacturaLeer], Reloj).EsFallo.Should().BeTrue();
        RolPersonalizado.Crear(Empresa, "Vacío", ["nada.valido"], Reloj).EsFallo.Should().BeTrue();
        RolPersonalizado.Crear(Empresa, "Sin permisos", [], Reloj).EsFallo.Should().BeTrue();
    }

    [Fact]
    public void Actualizar_cambia_nombre_y_permisos()
    {
        var rol = RolPersonalizado.Crear(Empresa, "Comercial", [Permisos.FacturaLeer], Reloj).Valor;

        var act = rol.Actualizar("Comercial senior", [Permisos.FacturaLeer, Permisos.FacturaCrear, Permisos.FacturaEmitir], Reloj);

        act.EsCorrecto.Should().BeTrue();
        rol.Nombre.Should().Be("Comercial senior");
        rol.Permisos.Should().HaveCount(3);
    }

    [Fact]
    public void El_catalogo_de_permisos_cubre_todos_los_permisos()
    {
        var enCatalogo = CatalogoPermisos.Todos.Select(p => p.Codigo).ToHashSet();
        enCatalogo.Should().BeEquivalentTo(Permisos.Todos);
    }
}
