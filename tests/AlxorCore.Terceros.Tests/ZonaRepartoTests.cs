using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Terceros.Tests;

public class ZonaRepartoTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid Grupo = Guid.NewGuid();

    [Fact]
    public void Crear_recorta_nombre_normaliza_codigo_y_queda_activa()
    {
        var r = ZonaReparto.Crear(Grupo, "  Zona Norte  ", " nte ", 3, 2, Reloj);

        r.EsCorrecto.Should().BeTrue();
        r.Valor.Nombre.Should().Be("Zona Norte");
        r.Valor.Codigo.Should().Be("NTE");
        r.Valor.DiaReparto.Should().Be(3);
        r.Valor.Orden.Should().Be(2);
        r.Valor.Activa.Should().BeTrue();
    }

    [Fact]
    public void Crear_admite_dia_nulo()
    {
        ZonaReparto.Crear(Grupo, "Sin día", null, null, 0, Reloj).EsCorrecto.Should().BeTrue();
    }

    [Fact]
    public void Crear_falla_si_el_nombre_esta_vacio()
    {
        ZonaReparto.Crear(Grupo, "   ", null, null, 0, Reloj).EsFallo.Should().BeTrue();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(8)]
    public void Crear_falla_si_el_dia_esta_fuera_de_rango(int dia)
    {
        ZonaReparto.Crear(Grupo, "Zona", null, dia, 0, Reloj).EsFallo.Should().BeTrue();
    }

    [Fact]
    public void Actualizar_cambia_datos_y_estado()
    {
        var z = ZonaReparto.Crear(Grupo, "Zona", null, null, 0, Reloj).Valor;

        var r = z.Actualizar("Zona Sur", "SUR", 5, 1, false, Reloj);

        r.EsCorrecto.Should().BeTrue();
        z.Nombre.Should().Be("Zona Sur");
        z.DiaReparto.Should().Be(5);
        z.Orden.Should().Be(1);
        z.Activa.Should().BeFalse();
    }
}
