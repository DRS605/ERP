using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Informes.Aplicacion;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Informes.Tests;

/// <summary>Los precios de compra en papel y en CSV.</summary>
public class ImpresoPreciosCompraTests
{
    private static readonly DateOnly Dia = new(2026, 12, 22);

    private static PrecioCompraDto Precio(string articulo, string divisa = "EUR", decimal precioPor = 1m, decimal? variacion = null, bool habitual = false, params TramoPrecioCompraDto[] tramos) =>
        new(Guid.NewGuid(), "TOR", articulo, "ud", null, "Tornillería", "8412345678905", Guid.NewGuid(), "7", "Ferretería; SL", habitual, true, "F-100", "caja", 2m, 0m, 4, "ud", precioPor, divisa, tramos,
            tramos.Length == 0 ? null : new DateOnly(2026, 3, 1), null, OrigenPrecioCompra.Manual, null, tramos.Length == 0 ? null : 0.0125m, null, variacion, false, false, null, null, null, null, null);

    private static PreciosCompraDto Datos(AgrupacionPreciosCompra agrupacion, params PrecioCompraDto[] precios) =>
        new(Dia, agrupacion, OrdenPreciosCompra.Articulo, ["Solo el proveedor habitual"], [new GrupoPreciosCompraDto("g", "Grupo", precios)], new ResumenPreciosCompraDto(precios.Length, 1, 1, 0, 0, 0, 0, 0, 0, 0));

    private static readonly TramoPrecioCompraDto[] DosTramos = [new(0m, 22m, 40m, 5m, 12.54m), new(5m, 1234.5m, 0m, 0m, 1234.5m)];

    [Fact]
    public void Cada_tramo_va_en_su_linea_con_su_descuento_y_su_neto()
    {
        var pdf = ImpresoPreciosCompra.Pdf(Datos(AgrupacionPreciosCompra.Proveedor, Precio("Tornillo", "USD", 1000m, 4.46m, false, DosTramos), Precio("Tuerca")));

        pdf.Subtitulo.Should().Be("A 22/12/2026 · Solo el proveedor habitual · 2 precios");
        pdf.Filas[0][0].Should().Be("Grupo · 2 precios");
        pdf.Filas[1].Should().Equal("TOR", "Tornillo", "F-100", "Menos de 5: 22,00\n5 o más: 1234,50", "40+5\n", "12,54\n1234,50", "USD / 1000 × ud", "0,0125 / ud", "+4,5 %", "01/03/2026", "", "");
        pdf.Filas[2][3].Should().Be("Sin precio");
        pdf.Filas.Should().OnlyContain(f => f.Count == pdf.Columnas.Count);
    }

    [Theory]
    [InlineData(AgrupacionPreciosCompra.Proveedor, true, false)]
    [InlineData(AgrupacionPreciosCompra.Articulo, false, true)]
    [InlineData(AgrupacionPreciosCompra.Familia, true, true)]
    public void No_repite_en_columnas_lo_que_dice_el_grupo(AgrupacionPreciosCompra agrupacion, bool articulo, bool proveedor)
    {
        var pdf = ImpresoPreciosCompra.Pdf(Datos(agrupacion, Precio("Tornillo", habitual: true, tramos: DosTramos)));
        pdf.Columnas.Any(c => c.Titulo == "Artículo").Should().Be(articulo);
        pdf.Columnas.Any(c => c.Titulo == "Proveedor").Should().Be(proveedor);
        pdf.Filas[1].Contains("Ferretería; SL (habitual)").Should().Be(proveedor);
        pdf.Filas.Should().OnlyContain(f => f.Count == pdf.Columnas.Count);
    }

    [Fact]
    public void El_csv_lleva_un_tramo_por_fila_con_coma_decimal()
    {
        var lineas = ImpresoPreciosCompra.Csv(Datos(AgrupacionPreciosCompra.Proveedor, Precio("Tornillo", precioPor: 1000m, tramos: DosTramos), Precio("Tuerca"))).TrimEnd('\n').Split('\n');
        lineas.Should().HaveCount(4);
        lineas[1].Should().StartWith("\"Ferretería; SL\";F-100;TOR;8412345678905;Tornillo;Tornillería;22;40;5;EUR;ud;1000;0;2;0;4;12,54;0,0125;ud;");
        lineas[2].Should().Contain(";1234,5;0;0;EUR;ud;1000;5;");
        lineas[3].Should().Contain(";Tuerca;Tornillería;;;;EUR;ud;1;;2;0;4;;;ud;");
        ImpresoPreciosCompra.NombreArchivo(Datos(AgrupacionPreciosCompra.Ninguna), "csv").Should().Be("precios-compra-20261222.csv");
    }
}
