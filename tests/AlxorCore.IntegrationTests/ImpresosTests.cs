using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// El aspecto común de los impresos: en negro y grises salvo que la empresa elija un color, con el QR de la factura arriba, las páginas
/// numeradas y los datos del cliente completos en todos los documentos de venta. Se mira el PDF real.
/// </summary>
public sealed class ImpresosTests : IClassFixture<FabricaApiPruebas>
{
    private const double PuntosPorMilimetro = 72 / 25.4;

    private readonly FabricaApiPruebas _fabrica;

    public ImpresosTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private static string Compactar(string texto) => new(texto.Where(ch => !char.IsWhiteSpace(ch)).ToArray());

    private static async Task<JsonElement> CrearAsync(HttpClient c, string ruta, object cuerpo)
    {
        var r = await c.PostAsJsonAsync(ruta, cuerpo);
        r.IsSuccessStatusCode.Should().BeTrue("{0}", $"{ruta}: {await r.Content.ReadAsStringAsync()}");
        return await r.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();

    private static async Task<PdfDocument> PdfAsync(HttpClient c, string ruta)
    {
        var r = await c.GetAsync(ruta);
        r.StatusCode.Should().Be(HttpStatusCode.OK, "{0}", ruta);
        return PdfDocument.Open(await r.Content.ReadAsByteArrayAsync());
    }

    private static async Task<Guid> ClienteAsync(HttpClient c) => Id(await CrearAsync(c, "/clientes", new
    {
        Nombre = "Hortalizas del Poniente SL",
        NifFiscal = "B04123451",
        Calle = "Avda. del Mediterráneo 12",
        CodigoPostal = "04700",
        Poblacion = "El Ejido",
        Provincia = "Almería",
    }));

    private static object Linea(string descripcion, decimal cantidad = 1m) => new { Cantidad = cantidad, Descripcion = descripcion, PrecioUnitario = 10m, CodigoIva = "IVA21" };

    /// <summary>De una letra, cuánto se separa del gris: 0 es negro, gris o blanco; 1, un color puro.</summary>
    private static double Color(Letter letra)
    {
        var (r, g, b) = letra.Color.ToRGBValues();
        return (double)(Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b)));
    }

    /// <summary>Lo que está escrito con ese color.</summary>
    private static string EnColor(PdfDocument pdf, double r, double g, double b) =>
        Compactar(string.Concat(pdf.GetPages().SelectMany(p => p.Letters).Where(l =>
        {
            var (lr, lg, lb) = l.Color.ToRGBValues();
            return Math.Abs((double)lr - r) < 0.02 && Math.Abs((double)lg - g) < 0.02 && Math.Abs((double)lb - b) < 0.02;
        }).Select(l => l.Value)));

    private static Task<HttpResponseMessage> ColorDeEmpresaAsync(HttpClient c, string? color) =>
        c.PutAsJsonAsync("/empresas/actual/plantilla", new { RazonSocial = "Frutas del Bajo Aragón SL", Calle = "Calle Mayor 1", CodigoPostal = "44600", Poblacion = "Alcañiz", Provincia = "Teruel", ColorPrincipal = color });

    [Fact]
    public async Task Sin_color_elegido_todo_sale_en_negro_y_grises_y_con_color_solo_lo_destacado()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await ColorDeEmpresaAsync(c, null)).EnsureSuccessStatusCode();
        var cliente = await ClienteAsync(c);
        var presupuesto = Id(await CrearAsync(c, "/presupuestos", new { ClienteId = cliente, Lineas = new[] { Linea("Tomate rama") } }));
        var pedido = Id(await CrearAsync(c, "/pedidos-venta", new { ClienteId = cliente, Lineas = new[] { Linea("Tomate rama") } }));
        var albaran = Id(await CrearAsync(c, "/albaranes-venta", new { ClienteId = cliente, Lineas = new[] { Linea("Tomate rama") } }));
        var factura = Id(await CrearAsync(c, "/facturas", new { ClienteId = cliente, Lineas = new[] { Linea("Tomate rama") } }));
        string[] papeles =
        [
            $"/presupuestos/{presupuesto}/pdf", $"/pedidos-venta/{pedido}/pdf", $"/albaranes-venta/{albaran}/pdf?valorado=true", $"/facturas/{factura}/pdf",
            "/albaranes-venta/lista.pdf", $"/clientes/{cliente}/situacion/pdf",
        ];
        foreach (var papel in papeles)
        {
            using var pdf = await PdfAsync(c, papel);
            pdf.GetPages().SelectMany(p => p.Letters).Where(l => Color(l) > 0.12).Select(l => l.Value).Should().BeEmpty("{0} sale sin color", papel);
        }

        (await ColorDeEmpresaAsync(c, "#2F5D3A")).EnsureSuccessStatusCode();
        using var conColor = await PdfAsync(c, $"/facturas/{factura}/pdf");
        var verde = EnColor(conColor, 0x2F / 255d, 0x5D / 255d, 0x3A / 255d);
        verde.Should().Contain("FrutasdelBajoAragónSL").And.Contain("Total").And.Contain("12,10€").And.NotContain("Tomate").And.NotContain("Cliente").And.NotContain("Baseimponible");
        conColor.GetPages().SelectMany(p => p.Letters).Count(l => Color(l) > 0.12).Should().BeLessThan(70, "solo el nombre, el número y el total");
    }

    [Fact]
    public async Task Un_color_demasiado_claro_se_oscurece_hasta_que_se_lee()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await ColorDeEmpresaAsync(c, "#FFF3A0")).EnsureSuccessStatusCode();
        var factura = Id(await CrearAsync(c, "/facturas", new { ClienteId = await ClienteAsync(c), Lineas = new[] { Linea("Tomate rama") } }));

        using var pdf = await PdfAsync(c, $"/facturas/{factura}/pdf");

        static double Canal(double v) => v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        foreach (var letra in pdf.GetPage(1).Letters)
        {
            var (r, g, b) = letra.Color.ToRGBValues();
            var contraste = 1.05 / ((0.2126 * Canal((double)r)) + (0.7152 * Canal((double)g)) + (0.0722 * Canal((double)b)) + 0.05);
            contraste.Should().BeGreaterThan(2.9, "«{0}» se tiene que leer en papel blanco", letra.Value);
        }
    }

    [Fact]
    public async Task El_QR_de_la_factura_va_arriba_en_el_centro_con_su_medida_y_solo_en_la_primera_pagina()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await c.PutAsJsonAsync("/empresas/actual/modalidad-facturacion", new { ModalidadFacturacion = "Verifactu" })).EnsureSuccessStatusCode();
        var cliente = await ClienteAsync(c);
        var factura = await CrearAsync(c, "/facturas", new { ClienteId = cliente, Lineas = Enumerable.Range(1, 70).Select(i => Linea($"Artículo {i:000}")).ToArray() });

        using var pdf = await PdfAsync(c, $"/facturas/{Id(factura)}/pdf");

        var primera = pdf.GetPage(1);
        var qr = primera.GetImages().Should().ContainSingle().Subject.BoundingBox;
        // Artículo 21 de la Orden HAC/1177/2024: entre 30 y 40 mm de lado, sin contar el margen blanco.
        (qr.Width / PuntosPorMilimetro).Should().BeInRange(30, 40);
        qr.Height.Should().BeApproximately(qr.Width, 0.5);
        ((qr.Left + qr.Right) / 2).Should().BeApproximately(primera.Width / 2, 3, "va centrado");
        double Alto(string palabra) => primera.GetWords().First(w => w.Text.StartsWith(palabra, StringComparison.Ordinal)).BoundingBox.Top;
        qr.Bottom.Should().BeGreaterThan(Alto("Cliente"), "va antes que el contenido");
        Alto("tributario").Should().BeGreaterThan(qr.Top, "el rótulo va encima");
        Alto("VERI*FACTU").Should().BeLessThan(qr.Bottom, "la leyenda va debajo");
        primera.Letters.Where(l => l.GlyphRectangle.Right > qr.Left - (2 * PuntosPorMilimetro) && l.GlyphRectangle.Left < qr.Right + (2 * PuntosPorMilimetro)
                && l.GlyphRectangle.Top > qr.Bottom && l.GlyphRectangle.Bottom < qr.Top)
            .Should().BeEmpty("el código lleva papel en blanco a los lados");

        pdf.NumberOfPages.Should().BeGreaterThan(1);
        var segunda = pdf.GetPage(2);
        segunda.GetImages().Should().BeEmpty();
        var texto = Compactar(segunda.Text);
        texto.Should().Contain($"Factura{factura.GetProperty("numeroCompleto").GetString()}").And.Contain($"Página2de{pdf.NumberOfPages}").And.NotContain("AvdadelMediterráneo").And.Contain("Descripción");
        var todo = Compactar(string.Concat(pdf.GetPages().Select(p => p.Text)));
        Enumerable.Range(1, 70).Should().OnlyContain(i => todo.Contains($"Artículo{i:000}"), "no se pierde ninguna línea al cambiar de página");
    }

    [Fact]
    public async Task En_el_ticket_el_QR_es_lo_primero()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var ticket = Id(await CrearAsync(c, "/tickets", new { ClienteId = (Guid?)null, Lineas = new[] { Linea("Café") } }));

        using var pdf = await PdfAsync(c, $"/facturas/{ticket}/pdf");

        var pagina = pdf.GetPage(1);
        var qr = pagina.GetImages().OrderByDescending(i => i.BoundingBox.Top).First().BoundingBox;
        (qr.Width / PuntosPorMilimetro).Should().BeInRange(30, 40);
        pagina.GetWords().Where(w => w.BoundingBox.Bottom > qr.Top).Select(w => w.Text).Should().Equal(["QR", "tributario:"], "antes solo va su rótulo");

        // El que la caja imprime sin su PDF lleva el mismo código.
        var suelto = await c.GetFromJsonAsync<JsonElement>($"/facturas/{ticket}/qr");
        suelto.GetProperty("encima").GetString().Should().Be("QR tributario:");
        suelto.GetProperty("destacado").ValueKind.Should().Be(JsonValueKind.Null, "la empresa no está en VERI*FACTU");
        suelto.GetProperty("imagen").GetBytesFromBase64()[1..4].Should().Equal("PNG"u8.ToArray());
        (await c.PutAsJsonAsync("/empresas/actual/modalidad-facturacion", new { ModalidadFacturacion = "Verifactu" })).EnsureSuccessStatusCode();
        async Task<Guid> OtroAsync() => Id(await CrearAsync(c, "/tickets", new { ClienteId = (Guid?)null, Lineas = new[] { Linea("Café") } }));
        (await c.GetFromJsonAsync<JsonElement>($"/facturas/{ticket}/qr")).GetProperty("destacado").ValueKind.Should().Be(JsonValueKind.Null, "se expidió sin remitirlo: no se puede comprobar en la AEAT");
        (await c.GetFromJsonAsync<JsonElement>($"/facturas/{await OtroAsync()}/qr")).GetProperty("destacado").GetString().Should().Be("VERI*FACTU");
        (await c.PutAsJsonAsync("/empresas/actual/modalidad-facturacion", new { ModalidadFacturacion = "Sii" })).EnsureSuccessStatusCode();
        (await c.GetAsync($"/facturas/{await OtroAsync()}/qr")).StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task El_presupuesto_y_el_pedido_llevan_los_datos_del_cliente_y_los_cargos_uno_a_uno()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var presupuesto = Id(await CrearAsync(c, "/presupuestos", new { ClienteId = cliente, Lineas = new[] { Linea("Tomate rama") } }));
        var pedido = await CrearAsync(c, "/pedidos-venta", new
        {
            ClienteId = cliente,
            DireccionEnvio = "Almacén de Níjar, nave 4",
            Lineas = new[] { Linea("Tomate rama", 100m) },
            Cargos = new object[]
            {
                new { Concepto = "Portes", Valor = 45m, CodigoIva = "IVA21", Porcentaje = false, EsAbono = false },
                new { Concepto = "Rappel", Valor = 2m, CodigoIva = "IVA21", Porcentaje = true, EsAbono = true },
            },
        });

        using var oferta = await PdfAsync(c, $"/presupuestos/{presupuesto}/pdf");
        Compactar(oferta.GetPage(1).Text).Should().Contain("HortalizasdelPonienteSLNIFB04123451Avda.delMediterráneo1204700ElEjido(Almería)").And.Contain("Válidohastael").And.Contain("%IVACuotaIVA");
        using var confirmacion = await PdfAsync(c, $"/pedidos-venta/{Id(pedido)}/pdf");
        var texto = Compactar(confirmacion.GetPage(1).Text);
        texto.Should().Contain("NIFB04123451").And.Contain("SeenvíaaAlmacéndeNíjar,nave4").And.Contain("Borrador,sinconfirmar");
        texto.Should().Contain("Sumadelaslíneas1.000,00€Portes45,00€Rappel(2%)-20,00€Baseimponible1.025,00€IVA215,25€Total1.240,25€");
    }

    [Fact]
    public async Task Varios_documentos_en_un_PDF_numeran_cada_uno_sus_paginas()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var corta = Id(await CrearAsync(c, "/facturas", new { ClienteId = cliente, Lineas = new[] { Linea("Tomate rama") } }));
        var larga = Id(await CrearAsync(c, "/facturas", new { ClienteId = cliente, Lineas = Enumerable.Range(1, 50).Select(i => Linea($"Artículo {i:000}")).ToArray() }));

        var r = await c.PostAsJsonAsync("/facturas/impresion", new { Ids = new[] { corta, larga } });
        r.StatusCode.Should().Be(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());
        using var pdf = PdfDocument.Open(await r.Content.ReadAsByteArrayAsync());

        var hojas = pdf.GetPages().Select(p => Compactar(p.Text)).ToList();
        hojas.Should().HaveCount(3);
        hojas[0].Should().Contain("Página1de1");
        hojas[1].Should().Contain("Página1de2");
        hojas[2].Should().Contain("Página2de2");
    }
}
