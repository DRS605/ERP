using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Xml.Linq;
using FluentAssertions;
using UglyToad.PdfPig;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Pruebas de integración de las facturas rectificativas.</summary>
public sealed class RectificativasEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public RectificativasEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record ClienteResp(Guid Id);
    private sealed record FacturaResp(Guid Id, string NumeroCompleto, string Estado, string Tipo, Guid? RectificaFacturaId, string? MotivoRectificacion, string? Huella, string? HuellaAnterior);

    private static async Task<Guid> ClienteAsync(HttpClient c) =>
        (await (await c.PostAsJsonAsync("/clientes", new { Nombre = "Cliente Rect" })).Content.ReadFromJsonAsync<ClienteResp>())!.Id;

    private static object Linea(decimal p) => new { Cantidad = 1m, Descripcion = "Servicio", PrecioUnitario = p, CodigoIva = "IVA21" };

    private static async Task<FacturaResp> EmitirFacturaAsync(HttpClient c, Guid clienteId) =>
        (await (await c.PostAsJsonAsync("/facturas", new { ClienteId = clienteId, Lineas = new[] { Linea(100m) } })).Content.ReadFromJsonAsync<FacturaResp>())!;

    [Fact]
    public async Task Rectificar_emite_una_R1_encadenada_y_marca_la_original_rectificada()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = await ClienteAsync(cliente);
        var original = await EmitirFacturaAsync(cliente, clienteId);
        var anio = Ayudas.Hoy.Year;

        var resp = await cliente.PostAsJsonAsync($"/facturas/{original.Id}/rectificar",
            new { Motivo = "Descuento no aplicado", Lineas = new[] { Linea(80m) } });
        resp.StatusCode.Should().Be(HttpStatusCode.Created);

        var rect = await resp.Content.ReadFromJsonAsync<FacturaResp>();
        rect!.Tipo.Should().Be("Rectificativa");
        rect.NumeroCompleto.Should().Be($"R{anio}/000001");
        rect.RectificaFacturaId.Should().Be(original.Id);
        rect.MotivoRectificacion.Should().Be("Descuento no aplicado");
        rect.HuellaAnterior.Should().Be(original.Huella); // encadenada en VeriFactu

        var originalTrasRect = await cliente.GetFromJsonAsync<FacturaResp>($"/facturas/{original.Id}");
        originalTrasRect!.Estado.Should().Be("Rectificada");
    }

    [Fact]
    public async Task No_se_puede_rectificar_dos_veces_la_misma_factura()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = await ClienteAsync(cliente);
        var original = await EmitirFacturaAsync(cliente, clienteId);

        await cliente.PostAsJsonAsync($"/facturas/{original.Id}/rectificar", new { Motivo = "Primera", Lineas = new[] { Linea(80m) } });
        var segunda = await cliente.PostAsJsonAsync($"/facturas/{original.Id}/rectificar", new { Motivo = "Segunda", Lineas = new[] { Linea(70m) } });

        segunda.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Rectificar_sin_motivo_se_rechaza()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = await ClienteAsync(cliente);
        var original = await EmitirFacturaAsync(cliente, clienteId);

        var resp = await cliente.PostAsJsonAsync($"/facturas/{original.Id}/rectificar", new { Motivo = "", Lineas = new[] { Linea(80m) } });
        resp.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Rectificar_una_factura_inexistente_devuelve_404()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var resp = await cliente.PostAsJsonAsync($"/facturas/{Guid.NewGuid()}/rectificar", new { Motivo = "X", Lineas = new[] { Linea(80m) } });
        resp.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    // ------------------------------------------------------------------ Causa, clave, importe y periodo

    private static DateOnly F(string fecha) => DateOnly.ParseExact(fecha, "yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static async Task<JsonElement> JsonAsync(HttpClient c, string ruta) => (await c.GetFromJsonAsync<JsonElement>(ruta))!;

    private static async Task<JsonElement> CrearAsync(HttpClient c, string ruta, object cuerpo)
    {
        var resp = await c.PostAsJsonAsync(ruta, cuerpo);
        resp.IsSuccessStatusCode.Should().BeTrue("{0}", await resp.Content.ReadAsStringAsync());
        return await resp.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<(string Codigo, HttpStatusCode Estado)> RechazoAsync(HttpClient c, string ruta, object cuerpo)
    {
        var resp = await c.PostAsJsonAsync(ruta, cuerpo);
        return ((await resp.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("codigo").GetString()!, resp.StatusCode);
    }

    private static List<string> Avisos(HttpResponseMessage resp) => resp.Headers.TryGetValues("X-Avisos", out var valores)
        ? JsonSerializer.Deserialize<List<string>>(Uri.UnescapeDataString(valores.Single()))! : [];

    private static async Task<JsonElement> FacturaDeAsync(HttpClient c, Guid cliente, string fecha, decimal precio, string iva = "IVA21") => await CrearAsync(c, "/facturas",
        new { ClienteId = cliente, FechaEmision = fecha, Lineas = new[] { new { Cantidad = 1m, Descripcion = "Aceite", PrecioUnitario = precio, CodigoIva = iva } } });

    private static object[] Lineas(decimal precio, string iva = "IVA21") => [new { Cantidad = 1m, Descripcion = "Aceite", PrecioUnitario = precio, CodigoIva = iva }];

    private static async Task<Guid> ConNifAsync(HttpClient c, string nombre = "Bar La Plaza SL") =>
        (await CrearAsync(c, "/clientes", new { Nombre = nombre, NifFiscal = Ayudas.GenerarNif(), Calle = "Mayor 1", CodigoPostal = "30001", Poblacion = "Murcia", Provincia = "Murcia" })).GetProperty("id").GetGuid();

    private static async Task<(decimal Base, decimal Cuota, decimal Rectificado)> TrimestreAsync(HttpClient c, int trimestre)
    {
        var m = (await JsonAsync(c, $"/informes/resumen-trimestral?anio=2026&trimestre={trimestre}")).GetProperty("modelo303");
        return (m.GetProperty("ivaDevengadoBase").GetDecimal(), m.GetProperty("ivaDevengadoCuota").GetDecimal(), m.GetProperty("rectificativasBase").GetDecimal());
    }

    [Fact]
    public async Task Un_descuento_posterior_se_declara_como_R1_en_el_trimestre_en_que_se_hace_y_no_toca_el_de_la_venta()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ConNifAsync(c);
        var original = await FacturaDeAsync(c, cliente, "2026-02-10", 1000m);
        var id = original.GetProperty("id").GetGuid();

        var rect = await CrearAsync(c, $"/facturas/{id}/rectificar", new { Causa = "DescuentoPosterior", FechaEmision = "2026-05-04", Lineas = Lineas(900m) });
        rect.GetProperty("codigoTipo").GetString().Should().Be("R1");
        rect.GetProperty("fechaOperacion").GetString().Should().Be("2026-02-10", "la entrega sigue siendo la de la original");
        rect.GetProperty("fechaDevengo").GetString().Should().Be("2026-05-04");
        var r = rect.GetProperty("rectificacion");
        (r.GetProperty("tipo").GetString(), r.GetProperty("causa").GetString(), r.GetProperty("causaNombre").GetString(), r.GetProperty("metodo").GetString())
            .Should().Be(("R1", "DescuentoPosterior", "Descuento posterior a la venta", "Sustitucion"));
        (r.GetProperty("importe").GetProperty("base").GetDecimal(), r.GetProperty("importe").GetProperty("iva").GetDecimal(), r.GetProperty("importe").GetProperty("total").GetDecimal()).Should().Be((-100m, -21m, -121m));

        // Cada trimestre lleva lo suyo, y el año, lo que queda.
        (await TrimestreAsync(c, 1)).Should().Be((1000m, 210m, 0m));
        (await TrimestreAsync(c, 2)).Should().Be((-100m, -21m, -100m));
        (await JsonAsync(c, "/informes/declaracion-anual?anio=2026")).GetProperty("modelo390").GetProperty("ivaDevengadoBase").GetDecimal().Should().Be(900m);
        var libro = (await JsonAsync(c, "/informes/libro-iva?tipo=Repercutido&desde=2026-04-01&hasta=2026-06-30")).GetProperty("asientos").EnumerateArray().Single();
        (libro.GetProperty("tipoDocumento").GetString(), libro.GetProperty("rectifica").GetString(), libro.GetProperty("base").GetDecimal()).Should().Be(("R1", original.GetProperty("numeroCompleto").GetString(), -100m));

        // También en las ventas y en los márgenes de cada mes.
        async Task<decimal> VentasAsync(string desde, string hasta) =>
            (await JsonAsync(c, $"/informes/ventas-cliente?desde={desde}&hasta={hasta}")).GetProperty("clientes").EnumerateArray().Sum(x => x.GetProperty("base").GetDecimal());
        async Task<decimal> IngresosAsync(string desde, string hasta) =>
            (await JsonAsync(c, $"/informes/margen-cliente?desde={desde}&hasta={hasta}")).GetProperty("clientes").EnumerateArray().Sum(x => x.GetProperty("ingresos").GetDecimal());
        (await VentasAsync("2026-02-01", "2026-02-28"), await VentasAsync("2026-05-01", "2026-05-31"), await VentasAsync("2026-01-01", "2026-12-31")).Should().Be((1000m, -100m, 900m));
        (await IngresosAsync("2026-02-01", "2026-02-28"), await IngresosAsync("2026-05-01", "2026-05-31"), await IngresosAsync("2026-01-01", "2026-12-31")).Should().Be((1000m, -100m, 900m));
    }

    [Fact]
    public async Task Lo_que_se_facturo_de_menos_por_error_va_a_la_declaracion_de_la_venta_y_se_avisa()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ConNifAsync(c);
        var id = (await FacturaDeAsync(c, cliente, "2026-02-10", 1000m)).GetProperty("id").GetGuid();

        var resp = await c.PostAsJsonAsync($"/facturas/{id}/rectificar", new { Causa = "ErrorImporte", FechaEmision = "2026-05-04", Lineas = Lineas(1100m) });
        resp.StatusCode.Should().Be(HttpStatusCode.Created);
        (await resp.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("codigoTipo").GetString().Should().Be("R4");
        Avisos(resp).Should().ContainSingle(a => a.Contains("primer trimestre", StringComparison.OrdinalIgnoreCase) || a.Contains("1T", StringComparison.Ordinal));
        (await TrimestreAsync(c, 1)).Should().Be((1100m, 231m, 100m));
        (await TrimestreAsync(c, 2)).Should().Be((0m, 0m, 0m));
    }

    [Fact]
    public async Task Lo_que_no_se_puede_se_rechaza_sin_gastar_un_numero()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ConNifAsync(c);
        var ruta = $"/facturas/{(await FacturaDeAsync(c, cliente, "2026-04-10", 1000m)).GetProperty("id").GetGuid()}/rectificar";

        (await RechazoAsync(c, ruta, new { Causa = "Otra", Lineas = Lineas(1m) })).Should().Be(("rectificativa.sin_motivo", HttpStatusCode.BadRequest));
        (await RechazoAsync(c, ruta, new { Causa = "ErrorImporte", Tipo = "R3", Lineas = Lineas(1m) })).Codigo.Should().Be("rectificativa.tipo_no_valido");
        (await RechazoAsync(c, ruta, new { Causa = "ErrorImporte", Tipo = "R5", Lineas = Lineas(1m) })).Codigo.Should().Be("rectificativa.tipo_no_valido");
        (await RechazoAsync(c, ruta, new { Causa = "ErrorImporte", FechaEmision = "2026-04-09", Lineas = Lineas(1m) })).Codigo.Should().Be("rectificativa.fecha_anterior");
        (await c.PutAsJsonAsync("/parametros/bloqueos", new[] { new { Tipo = "Rectificativa", Fecha = "2026-06-30" } })).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await RechazoAsync(c, ruta, new { Causa = "ErrorImporte", FechaEmision = "2026-06-30", Lineas = Lineas(1m) })).Codigo.Should().Be("rectificativa.periodo_bloqueado");

        (await CrearAsync(c, ruta, new { Causa = "ErrorImporte", Tipo = "R1", FechaEmision = "2026-07-01", Lineas = Lineas(900m) })).GetProperty("numeroCompleto").GetString().Should().Be("R2026/000001");
    }

    [Fact]
    public async Task Si_estaban_mal_los_datos_del_cliente_lleva_los_de_su_ficha()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ConNifAsync(c, "Bar La Plasa SL");
        var id = (await FacturaDeAsync(c, cliente, "2026-04-10", 1000m)).GetProperty("id").GetGuid();
        (await c.PutAsJsonAsync($"/clientes/{cliente}", new { Nombre = "Bar La Plaza SL", Calle = "Menor 2" })).IsSuccessStatusCode.Should().BeTrue();

        var rect = await CrearAsync(c, $"/facturas/{id}/rectificar", new { Causa = "ErrorDatosCliente", FechaEmision = "2026-04-20", Lineas = Lineas(1000m) });
        (rect.GetProperty("codigoTipo").GetString(), rect.GetProperty("clienteNombre").GetString(), rect.GetProperty("clienteCalle").GetString()).Should().Be(("R4", "Bar La Plaza SL", "Menor 2"));
        rect.GetProperty("rectificacion").GetProperty("facturas")[0].GetProperty("clienteNombre").GetString().Should().Be("Bar La Plasa SL");
    }

    [Fact]
    public async Task Hacienda_y_el_cliente_reciben_que_factura_corrige_por_que_y_en_cuanto()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ConNifAsync(c);
        var original = await FacturaDeAsync(c, cliente, "2026-02-10", 1000m);
        var numero = original.GetProperty("numeroCompleto").GetString()!;
        var rect = await CrearAsync(c, $"/facturas/{original.GetProperty("id").GetGuid()}/rectificar",
            new { Causa = "DevolucionMercancia", Motivo = "Dos cajas rotas", FechaEmision = "2026-05-04", Lineas = Lineas(900m) });
        var id = rect.GetProperty("id").GetGuid();

        string[] Valores(XDocument d, string nombre) => d.Descendants().Where(e => e.Name.LocalName == nombre).Select(e => e.Value).ToArray();

        var verifactu = XDocument.Parse(await c.GetStringAsync($"/facturas/{id}/verifactu.xml"));
        Valores(verifactu, "TipoFactura").Should().Equal("R1");
        Valores(verifactu, "TipoRectificativa").Should().Equal("S");
        verifactu.Descendants().Single(e => e.Name.LocalName == "IDFacturaRectificada").Elements().Select(e => e.Value).Skip(1).Should().Equal(numero, "10-02-2026");
        (Valores(verifactu, "BaseRectificada").Single(), Valores(verifactu, "CuotaRectificada").Single()).Should().Be(("1000.00", "210.00"));
        Valores(verifactu, "FechaOperacion").Should().Equal("10-02-2026");

        var sii = XDocument.Parse(await c.GetStringAsync("/informes/sii?tipo=Emitidas&ejercicio=2026&periodo=5"));
        (Valores(sii, "TipoFactura").Single(), Valores(sii, "TipoRectificativa").Single(), Valores(sii, "BaseRectificada").Single()).Should().Be(("R1", "S", "1000.00"));

        var facturae = XDocument.Parse(await c.GetStringAsync($"/facturas/{id}/facturae.xml"));
        var corrige = facturae.Descendants().Single(e => e.Name.LocalName == "Corrective");
        corrige.Elements().Select(e => e.Name.LocalName).Should().Equal(
            "InvoiceNumber", "ReasonCode", "ReasonDescription", "TaxPeriod", "CorrectionMethod", "CorrectionMethodDescription", "AdditionalReasonDescription", "InvoiceIssueDate");
        corrige.Elements().Where(e => e.Name.LocalName != "TaxPeriod").Select(e => e.Value).Should().Equal(
            numero, "16", "Base imponible", "01", "Rectificación íntegra", "Devolución de mercancía. Dos cajas rotas", "2026-02-10");
        corrige.Descendants().Where(e => e.Name.LocalName is "StartDate" or "EndDate").Select(e => e.Value).Should().Equal("2026-01-01", "2026-03-31");

        using var pdf = PdfDocument.Open(await c.GetByteArrayAsync($"/facturas/{id}/pdf"));
        var texto = string.Concat(pdf.GetPages().Select(p => p.Text));
        texto.Should().Contain($"Rectifica a la factura {numero} de 10/02/2026").And.Contain("Devolución de mercancía. Dos cajas rotas").And.Contain("Importe de la rectificación").And.Contain("-100,00");
    }

    [Fact]
    public async Task Un_ticket_se_corrige_siempre_con_la_clave_R5_y_sin_destinatario()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var ticket = await CrearAsync(c, "/tickets", new { Lineas = Lineas(10m) });
        var ruta = $"/facturas/{ticket.GetProperty("id").GetGuid()}/rectificar";
        (await RechazoAsync(c, ruta, new { Causa = "DevolucionMercancia", Tipo = "R1", Lineas = Lineas(5m) })).Codigo.Should().Be("rectificativa.tipo_no_valido");
        var rect = await CrearAsync(c, ruta, new { Causa = "DevolucionMercancia", Lineas = Lineas(5m) });
        rect.GetProperty("codigoTipo").GetString().Should().Be("R5");
        var xml = await c.GetStringAsync($"/facturas/{rect.GetProperty("id").GetGuid()}/verifactu.xml");
        xml.Should().Contain("<sf:TipoFactura>R5</sf:TipoFactura>").And.NotContain("Destinatario");
    }

    [Fact]
    public async Task Una_entrega_a_otro_pais_corregida_en_otro_trimestre_se_declara_en_el_349_como_rectificacion()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = (await CrearAsync(c, "/clientes", new { Nombre = "Feinkost Berlin GmbH", NifIva = "DE136695976", Pais = "DE", RegimenIva = "Intracomunitario" })).GetProperty("id").GetGuid();
        var id = (await FacturaDeAsync(c, cliente, "2026-02-10", 1000m)).GetProperty("id").GetGuid();
        await CrearAsync(c, $"/facturas/{id}/rectificar", new { Causa = "DescuentoPosterior", FechaEmision = "2026-05-04", Lineas = Lineas(900m, "IVA0") });

        (await JsonAsync(c, "/informes/modelo-349?anio=2026&trimestre=1")).GetProperty("operadores")[0].GetProperty("baseImponible").GetDecimal().Should().Be(1000m);
        var segundo = await JsonAsync(c, "/informes/modelo-349?anio=2026&trimestre=2");
        segundo.GetProperty("operadores").GetArrayLength().Should().Be(0);
        var corrige = segundo.GetProperty("rectificaciones").EnumerateArray().Single();
        (corrige.GetProperty("nifIva").GetString(), corrige.GetProperty("ejercicio").GetInt32(), corrige.GetProperty("periodo").GetString(), corrige.GetProperty("baseRectificada").GetDecimal(), corrige.GetProperty("baseAnterior").GetDecimal())
            .Should().Be(("DE136695976", 2026, "1T", 900m, 1000m));
        var fichero = System.Text.Encoding.Latin1.GetString(await c.GetByteArrayAsync("/informes/modelo-349/fichero?anio=2026&trimestre=2"));
        fichero.Split("\r\n", StringSplitOptions.RemoveEmptyEntries)[1].Substring(146, 32).Should().Be("20261T" + "0000000090000" + "0000000100000");
    }
}
