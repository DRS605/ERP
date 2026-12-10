using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Organizacion.Tests.Dominio;

/// <summary>Pruebas de dominio de la <b>codificación</b> de maestros: longitud de relleno y prefijo.</summary>
public class ParametroCodificacionTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid Grupo = Guid.NewGuid();

    [Fact]
    public void Formatea_con_prefijo_y_relleno()
    {
        var p = ParametroCodificacion.Crear(Grupo, "cliente", 7, "cli", Reloj).Valor;
        p.Prefijo.Should().Be("CLI"); // normalizado a mayúsculas
        p.Formatear(1).Should().Be("CLI0000001");
        p.Formatear(1234).Should().Be("CLI0001234");
    }

    [Fact]
    public void Sin_prefijo_mantiene_el_comportamiento_anterior()
    {
        var p = ParametroCodificacion.Crear(Grupo, "cliente", 4, null, Reloj).Valor;
        p.Prefijo.Should().BeEmpty();
        p.Formatear(2).Should().Be("0002");
    }

    [Fact]
    public void Prefijo_demasiado_largo_falla()
    {
        ParametroCodificacion.Crear(Grupo, "cliente", 0, "DEMASIADO", Reloj).EsFallo.Should().BeTrue();
    }

    [Fact]
    public void Prefijo_mas_longitud_no_puede_superar_doce()
    {
        ParametroCodificacion.Crear(Grupo, "cliente", 10, "CLIE", Reloj).EsFallo.Should().BeTrue(); // 4 + 10 = 14
        ParametroCodificacion.Crear(Grupo, "cliente", 8, "CLIE", Reloj).EsCorrecto.Should().BeTrue(); // 4 + 8 = 12
    }

    [Fact]
    public void Establecer_actualiza_longitud_y_prefijo()
    {
        var p = ParametroCodificacion.Crear(Grupo, "proveedor", 0, null, Reloj).Valor;
        p.Establecer(5, "PRV", Reloj).EsCorrecto.Should().BeTrue();
        p.Formatear(9).Should().Be("PRV00009");
    }
}
