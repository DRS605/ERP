using AlxorCore.Informes.Aplicacion;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Informes.Tests;

/// <summary>Datos comunes de los ficheros AEAT: justificante, sustitutiva, NIF, NIF-IVA, provincia y teléfono.</summary>
public class AeatPresentacionTests
{
    [Fact]
    public void Sin_datos_el_justificante_es_modelo_ejercicio_periodo_y_0001()
    {
        var p = PresentacionAeat.Crear("349", 2026, 3, null, null, null);

        p.EsCorrecto.Should().BeTrue();
        p.Valor.Justificante.Should().Be("3492026030001");
        p.Valor.Sustituye.Should().BeNull();
        p.Valor.Contacto.Should().BeNull();
    }

    [Fact]
    public void Se_acepta_un_justificante_propio_de_13_cifras_del_modelo()
    {
        var p = PresentacionAeat.Crear("347", 2026, 0, " 3470000012345 ", null, "  Ana  ");

        p.Valor.Justificante.Should().Be("3470000012345");
        p.Valor.Contacto.Should().Be("Ana");
    }

    [Theory]
    [InlineData("347000001234")]   // 12 cifras
    [InlineData("3490000012345")]  // otro modelo
    [InlineData("347000001234A")]  // no numérico
    public void Un_justificante_mal_formado_es_error_de_validacion(string justificante)
    {
        var p = PresentacionAeat.Crear("347", 2026, 0, justificante, null, null);

        p.EsFallo.Should().BeTrue();
        p.Error.Codigo.Should().Be("aeat.justificante_invalido");
    }

    [Fact]
    public void La_sustitutiva_sin_justificante_usa_el_siguiente_al_sustituido()
    {
        var p = PresentacionAeat.Crear("190", 2026, 0, null, "1909999999999", null);

        p.Valor.Sustituye.Should().Be("1909999999999");
        p.Valor.Justificante.Should().Be("1900000000000"); // las 10 cifras finales dan la vuelta
    }

    [Fact]
    public void La_sustitutiva_no_puede_repetir_el_numero_ni_sustituir_otro_modelo()
    {
        PresentacionAeat.Crear("347", 2026, 0, "3472026000001", "3472026000001", null)
            .Error.Codigo.Should().Be("aeat.justificante_repetido");
        PresentacionAeat.Crear("347", 2026, 0, null, "3492026000001", null)
            .Error.Codigo.Should().Be("aeat.sustituye_invalido");
    }

    [Theory]
    [InlineData("B12345674", "B12345674")]
    [InlineData("es-b12345674", "B12345674")]
    [InlineData(" 12.345.678-Z ", "12345678Z")]
    [InlineData(null, "")]
    public void El_NIF_se_compacta_y_pierde_el_prefijo_ES(string? entrada, string esperado) =>
        IdentificadorAeat.Nif(entrada).Should().Be(esperado);

    [Theory]
    [InlineData("DE123456789", "ES", "DE123456789")]
    [InlineData("de 123 456 789", null, "DE123456789")]
    [InlineData("12345678901", "FR", "FR12345678901")]   // sin prefijo: país de la ficha
    [InlineData("GR094259216", "GR", "EL094259216")]     // Grecia en el VIES es EL
    [InlineData("ESB12345674", "ES", null)]              // España no es intracomunitario
    [InlineData("CHE123456789", "CH", null)]             // fuera de la UE
    [InlineData("12345678901", "ES", null)]              // sin prefijo y ficha española
    [InlineData(null, "DE", null)]
    public void Operador_intracomunitario_solo_con_NIF_IVA_de_otro_estado_de_la_UE(string? nifIva, string? pais, string? esperado) =>
        IdentificadorAeat.OperadorIntracomunitario(nifIva, pais).Should().Be(esperado);

    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("ES", true)]
    [InlineData("España", true)]
    [InlineData("FR", false)]
    [InlineData("Portugal", false)]
    public void Es_espana(string? pais, bool esperado) => IdentificadorAeat.EsEspana(pais).Should().Be(esperado);

    [Theory]
    [InlineData("03201", "Valencia", "03")]   // manda el código postal
    [InlineData("28001", null, "28")]
    [InlineData("", "Málaga", "29")]
    [InlineData("99999", "Cádiz", "11")]      // CP fuera de rango: el nombre
    [InlineData("1234", "Provincia rara", "99")]
    [InlineData(null, null, "99")]
    public void La_provincia_sale_del_codigo_postal_o_del_nombre(string? cp, string? provincia, string esperado) =>
        ProvinciasAeat.Resolver(cp, provincia).Should().Be(esperado);

    [Theory]
    [InlineData("965 12 34 56", "965123456")]
    [InlineData("+34 600-123-456", "600123456")]
    [InlineData("0034965123456", "965123456")]
    [InlineData("12345", null)]
    [InlineData(null, null)]
    public void El_telefono_se_queda_en_9_cifras(string? entrada, string? esperado) =>
        IdentificadorAeat.Telefono(entrada).Should().Be(esperado);
}
