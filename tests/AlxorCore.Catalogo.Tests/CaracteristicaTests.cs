using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Catalogo.Tests;

public class CaracteristicaTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid Grupo = Guid.NewGuid();

    [Fact]
    public void Crear_normaliza_valores_sin_duplicados_ni_vacios()
    {
        var c = Caracteristica.Crear(Grupo, " Color ", new[] { "Rojo", "  Verde ", "rojo", "", "   " }, Reloj);
        c.EsCorrecto.Should().BeTrue();
        c.Valor.Nombre.Should().Be("Color");
        c.Valor.Valores.Should().Equal("Rojo", "Verde");   // "rojo" es duplicado (ignora mayúsculas); vacíos fuera
    }

    [Fact]
    public void Crear_rechaza_nombre_vacio()
    {
        Caracteristica.Crear(Grupo, "   ", new[] { "A" }, Reloj).EsFallo.Should().BeTrue();
    }

    [Fact]
    public void Actualizar_reemplaza_valores_y_estado()
    {
        var c = Caracteristica.Crear(Grupo, "Talla", new[] { "S", "M" }, Reloj).Valor;
        c.Actualizar("Talla", new[] { "S", "M", "L", "XL" }, false, Reloj).EsCorrecto.Should().BeTrue();
        c.Valores.Should().Equal("S", "M", "L", "XL");
        c.Activa.Should().BeFalse();
    }

    [Fact]
    public void Crear_sin_valores_es_valido()
    {
        var c = Caracteristica.Crear(Grupo, "Material", null, Reloj);
        c.EsCorrecto.Should().BeTrue();
        c.Valor.Valores.Should().BeEmpty();
    }
}
