using AlxorCore.Recepcion.Aplicacion.Lectura;
using AlxorCore.Recepcion.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Recepcion.Tests;

public sealed class LectorFacturaPdfTests
{
    /// <summary>Cada línea, con sus trozos separados por «|»: el primero empieza a la izquierda y los demás, cada cien puntos.</summary>
    private static DocumentoPdf Pdf(params string[] lineas) =>
        new(lineas.Select(l => new LineaPdf(l.Split('|').Select((t, i) => new TrozoPdf(t.Trim(), i * 100d, (i * 100d) + 90d)).Where(t => t.Texto.Length > 0).ToList())).ToList(), [], []);

    private static FacturaLeida Leer(params string[] lineas) => LectorFacturaPdf.Leer(Pdf(lineas), "A28123453");

    [Fact]
    public void Lee_el_numero_la_fecha_el_proveedor_y_las_cuentas()
    {
        var f = Leer(
            "Suministros Agrícolas del Sur SL | | Factura nº: FV-2026/0341",
            "CIF B-12345674 | | Fecha factura: 10/12/2026",
            "Cliente: Empresa de Pruebas SA | CIF A28123453",
            "Descripción | Cantidad | Precio | Importe",
            "Film 500 | 10 | 45,50 | 455,00",
            "Abono foliar | 5 | 109,00 | 545,00",
            "Base imponible | IVA 21 % | Total factura",
            "1.000,00 € | 210,00 € | 1.210,00 €",
            "Vencimiento: 09/01/2027 | IBAN ES91 2100 0418 4502 0005 1332");
        (f.Formato, f.Numero, f.Fecha, f.Nif).Should().Be((FormatoFactura.Pdf, "FV-2026/0341", new DateOnly(2026, 12, 10), "B12345674"));
        (f.Base, f.Total, f.Divisa).Should().Be((1000m, 1210m, "EUR"));
        f.Impuestos.Should().Equal(new ImpuestoLeido(21m, 1000m, 210m, 0m, null));
        f.Iban.Should().Be("ES9121000418450200051332");
        f.Vencimientos.Should().ContainSingle(v => v.Fecha == new DateOnly(2027, 1, 9) && v.Importe == 1210m);
    }

    [Fact]
    public void El_nombre_y_el_domicilio_son_los_que_estan_junto_al_NIF_de_quien_la_expide()
    {
        var f = Leer(
            "Carretillas y Elevadores Levante, S.L. | | FACTURA",
            "Polígono Fuente del Jarro, calle 7 | | Número: 2026/418",
            "46988 Paterna (Valencia) | | Fecha: 10/12/2026",
            "CIF: B46551040 | | Empresa de Pruebas SA",
            "Tel. 961 340 228 · taller@elevadores.example | | Calle Mayor 1, 28013 Madrid",
            " | | CIF A28123453",
            "Base 100,00 | IVA 21 % 21,00 | Total 121,00");
        (f.Nif, f.Nombre).Should().Be(("B46551040", "Carretillas y Elevadores Levante, S.L."));
        f.Domicilio.Should().Be(new DomicilioLeido("Polígono Fuente del Jarro, calle 7", "46988", "Paterna", "Valencia", null, "taller@elevadores.example", "961 340 228"));
    }

    [Theory]
    [InlineData("Cliente: Otra Empresa SL")]
    [InlineData("María López García")]
    [InlineData("Gastos de salida")]
    public void No_se_toma_por_nombre_cualquier_texto(string texto) => Leer(texto, "NIF 12345678Z", "Total factura | 10,00").Nombre.Should().BeNull();

    [Theory]
    [InlineData("Emisor: Riegos del Ebro, S.A.U.", "Riegos del Ebro, S.A.U.")]
    [InlineData("SAT Hortícola del Turia Coop. V.", "SAT Hortícola del Turia Coop. V.")]
    [InlineData("TALLERES PÉREZ C.B.", "TALLERES PÉREZ C.B.")]
    [InlineData("Muller Pumpen GmbH", "Muller Pumpen GmbH")]
    public void Reconoce_el_nombre_por_su_forma_juridica(string texto, string nombre) => Leer(texto, "CIF B12345674", "Total factura | 10,00").Nombre.Should().Be(nombre);

