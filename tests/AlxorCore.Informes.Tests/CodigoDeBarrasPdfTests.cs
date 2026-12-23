using AlxorCore.Documentos.Aplicacion;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Informes.Tests;

/// <summary>Los códigos de barras se dibujan como manda cada norma, y los formatos de etiqueta caben en su hoja.</summary>
public class CodigoDeBarrasPdfTests
{
    // Barras (1) y huecos (0), módulo a módulo.
    private static string Modulos(CodigoDeBarrasPdf codigo) => string.Concat(codigo.Anchos.Select((ancho, i) => new string(i % 2 == 0 ? '1' : '0', ancho)));

    [Fact]
    public void Un_EAN_13_lleva_su_primera_cifra_en_como_se_dibujan_las_seis_siguientes()
    {
        var codigo = CodigoDeBarrasPdf.Ean13("5901234123457")!;

        Modulos(codigo).Should().Be("101" + "0001011" + "0100111" + "0110011" + "0010011" + "0111101" + "0011101" + "01010"
            + "1100110" + "1101100" + "1000010" + "1011100" + "1001110" + "1000100" + "101");
        codigo.Ancho.Should().Be(95 + 11 + 7, "lleva a los lados los blancos que necesita el lector");
        codigo.Texto.Should().Be("5901234123457");
    }

    [Fact]
    public void Un_UPC_A_se_dibuja_como_un_EAN_13_que_empieza_por_cero()
    {
        var upc = CodigoDeBarrasPdf.Ean13("036000291452")!;

        upc.Anchos.Should().Equal(CodigoDeBarrasPdf.Ean13("0036000291452")!.Anchos);
        upc.Texto.Should().Be("036000291452", "debajo se lee como es");
    }

    [Fact]
    public void Un_EAN_8_tiene_67_modulos()
    {
        var codigo = CodigoDeBarrasPdf.Ean8("96385074")!;

        Modulos(codigo).Should().Be("101" + "0001011" + "0101111" + "0111101" + "0110111" + "01010" + "1001110" + "1110010" + "1000100" + "1011100" + "101");
    }

    [Fact]
    public void El_codigo_de_una_caja_entrelaza_sus_catorce_cifras_de_dos_en_dos()
    {
        var codigo = CodigoDeBarrasPdf.Itf14("18410000000013")!;

        // Cuatro barras de inicio, cinco barras y cinco huecos por pareja y tres de fin.
        codigo.Anchos.Should().HaveCount(4 + (7 * 10) + 3);
        // 1 (barras: ancha, tres estrechas y ancha) con 8 (huecos: ancho, dos estrechos, ancho y estrecho).
        codigo.Anchos.Skip(4).Take(10).Should().Equal(5, 5, 2, 2, 2, 2, 2, 5, 5, 2);
    }

    [Fact]
    public void Un_Code_128_acaba_con_su_simbolo_de_control()
    {
        var codigo = CodigoDeBarrasPdf.Code128("PJJ123C")!;
        var simbolos = string.Concat(codigo.Anchos);

        simbolos.Should().StartWith("211214", "empieza en el juego B, el de las letras");
        // (104 + P·1 + J·2 + J·3 + 1·4 + 2·5 + 3·6 + C·7) módulo 103 = 55.
        simbolos.Should().EndWith("311321" + "2331112");
        codigo.Anchos.Sum().Should().Be((9 * 11) + 13);
    }

    [Fact]
    public void Las_cifras_seguidas_de_un_Code_128_van_de_dos_en_dos()
    {
        var cifras = CodigoDeBarrasPdf.Code128("12345678901234")!;
        var letras = CodigoDeBarrasPdf.Code128("ABCDEFGHIJKLMN")!;

        string.Concat(cifras.Anchos).Should().StartWith("211232", "empieza en el juego C");
        cifras.Ancho.Should().BeLessThan(letras.Ancho);
    }

    [Theory]
    [InlineData("123")]
    [InlineData("59012341234AB")]
    public void Lo_que_no_tiene_sus_cifras_no_se_dibuja(string cifras)
    {
        CodigoDeBarrasPdf.Ean13(cifras).Should().BeNull();
        CodigoDeBarrasPdf.Ean8(cifras).Should().BeNull();
        CodigoDeBarrasPdf.Itf14(cifras).Should().BeNull();
    }

    [Fact]
    public void Un_Code_128_no_admite_lo_que_no_se_puede_leer()
    {
        CodigoDeBarrasPdf.Code128("").Should().BeNull();
        CodigoDeBarrasPdf.Code128("CAÑA-01").Should().BeNull("la eñe no está en su juego de caracteres");
    }

    [Fact]
    public void Las_etiquetas_de_todos_los_formatos_caben_en_su_hoja()
    {
        FormatosEtiquetas.DeArticulo.Should().OnlyContain(f => f.Cabe);
        FormatosEtiquetas.DeArticulo.Select(f => f.Codigo).Should().OnlyHaveUniqueItems();
        FormatosEtiquetas.DeArticulo.Where(f => f.EsRollo).Should().OnlyContain(f => f.PorHoja == 1).And.NotBeEmpty();
    }

    [Theory]
    [InlineData("rollo-60x35", 60f, 35f)]
    [InlineData("rollo-62.5x29", 62.5f, 29f)]
    public void Vale_un_rollo_de_cualquier_medida(string codigo, float ancho, float alto)
    {
        var rollo = FormatosEtiquetas.BuscarDeArticulo(codigo);

        rollo.Should().NotBeNull();
        (rollo!.Ancho, rollo.Alto, rollo.EsRollo).Should().Be((ancho, alto, true));
    }

    [Theory]
    [InlineData("rollo-5x35")]
    [InlineData("rollo-60x900")]
    [InlineData("rollo-60")]
    [InlineData("otra")]
    public void Una_medida_imposible_no_vale(string codigo) => FormatosEtiquetas.BuscarDeArticulo(codigo).Should().BeNull();

    [Fact]
    public void Un_codigo_solo_se_admite_donde_se_puede_leer()
    {
        var ean = CodigoDeBarrasPdf.Ean13("8410000000016")!;
        var largo = CodigoDeBarrasPdf.Code128("REFERENCIA-MUY-LARGA-001")!;
        var pequena = FormatosEtiquetas.BuscarDeArticulo("38x21")!;
        var grande = FormatosEtiquetas.BuscarDeArticulo("rollo-100x50")!;

        (pequena.Admite(ean), pequena.Admite(largo), grande.Admite(largo)).Should().Be((true, false, true));
    }
}
