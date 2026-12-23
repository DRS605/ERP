using AlxorCore.Informes.Aplicacion;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Informes.Tests;

/// <summary>Los márgenes en papel y en CSV.</summary>
public class ImpresoMargenesTests
{
    private static readonly DateOnly Dia = new(2026, 12, 23);

    private static MargenArticuloDto Articulo(string codigo, decimal precio, decimal? coste, SituacionMargen situacion, bool deFicha = false, string? marca = null, decimal? objetivo = 30m) =>
        new(Guid.NewGuid(), codigo, $"Artículo {codigo}", "ud", Guid.NewGuid(), "Papelería", null, marca, precio, precio * 1.21m, coste, deFicha, precio - coste,
            coste is null ? null : Math.Round((precio - coste.Value) / precio * 100m, 2), objetivo, objetivo is null || coste is null ? null : ConsultarMargenes.PrecioConMargen(coste.Value, objetivo.Value), situacion, false);

    private static MargenesDto Datos(MargenArticuloDto[] articulos, CosteMargen coste = CosteMargen.Ficha, string? tarifa = null, AgrupacionMargenes agrupacion = AgrupacionMargenes.Familia, params string[] filtros) =>
        new(Dia, coste, tarifa, agrupacion, filtros, [new GrupoMargenesDto("g", "Papelería", articulos)], new ResumenMargenesDto(articulos.Length, 0, 0, 0, 0, 0, 0));

    [Fact]
    public void Cada_articulo_lleva_su_coste_su_precio_lo_que_deja_y_a_cuanto_habria_que_venderlo()
    {
        var pdf = ImpresoMargenes.Pdf(Datos([Articulo("FOL", 10m, 8m, SituacionMargen.BajoObjetivo, true), Articulo("BOL", 5m, null, SituacionMargen.SinCoste)], CosteMargen.Medio, "Mayorista", filtros: "Familia: Papelería"));

        pdf.Subtitulo.Should().Be("El 23/12/2026 · Tarifa Mayorista · Coste medio del almacén (* el de la ficha: no ha entrado en el almacén) · Familia: Papelería");
        pdf.Columnas.Select(c => c.Titulo).Should().Equal("Código", "Artículo", "Coste", "Precio", "Con IVA", "Por", "Margen", "%", "Objetivo", "Precio objetivo");
        pdf.Filas.Should().HaveCount(3);
        pdf.Filas[0][0].Should().Be("Papelería · 2 artículos");
        pdf.Filas[1].Should().Equal("FOL", "Artículo FOL", "8,00 *", "10,00", "12,10", "ud", "2,00", "20,0 %", "30,0 %", "11,43");
        pdf.Filas[2].Should().Equal("BOL", "Artículo BOL", "", "5,00", "6,05", "ud", "", "", "30,0 %", "");
    }

    [Fact]
    public void La_marca_solo_ocupa_sitio_si_alguno_la_tiene_y_no_es_la_que_agrupa()
    {
        var con = new[] { Articulo("FOL", 10m, 8m, SituacionMargen.BajoObjetivo, marca: "Acme") };
        ImpresoMargenes.Pdf(Datos(con)).Columnas.Should().Contain(c => c.Titulo == "Marca");
        ImpresoMargenes.Pdf(Datos(con, agrupacion: AgrupacionMargenes.Marca)).Columnas.Should().NotContain(c => c.Titulo == "Marca");
        ImpresoMargenes.Pdf(Datos(con, agrupacion: AgrupacionMargenes.Ninguna)).Filas.Should().ContainSingle();
    }

    [Fact]
    public void El_csv_lleva_un_articulo_por_fila_con_su_situacion()
    {
        var datos = Datos([Articulo("FOL", 10m, 8m, SituacionMargen.BajoObjetivo), Articulo("PER", 5m, 6m, SituacionMargen.BajoCoste, objetivo: null)]);
        var lineas = ImpresoMargenes.Csv(datos).TrimEnd('\n').Split('\n');
        lineas.Should().HaveCount(3);
        lineas[1].Should().StartWith("FOL;Artículo FOL;Papelería;").And.EndWith(";Por debajo del objetivo");
        lineas[2].Should().EndWith(";Por debajo del coste");
        ImpresoMargenes.NombreArchivo(datos, "csv").Should().Be("margenes-20261223.csv");
    }

    [Theory]
    [InlineData(6.5, 40, 10.84)]
    [InlineData(7, 30, 10)]
    [InlineData(0.05, 40, 0.0833)]
    public void El_precio_que_se_propone_llega_al_margen(decimal coste, decimal margen, decimal precio) => ConsultarMargenes.PrecioConMargen(coste, margen).Should().Be(precio);
}
