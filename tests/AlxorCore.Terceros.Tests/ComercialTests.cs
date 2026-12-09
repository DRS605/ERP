using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Terceros.Tests;

public class ComercialTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid Grupo = Guid.NewGuid();

    [Fact]
    public void Crear_recorta_nombre_y_email_y_queda_activo()
    {
        var r = Comercial.Crear(Grupo, "  Juan Ruiz  ", "  juan@demo.es  ", 5m, Reloj);

        r.EsCorrecto.Should().BeTrue();
        r.Valor.Nombre.Should().Be("Juan Ruiz");
        r.Valor.Email.Should().Be("juan@demo.es");
        r.Valor.ComisionPorcentaje.Should().Be(5m);
        r.Valor.Activo.Should().BeTrue();
    }

    [Fact]
    public void Crear_deja_email_nulo_si_esta_vacio()
    {
        Comercial.Crear(Grupo, "Ana", "   ", 0m, Reloj).Valor.Email.Should().BeNull();
    }

    [Fact]
    public void Crear_falla_si_el_nombre_esta_vacio()
    {
        Comercial.Crear(Grupo, "   ", null, 5m, Reloj).EsFallo.Should().BeTrue();
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(101)]
    public void Crear_falla_si_la_comision_esta_fuera_de_rango(decimal comision)
    {
        Comercial.Crear(Grupo, "Juan", null, comision, Reloj).EsFallo.Should().BeTrue();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(100)]
    public void Crear_admite_los_limites_de_comision(decimal comision)
    {
        Comercial.Crear(Grupo, "Juan", null, comision, Reloj).EsCorrecto.Should().BeTrue();
    }

    [Fact]
    public void Actualizar_cambia_datos_y_estado()
    {
        var c = Comercial.Crear(Grupo, "Juan Ruiz", "juan@demo.es", 5m, Reloj).Valor;

        var r = c.Actualizar("Juan R. Ruiz", "nuevo@demo.es", 7.5m, false, Reloj);

        r.EsCorrecto.Should().BeTrue();
        c.Nombre.Should().Be("Juan R. Ruiz");
        c.Email.Should().Be("nuevo@demo.es");
        c.ComisionPorcentaje.Should().Be(7.5m);
        c.Activo.Should().BeFalse();
    }

    [Fact]
    public void Actualizar_falla_si_la_comision_es_invalida()
    {
        var c = Comercial.Crear(Grupo, "Juan", null, 5m, Reloj).Valor;

        c.Actualizar("Juan", null, 150m, true, Reloj).EsFallo.Should().BeTrue();
    }
}
