using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Informes.Aplicacion;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Informes.Tests;

/// <summary>Los cambios de precio en papel y en CSV.</summary>
public class ImpresoCambiosPrecioTests
{
    private static readonly DateOnly Dia = new(2026, 12, 22);

    private static PrecioRegistradoDto Precio(decimal? precio, decimal dto = 0m, string unidad = "caja", decimal por = 1m) => new(precio, 0m, dto, unidad, por);

    private static CambioPrecioListaDto Cambio(PrecioRegistradoDto? antes, PrecioRegistradoDto? ahora, decimal? variacion = null, OrigenCambioPrecio de = OrigenCambioPrecio.Tarifa, string? usuario = "Ana",
        string? detalle = null, DateOnly? desde = null, DateOnly? hasta = null, decimal cantidad = 0m, string divisa = "EUR")
    {
        var c = new CambioPrecioDto(new DateTimeOffset(2026, 12, 22, 15, 5, 0, TimeSpan.FromHours(1)), usuario, detalle is null ? ProcesoPrecio.Manual : ProcesoPrecio.Modificacion, detalle, AmbitoPrecio.Articulo, Guid.NewGuid(),
            null, "Folios; A4", "FOL", desde, hasta, cantidad, antes, ahora, variacion, false);
        return new CambioPrecioListaDto(de, Guid.NewGuid(), de == OrigenCambioPrecio.Tarifa ? "Tarifa Mayorista" : "Bar Pepe", divisa, false, "Papelería", ConsultarCambiosPrecio.Situacion(c), c);
    }

    private static CambiosPrecioDto Datos(CambioPrecioListaDto[] cambios, string? de = null, string? articulo = null, AgrupacionCambiosPrecio agrupacion = AgrupacionCambiosPrecio.Dia, string[]? filtros = null)
    {
        int Cuantos(SituacionCambioPrecio s) => cambios.Count(c => c.Situacion == s);
        return new CambiosPrecioDto(new DateOnly(2026, 12, 1), Dia, de, articulo, agrupacion, filtros ?? [], [new GrupoCambiosPrecioDto("g", "22/12/2026", cambios)],
            new ResumenCambiosPrecioDto(cambios.Length, Cuantos(SituacionCambioPrecio.Suben), Cuantos(SituacionCambioPrecio.Bajan), Cuantos(SituacionCambioPrecio.Nuevos), Cuantos(SituacionCambioPrecio.Quitados),
                Cuantos(SituacionCambioPrecio.Otros)), cambios.Length, ["Ana"]);
    }

    [Fact]
    public void Cada_cambio_dice_como_era_como_queda_y_quien_lo_hizo()
    {
        var pdf = ImpresoCambiosPrecio.Pdf(Datos(
        [
            Cambio(Precio(24m), Precio(25.95m, 5m), 2.72m, detalle: "+8 %", desde: Dia, cantidad: 10m),
            Cambio(null, Precio(null, 10m), de: OrigenCambioPrecio.Cliente, desde: Dia, hasta: Dia.AddDays(9)),
            Cambio(Precio(12m, por: 1000m, unidad: "ud"), null, divisa: "USD"),
        ], filtros: ["Familia: Papelería"]));

        pdf.Titulo.Should().Be("Cambios de precio");
        pdf.Subtitulo.Should().Be("Del 01/12/2026 al 22/12/2026 · Familia: Papelería · 3 cambios: 1 suben, 1 nuevos, 1 quitados");
        pdf.Columnas.Select(c => c.Titulo).Should().Equal("Hora", "Usuario", "Código", "Artículo", "Precio de", "Vigencia", "Precio anterior", "Precio nuevo", "Variación", "Origen");
        pdf.Filas[0][0].Should().Be("22/12/2026");
        // La hora, la de aquí: las 14:05 UTC son las 15:05.
        pdf.Filas[1].Should().Equal("15:05", "Ana", "FOL", "Folios; A4", "Tarifa Mayorista", "Desde el 22/12/2026\n10 o más", "24,00\ncaja", "25,95 −5 %\ncaja", "+2,7 %", "Modificación de precios\n+8 %");
        pdf.Filas[2].Should().Equal("15:05", "Ana", "FOL", "Folios; A4", "Bar Pepe", "Del 22/12/2026 al 31/12/2026", "Sin precio", "Tarifa −10 %", "", "Manual");
        pdf.Filas[3].Skip(6).Take(2).Should().Equal("12,00\nUSD / 1000 × ud", "Quitado");
        pdf.Filas.Should().OnlyContain(f => f.Count == pdf.Columnas.Count);
    }

    [Fact]
    public void Lo_que_ya_dice_la_cabecera_no_se_repite_en_cada_fila()
    {
        var pdf = ImpresoCambiosPrecio.Pdf(Datos([Cambio(Precio(24m), Precio(20m), -16.67m, usuario: null)], "Tarifa Mayorista", "Folios", AgrupacionCambiosPrecio.Ninguna));
        pdf.Columnas.Select(c => c.Titulo).Should().Equal("Fecha y hora", "Vigencia", "Precio anterior", "Precio nuevo", "Variación", "Origen");
        pdf.Subtitulo.Should().Be("Tarifa Mayorista · Folios · Del 01/12/2026 al 22/12/2026 · 1 cambio");
        pdf.Filas.Should().ContainSingle().Which[0].Should().Be("22/12/2026 15:05");
    }

    [Fact]
    public void El_csv_lleva_un_cambio_por_fila()
    {
        var datos = Datos([Cambio(Precio(24m), Precio(25.95m, 5m), 2.72m, detalle: "enero.xlsx", desde: Dia, cantidad: 10m), Cambio(Precio(24m), null)]);
        var lineas = ImpresoCambiosPrecio.Csv(datos).TrimEnd('\n').Split('\n');
        lineas.Should().HaveCount(3);
        lineas[1].Should().Be("22/12/2026;15:05;Ana;Tarifa Mayorista;FOL;\"Folios; A4\";Papelería;22/12/2026;;10;EUR;No;24;0;caja;1;25,95;5;caja;1;2,72;Sube;Modificación de precios;enero.xlsx");
        lineas[2].Should().EndWith(";24;0;caja;1;;;;;;Quitado;Manual;");
        ImpresoCambiosPrecio.NombreArchivo(datos, "csv").Should().Be("cambios-precio-20261201-20261222.csv");
    }
}
