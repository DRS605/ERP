using AlxorCore.Nucleo.Comun;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Terceros.Tests;

/// <summary>V2d4: con qué número se identifica a un cliente en sus documentos y cómo se declara.</summary>
public class IdentificacionDocumentoTests
{
    [Theory]
    [InlineData("B12345674", null, "ES", false, "B12345674")]
    [InlineData("B12345674", "ESB12345674", "ES", false, "B12345674")]
    [InlineData(null, "ESB12345674", "ES", false, "B12345674")]
    [InlineData(null, "DE123456789", "DE", true, "DE123456789")]
    [InlineData(null, "de 123.456.789", "DE", true, "DE123456789")]
    [InlineData("12/345/67890", "DE123456789", "DE", false, "DE123456789")]   // su número fiscal alemán no es el del IVA
    [InlineData("12345678901", "12345678901", "FR", true, "FR12345678901")]   // escrito sin el país
    [InlineData("W0012345E", "FR12345678901", "FR", true, "FR12345678901")]   // con NIF español y NIF-IVA: el de la operación
    [InlineData("W0012345E", "FR12345678901", "FR", false, "W0012345E")]
    [InlineData(null, "GR094259216", "GR", true, "EL094259216")]
    [InlineData(null, "US591234567", "US", false, "US591234567")]
    [InlineData("59-1234567", null, "US", false, "59-1234567")]
    [InlineData(null, null, "ES", false, null)]
    [InlineData(" ", " ", "DE", true, null)]
    public void Cada_uno_va_con_el_numero_que_le_toca(string? nif, string? nifIva, string pais, bool intracomunitaria, string? esperado) =>
        IdentificacionDocumento.Elegir(nif, nifIva, pais, intracomunitaria).Should().Be(esperado);

    [Theory]
    [InlineData("B12345674", "ES", "B12345674", null, TipoIdentificacion.Nif, null)]
    [InlineData("ESB12345674", null, "B12345674", null, TipoIdentificacion.Nif, null)]
    [InlineData("X1234567L", "FR", "X1234567L", null, TipoIdentificacion.Nif, null)]                  // un NIE lo es viva donde viva
    [InlineData("DE123456789", "DE", "DE123456789", "DE", TipoIdentificacion.NifIva, "02")]
    [InlineData("EL094259216", "GR", "EL094259216", "GR", TipoIdentificacion.NifIva, "02")]           // Grecia: EL en el IVA, GR en lo demás
    [InlineData("59-1234567", "US", "591234567", "US", TipoIdentificacion.DelPais, "04")]
    [InlineData("CHE123456789", null, "CHE123456789", "CH", TipoIdentificacion.DelPais, "04")]
    [InlineData("1234567", "España", "1234567", null, TipoIdentificacion.Nif, null)]                  // mal escrito, pero de aquí
    public void Con_el_numero_y_el_pais_se_sabe_como_declararlo(string numero, string? domicilio, string limpio, string? pais, TipoIdentificacion tipo, string? clave)
    {
        var id = IdentificacionDocumento.De(numero, domicilio)!;

        (id.Numero, id.Pais, id.Tipo, id.ClaveAeat).Should().Be((limpio, pais, tipo, clave));
    }

    [Fact]
    public void Sin_numero_no_hay_identificacion() => IdentificacionDocumento.De(" - ", "DE").Should().BeNull();
}
