using AlxorCore.Nucleo.Comun;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Terceros.Tests;

/// <summary>V2d3: el idioma de una ficha, los nombres en otros idiomas y el país de un domicilio.</summary>
public class IdiomasTests
{
    [Theory]
    [InlineData(null, null)]
    [InlineData(" ", null)]
    [InlineData("es", null)]                 // sin idioma es en español
    [InlineData("Español", null)]
    [InlineData("EN", "en")]
    [InlineData("alemán", "de")]
    public void El_idioma_se_elige_por_su_codigo_o_por_su_nombre(string? escrito, string? esperado) => Idiomas.Leer(escrito).Valor.Should().Be(esperado);

    [Fact]
    public void Uno_que_no_hay_se_dice() => Idiomas.Leer("ruso").Error.Codigo.Should().Be("idioma.desconocido");

    [Theory]
    [InlineData(null, "fr", "fr")]
    [InlineData("es", "fr", null)]
    [InlineData("en", "fr", "en")]
    public void Al_imprimir_manda_el_que_se_pide(string? pedido, string? suyo, string? esperado) => Idiomas.Elegir(pedido, suyo).Valor.Should().Be(esperado);

    [Fact]
    public void Los_nombres_en_otros_idiomas_se_guardan_sin_los_vacios()
    {
        var leidos = Traducciones.Leer(new Dictionary<string, string?> { ["EN"] = " Navel orange ", ["fr"] = " ", ["de"] = null }, 200);
        leidos.Valor.Should().BeEquivalentTo(new Dictionary<string, string> { ["en"] = "Navel orange" });
        Traducciones.Leer(null, 200).Valor.Should().BeEmpty();
        Traducciones.Leer(new Dictionary<string, string?> { ["es"] = "Naranja" }, 200).Error.Codigo.Should().Be("idioma.espanol_no_se_traduce");
        Traducciones.Leer(new Dictionary<string, string?> { ["xx"] = "Naranja" }, 200).Error.Codigo.Should().Be("idioma.desconocido");
        Traducciones.Leer(new Dictionary<string, string?> { ["en"] = "Navel orange" }, 5).Error.Codigo.Should().Be("idioma.texto_largo");
    }

    [Theory]
    [InlineData(null, "DE", "Alemania")]
    [InlineData("en", "DE", "Germany")]
    [InlineData("de", "DE", "Deutschland")]
    [InlineData("en", "Alemania", "Germany")]
    [InlineData("en", "Freedonia", "Freedonia")]     // no está en la lista: como esté escrito
    public void El_pais_se_escribe_con_su_nombre(string? idioma, string pais, string esperado) => NombresDePais.En(idioma, pais).Should().Be(esperado);

    [Fact]
    public void Un_domicilio_guardado_cambia_solo_el_pais()
    {
        DomicilioEnLineas.De("Hafenstraße 12", "20457", "Hamburg", null, "DE").Should().Equal("Hafenstraße 12", "20457 Hamburg", "Alemania");
        DomicilioEnLineas.En("en", ["Hafenstraße 12", "20457 Hamburg", "DE"]).Should().Equal("Hafenstraße 12", "20457 Hamburg", "Germany");
        DomicilioEnLineas.En("en", ["Hafenstraße 12", "20457 Hamburg", "Alemania"]).Should().Equal("Hafenstraße 12", "20457 Hamburg", "Germany");
        DomicilioEnLineas.En("en", ["Calle Real 1", "Granada"]).Should().Equal("Calle Real 1", "Granada");
    }
}
