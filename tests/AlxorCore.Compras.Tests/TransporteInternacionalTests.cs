using AlxorCore.Compras.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Compras.Tests;

/// <summary>Los datos del transporte internacional de un albarán de compra: qué se guarda, qué no vale y qué contenedores están mal escritos.</summary>
public sealed class TransporteInternacionalTests
{
    [Fact]
    public void Se_guarda_limpio_y_sin_nada_no_hay_transporte()
    {
        var suyo = TransporteInternacional.Comprobar(new TransporteInternacional(Modo: " 1 ", Contenedor: "csqu 305438-3;CSQU3054383, tghu1234567", Medio: "  ", PaisExpedicion: "ma")).Valor!;

        suyo.Should().Be(new TransporteInternacional(Modo: "1", Contenedor: "CSQU3054383, TGHU1234567", PaisExpedicion: "MA"));
        TransporteInternacional.Comprobar(new TransporteInternacional(Medio: " ", Naturaleza: "")).Valor.Should().BeNull();
        TransporteInternacional.Comprobar(null).Valor.Should().BeNull();
    }

    [Theory]
    [InlineData("CSQU3054383", true)]
    [InlineData("CSQU3054384", false)]
    [InlineData("MSKU9070323", true)]
    [InlineData("Caja suelta", true)]
    public void El_digito_de_control_de_un_contenedor(string contenedor, bool bien) =>
        TransporteInternacional.Comprobar(new TransporteInternacional(Contenedor: contenedor)).Valor!.ContenedoresConError().Any().Should().Be(!bien);

    [Fact]
    public void Un_codigo_que_no_existe_o_un_texto_largo_no_valen()
    {
        static string? Codigo(TransporteInternacional t) => TransporteInternacional.Comprobar(t) is { EsFallo: true } r ? r.Error.Codigo : null;

        Codigo(new(Modo: "6")).Should().Be("albaran.modo_transporte");
        Codigo(new(Naturaleza: "10")).Should().Be("albaran.naturaleza");
        Codigo(new(PaisExpedicion: "XX")).Should().Be("albaran.pais");
        Codigo(new(Conocimiento: new string('9', 81))).Should().Be("albaran.texto_largo");
        Codigo(new(Contenedor: new string('9', 201))).Should().Be("albaran.texto_largo");
    }
}
