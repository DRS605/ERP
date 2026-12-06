using AlxorCore.Analitica.Dominio;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Analitica.Tests;

public sealed class RelojFijo : IReloj
{
    public DateTimeOffset AhoraUtc { get; init; } = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
}

public class CentroCosteTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid Empresa = Guid.NewGuid();

    [Fact]
    public void Crear_normaliza_el_codigo_a_mayusculas_y_queda_activo()
    {
        var r = CentroCoste.Crear(Empresa, " obra-12 ", "Obra 12", Reloj);

        r.EsCorrecto.Should().BeTrue();
        r.Valor.Codigo.Should().Be("OBRA-12");
        r.Valor.Nombre.Should().Be("Obra 12");
        r.Valor.Activo.Should().BeTrue();
    }

    [Fact]
    public void Crear_falla_sin_codigo_o_sin_nombre()
    {
        CentroCoste.Crear(Empresa, "  ", "Nombre", Reloj).EsFallo.Should().BeTrue();
        CentroCoste.Crear(Empresa, "COD", "  ", Reloj).EsFallo.Should().BeTrue();
    }

    [Fact]
    public void Actualizar_cambia_codigo_nombre_y_estado()
    {
        var c = CentroCoste.Crear(Empresa, "ADM", "Administración", Reloj).Valor;

        var r = c.Actualizar("adm2", "Administración central", activo: false, Reloj);

        r.EsCorrecto.Should().BeTrue();
        c.Codigo.Should().Be("ADM2");
        c.Nombre.Should().Be("Administración central");
        c.Activo.Should().BeFalse();
    }
}
