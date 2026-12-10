using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Terceros.Tests;

public class TransportistaTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid Grupo = Guid.NewGuid();

    [Fact]
    public void Crear_recorta_normaliza_y_queda_activo()
    {
        var r = Transportista.Crear(Grupo, "  SEUR  ", " seur ", " B12345678 ", " 900 100 200 ", " logistica@seur.es ", Reloj);

        r.EsCorrecto.Should().BeTrue();
        r.Valor.Nombre.Should().Be("SEUR");
        r.Valor.Codigo.Should().Be("SEUR");
        r.Valor.NifFiscal.Should().Be("B12345678");
        r.Valor.Telefono.Should().Be("900 100 200");
        r.Valor.Email.Should().Be("logistica@seur.es");
        r.Valor.Activo.Should().BeTrue();
    }

    [Fact]
    public void Crear_falla_si_el_nombre_esta_vacio()
    {
        Transportista.Crear(Grupo, "   ", null, null, null, null, Reloj).EsFallo.Should().BeTrue();
    }

    [Fact]
    public void Crear_deja_campos_opcionales_nulos_si_vacios()
    {
        var t = Transportista.Crear(Grupo, "MRW", null, "  ", "  ", "  ", Reloj).Valor;

        t.Codigo.Should().BeNull();
        t.NifFiscal.Should().BeNull();
        t.Telefono.Should().BeNull();
        t.Email.Should().BeNull();
    }

    [Fact]
    public void Actualizar_cambia_datos_y_estado()
    {
        var t = Transportista.Crear(Grupo, "MRW", null, null, null, null, Reloj).Valor;

        var r = t.Actualizar("MRW Express", "MRW", "A11111111", "600123123", "info@mrw.es", false, Reloj);

        r.EsCorrecto.Should().BeTrue();
        t.Nombre.Should().Be("MRW Express");
        t.Telefono.Should().Be("600123123");
        t.Activo.Should().BeFalse();
    }
}
