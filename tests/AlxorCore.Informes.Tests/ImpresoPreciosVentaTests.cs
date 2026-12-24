using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Informes.Aplicacion;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Informes.Tests;

/// <summary>La lista de precios de venta en papel y en CSV.</summary>
public class ImpresoPreciosVentaTests
{
    private static readonly DateOnly Dia = new(2026, 12, 22);

    private static TramoPrecioVentaDto Tramo(decimal desde, decimal precio, decimal descuento = 0m, DateOnly? hasta = null) =>
        new(desde, precio, descuento, precio * (100m - descuento) / 100m, hasta, OrigenPrecioVenta.Tarifa, "Mayorista", AmbitoPrecio.Articulo, null);

    private static PrecioVentaListaDto Precio(string articulo, decimal por = 1m, decimal? anterior = null, decimal? variacion = null, int variantes = 0, params TramoPrecioVentaDto[] tramos) =>
        new(Guid.NewGuid(), "PAP", articulo, variantes, "8412345678905", null, "Papelería > Papel", 21m, "caja", por, tramos, tramos.Select(t => t.Hasta).Min(), anterior, variacion, null);

    private static PreciosVentaDto Datos(PrecioVentaListaDto[] precios, bool conIva = false, string divisa = "EUR", DateOnly? comparar = null, DateOnly? valeHasta = null,
        AgrupacionPreciosVenta agrupacion = AgrupacionPreciosVenta.Familia) =>
        new(Dia, ListaPreciosDe.Tarifa, Guid.NewGuid(), "Día a día, S.L.", divisa, conIva, valeHasta, comparar, agrupacion, OrdenPreciosVenta.Articulo, ["Familia: Papelería"],
            [new GrupoPreciosVentaDto("g", "Papelería > Papel", precios)], new ResumenPreciosVentaDto(precios.Length, 0, 0, 0, 0, 0, 0));

    private static string[] Titulos(InformePdf pdf) => pdf.Columnas.Select(c => c.Titulo).ToArray();

    [Fact]
    public void Solo_salen_las_columnas_que_dicen_algo()
    {
        var sencillo = ImpresoPreciosVenta.Pdf(Datos([Precio("Folios", tramos: Tramo(0m, 24m))]));
        Titulos(sencillo).Should().Equal("Código", "Artículo", "Precio", "Por", "IVA %");
        sencillo.Vertical.Should().BeTrue();
        sencillo.Subtitulo.Should().Be("Día a día, S.L. · Precios del 22/12/2026 · Sin IVA · Familia: Papelería");
        sencillo.Filas[0][0].Should().Be("Papelería > Papel");
        sencillo.Filas[1].Should().Equal("PAP", "Folios", "24,00", "caja", "21");

        var completo = ImpresoPreciosVenta.Pdf(Datos([Precio("Folios", 1000m, 23m, 4.35m, 0, Tramo(0m, 24m), Tramo(10m, 24m, 10m, new DateOnly(2026, 12, 31)))], true, "USD", new DateOnly(2026, 1, 1),
            new DateOnly(2027, 6, 30)), new OpcionesListaPrecios(CodigoBarras: true));
        Titulos(completo).Should().Equal("Código", "Artículo", "Código de barras", "Precio", "Dto. %", "Neto", "Por", "IVA %", "El 01/01/2026", "Variación", "Oferta hasta");
        completo.Subtitulo.Should().Be("Día a día, S.L. · Precios del 22/12/2026 · IVA incluido · En USD · Vigente hasta el 30/06/2027 · Familia: Papelería");
        completo.Filas[1].Should().Equal("PAP", "Folios", "8412345678905", "Menos de 10: 24,00\n10 o más: 24,00", "\n10", "24,00\n21,60", "USD / 1000 × caja", "21", "23,00", "+4,4 %", "31/12/2026");
        completo.Filas.Should().OnlyContain(f => f.Count == completo.Columnas.Count);
    }

    [Fact]
    public void Con_solo_el_precio_final_no_se_ve_el_descuento_y_sin_precio_se_consulta()
    {
        var pdf = ImpresoPreciosVenta.Pdf(Datos([Precio("Folios", tramos: Tramo(0m, 24m, 10m)), Precio("A medida")], agrupacion: AgrupacionPreciosVenta.Ninguna), new OpcionesListaPrecios(SoloNeto: true));
        Titulos(pdf).Should().Equal("Código", "Artículo", "Precio", "Por", "IVA %");
        pdf.Filas.Select(f => f[2]).Should().Equal("21,60", "Consultar");
    }

    [Fact]
    public void El_csv_lleva_una_fila_por_cantidad_con_los_titulos_que_lee_la_importacion()
    {
        var datos = Datos([Precio("Folios; A4", variantes: 3, tramos: [Tramo(0m, 24m), Tramo(10m, 22.5m, 5m)]), Precio("A medida")], conIva: true);
        var lineas = ImpresoPreciosVenta.Csv(datos).TrimEnd('\n').Split('\n');
        lineas.Should().HaveCount(4);
        lineas[0].Should().StartWith("Código;Código de barras;Descripción;Familia;Precio con IVA;Dto.;Divisa;Unidad;Precio por;Cantidad desde;");
        lineas[0].Should().EndWith(";Su referencia;Su nombre");
        lineas[1].Should().Be("PAP;8412345678905;\"Folios; A4\";Papelería > Papel;24;0;EUR;caja;1;0;24;21;;3;;;;");
        lineas[2].Should().Contain(";22,5;5;EUR;caja;1;10;21,375;21;");
        lineas[3].Should().Contain(";A medida;Papelería > Papel;;;EUR;caja;1;;;21;");
        ImpresoPreciosVenta.NombreArchivo(datos, "csv").Should().Be("tarifa-dia-a-dia-s-l-20261222.csv");
    }
}