    [Fact]
    public void Con_varios_tipos_las_cuentas_son_las_que_suman_el_total()
    {
        var f = Leer("Factura 88 | 3 de diciembre de 2026", "Base 21% | 200,00 | 42,00", "Base 10% | 100,00 | 10,00", "Base 4% | 50,00 | 2,00", "Total a pagar | 404,00 €");
        f.Impuestos.Select(i => (i.Porcentaje, i.Base, i.Cuota)).Should().BeEquivalentTo([(21m, 200m, 42m), (10m, 100m, 10m), (4m, 50m, 2m)]);
        (f.Base, f.Total, f.Fecha).Should().Be((350m, 404m, new DateOnly(2026, 12, 3)));
    }

    [Fact]
    public void Con_retencion()
    {
        var f = Leer("Minuta | Factura nº 12", "Honorarios | 1.000,00", "IVA 21 % | 210,00", "IRPF 15 % | -150,00", "Total a pagar | 1.060,00");
        (f.Base, f.PorcentajeRetencion, f.Retencion, f.Total).Should().Be((1000m, 15m, 150m, 1060m));
    }

    [Fact]
    public void Con_recargo_de_equivalencia()
    {
        var f = Leer("Factura A-1", "Base | 100,00", "IVA 21 % | 21,00", "R.E. 5,2 % | 5,20", "Total factura | 126,20");
        f.Impuestos.Should().Equal(new ImpuestoLeido(21m, 100m, 21m, 5.20m, null));
    }

    [Fact]
    public void Un_abono_es_negativo()
    {
        var f = Leer("Factura rectificativa nº R-5", "Base | -50,00", "IVA 10 % | -5,00", "Total factura | -55,00 €");
        (f.Rectificativa, f.Base, f.Total).Should().Be((true, -50m, -55m));
    }

    [Fact]
    public void No_propone_unas_cuentas_que_no_suman()
    {
        var f = Leer("Factura 7", "Importe | 80,00", "Otro | 13,25", "Total factura | 500,00");
        (f.Base, f.Total).Should().Be((null, 500m));
        f.Impuestos.Should().BeEmpty();
    }

    [Fact]
    public void Los_datos_de_la_direccion_de_comprobacion_de_la_AEAT_mandan()
    {
        var pdf = Pdf("Factura nº 999", "Total factura | 121,00 €", "Base | 100,00 | 21,00") with
        {
            Enlaces = ["https://www2.agenciatributaria.gob.es/wlpl/TIKE-CONT/ValidarQR?nif=B12345674&numserie=FV%2F2026-12&fecha=05-12-2026&importe=121.00"],
        };
        var f = LectorFacturaPdf.Leer(pdf, null);
        (f.Nif, f.Numero, f.Fecha, f.Total, f.Base).Should().Be(("B12345674", "FV/2026-12", new DateOnly(2026, 12, 5), 121m, 100m));
    }

    [Fact]
    public void Sin_texto_no_hay_nada_que_leer() => LectorFacturaPdf.Leer(new DocumentoPdf([], [], []), null).Formato.Should().Be(FormatoFactura.Ninguno);

    [Fact]
    public void Reconoce_los_NIF_validos_espanoles_y_de_la_Union() =>
        LectorFacturaPdf.Nifs("CIF: B-12.345.674, NIF ES A28123453, B12345675 (mal), USt-IdNr. DE136695976, 12.345.678-Z").Should().BeEquivalentTo("B12345674", "A28123453", "12345678Z", "DE136695976");

    [Fact]
    public void Importes_a_la_espanola_y_a_la_inglesa() => LectorFacturaPdf.Importes("1.234,56 € y 7,890.10; -12,00 3 12,5 1.234").Should().Equal(1234.56m, 7890.10m, -12m);
}
