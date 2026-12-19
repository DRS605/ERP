using AlxorCore.Nucleo.Comun;
using AlxorCore.Organizacion.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Organizacion.Tests.Dominio;

public class NifTests
{
    [Theory]
    [InlineData("12345678Z")]      // DNI válido
    [InlineData("  12345678-z ")]  // se normaliza (mayúsculas, sin espacios ni guiones)
    [InlineData("X1234567L")]      // NIE válido
    [InlineData("B12345674")]      // CIF válido (control numérico)
    public void Crear_acepta_identificadores_validos(string entrada)
    {
        Nif.Crear(entrada).EsCorrecto.Should().BeTrue($"«{entrada}» debería ser válido");
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("12345678A")]  // letra de control incorrecta
    [InlineData("X1234567A")]  // NIE con control incorrecto
    [InlineData("1234")]        // formato incorrecto
    [InlineData("ABCDEFGHI")]   // no es un NIF
    public void Crear_rechaza_identificadores_invalidos(string? entrada)
    {
        Nif.Crear(entrada).EsFallo.Should().BeTrue($"«{entrada}» debería ser inválido");
    }

    [Fact]
    public void Crear_normaliza_a_mayusculas()
    {
        Nif.Crear("x1234567l").Valor.Valor.Should().Be("X1234567L");
    }
}

public class NifClasificarTests
{
    [Theory]
    [InlineData("12345678Z", ClaseNif.Dni)]
    [InlineData("12.345.678-z", ClaseNif.Dni)]
    [InlineData("X1234567L", ClaseNif.Nie)]
    [InlineData("B12345674", ClaseNif.Cif)]
    [InlineData("P4400900I", ClaseNif.Cif)]   // organismo público: control con letra
    [InlineData("K1234567L", ClaseNif.Especial)]  // español menor de 14 años
    [InlineData("L1234567L", ClaseNif.Especial)]  // español no residente
    [InlineData("M1234567L", ClaseNif.Especial)]  // extranjero sin NIE
    public void Clasificar_reconoce_la_clase_de_cada_NIF_valido(string entrada, ClaseNif esperada)
    {
        Nif.Clasificar(entrada).Should().Be(esperada);
        Nif.Crear(entrada).EsCorrecto.Should().BeTrue();
    }

    [Theory]
    [InlineData("K1234567A")]   // K con letra de control incorrecta
    [InlineData("B12345675")]   // CIF con dígito de control incorrecto
    [InlineData("P4400900J")]   // organismo con letra de control incorrecta
    [InlineData("DE123456789")] // NIF-IVA de otro país: no es un NIF español
    [InlineData("")]
    [InlineData(null)]
    public void Clasificar_devuelve_null_si_no_es_un_NIF_espanol_valido(string? entrada)
    {
        Nif.Clasificar(entrada).Should().BeNull();
    }

    [Theory]
    [InlineData(" b-1234 5674 ", "B12345674")]
    [InlineData("es.b/12345674", "ESB12345674")]
    [InlineData(null, "")]
    [InlineData("   ", "")]
    public void Compactar_deja_solo_letras_y_cifras_en_mayusculas(string? entrada, string esperado)
    {
        Nif.Compactar(entrada).Should().Be(esperado);
    }
}

public class PaisesUeTests
{
    [Theory]
    [InlineData("es", "ES", true)]
    [InlineData(" de ", "DE", true)]
    [InlineData("GR", "EL", true)]   // Grecia usa EL en el IVA
    [InlineData("XI", "XI", true)]   // Irlanda del Norte (mercancías)
    [InlineData("GB", "GB", false)]
    [InlineData("US", "US", false)]
    [InlineData(null, "", false)]
    public void Normaliza_y_reconoce_los_estados_de_la_UE(string? pais, string normalizado, bool esUe)
    {
        PaisesUe.Normalizar(pais).Should().Be(normalizado);
        PaisesUe.Contiene(pais).Should().Be(esUe);
    }
}
