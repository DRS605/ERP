using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// El IVA de una venta es del día en que se entrega, no del de la factura (art. 75 de la Ley 37/1992): va en la declaración, el libro y el envío al SII de ese
/// periodo, y la fecha de entrega consta donde la piden cuando no es la de la factura.
/// </summary>
public sealed class IvaPorFechaDeEntregaTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public IvaPorFechaDeEntregaTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record FacturaResp(Guid Id, string NumeroCompleto, DateOnly FechaEmision, DateOnly FechaOperacion, DateOnly FechaDevengo);
    private sealed record Modelo303(decimal IvaDevengadoBase, decimal IvaDevengadoCuota, int FacturasDeOtraFecha, decimal CuotaDeOtraFecha, int FacturasDeOtroTrimestre, decimal CuotaDeOtroTrimestre);
    private sealed record Modelo130(decimal IngresosAcumulados);
    private sealed record Igic(decimal DevengadoCuota);
    private sealed record Trimestral(Modelo303 Modelo303, Modelo130 Modelo130, Igic? Igic);
    private sealed record Asiento(DateOnly Fecha, DateOnly? FechaOperacion, string Documento, decimal Cuota);
    private sealed record Libro(List<Asiento> Asientos, decimal TotalCuota);
    private sealed record Operador(string Clave, string NifIva, decimal BaseImponible);
    private sealed record Modelo349(List<Operador> Operadores);

    private static DateOnly F(string fecha) => DateOnly.ParseExact(fecha, "yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static async Task<Guid> ClienteAsync(HttpClient c) =>
        (await (await c.PostAsJsonAsync("/clientes", new { Nombre = "Restaurante La Ola SL", NifFiscal = Ayudas.GenerarNif() })).Content.ReadFromJsonAsync<IdResp>())!.Id;

    private static async Task<(FacturaResp Factura, List<string> Avisos)> FacturarAsync(HttpClient c, Guid clienteId, string emision, string? operacion, decimal precio = 1000m, string iva = "IVA21")
    {
        var resp = await c.PostAsJsonAsync("/facturas", new
        {
            ClienteId = clienteId,
            FechaEmision = emision,
            FechaOperacion = operacion,
            Lineas = new[] { new { Cantidad = 1m, Descripcion = "Aceite", PrecioUnitario = precio, CodigoIva = iva } },
        });
        resp.IsSuccessStatusCode.Should().BeTrue("{0}", await resp.Content.ReadAsStringAsync());
        var avisos = resp.Headers.TryGetValues("X-Avisos", out var valores)
            ? JsonSerializer.Deserialize<List<string>>(Uri.UnescapeDataString(valores.Single()))!
            : [];
        return ((await resp.Content.ReadFromJsonAsync<FacturaResp>())!, avisos);
    }

    private static async Task<Trimestral> TrimestreAsync(HttpClient c, int trimestre) =>
        (await c.GetFromJsonAsync<Trimestral>($"/informes/resumen-trimestral?anio=2026&trimestre={trimestre}"))!;

    [Fact]
    public async Task Lo_entregado_en_marzo_y_facturado_en_abril_se_declara_en_el_primer_trimestre()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var (deMarzo, _) = await FacturarAsync(c, cliente, "2026-04-03", "2026-03-31");
        var (deAbril, _) = await FacturarAsync(c, cliente, "2026-04-10", null, 100m);

        deMarzo.FechaDevengo.Should().Be(F("2026-03-31"));
        deAbril.FechaDevengo.Should().Be(F("2026-04-10"));

        var t1 = await TrimestreAsync(c, 1);
        t1.Modelo303.Should().Be(new Modelo303(1000m, 210m, 1, 210m, 0, 0m));
        t1.Modelo130.IngresosAcumulados.Should().Be(1000m);
        var t2 = await TrimestreAsync(c, 2);
        t2.Modelo303.Should().Be(new Modelo303(100m, 21m, 0, 0m, 1, 210m));
        t2.Modelo130.IngresosAcumulados.Should().Be(1100m);

        var libro = (await c.GetFromJsonAsync<Libro>("/informes/libro-iva?tipo=Repercutido&desde=2026-01-01&hasta=2026-03-31"))!;
        libro.Asientos.Should().Equal(new Asiento(F("2026-04-03"), F("2026-03-31"), deMarzo.NumeroCompleto, 210m));
        (await c.GetFromJsonAsync<Libro>("/informes/libro-iva?tipo=Repercutido&desde=2026-04-01&hasta=2026-06-30"))!
            .Asientos.Should().Equal(new Asiento(F("2026-04-10"), null, deAbril.NumeroCompleto, 21m));
        (await c.GetStringAsync("/informes/libro-iva/csv?tipo=Repercutido&desde=2026-01-01&hasta=2026-03-31")).Should().Contain($"03/04/2026;31/03/2026;{deMarzo.NumeroCompleto}");
    }

    [Fact]
    public async Task La_factura_electronica_el_registro_de_verifactu_y_el_sii_llevan_la_fecha_de_entrega_si_es_otra()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var (deMarzo, _) = await FacturarAsync(c, cliente, "2026-04-03", "2026-03-31");
        var (deAbril, _) = await FacturarAsync(c, cliente, "2026-04-10", null, 100m);

        (await c.GetStringAsync($"/facturas/{deMarzo.Id}/verifactu.xml")).Should().Contain("<sf:FechaOperacion>31-03-2026</sf:FechaOperacion>");
        (await c.GetStringAsync($"/facturas/{deAbril.Id}/verifactu.xml")).Should().NotContain("FechaOperacion");
        (await c.GetStringAsync($"/facturas/{deMarzo.Id}/facturae.xml")).Should().Contain("<OperationDate>2026-03-31</OperationDate>");
        (await c.GetStringAsync($"/facturas/{deAbril.Id}/facturae.xml")).Should().NotContain("OperationDate");

        var marzo = await c.GetStringAsync("/informes/sii?tipo=Emitidas&ejercicio=2026&periodo=3");
        marzo.Should().Contain(deMarzo.NumeroCompleto).And.Contain("FechaOperacion>31-03-2026<").And.Contain("FechaExpedicionFacturaEmisor>03-04-2026<").And.NotContain(deAbril.NumeroCompleto);
        var abril = await c.GetStringAsync("/informes/sii?tipo=Emitidas&ejercicio=2026&periodo=4");
        abril.Should().Contain(deAbril.NumeroCompleto).And.NotContain(deMarzo.NumeroCompleto).And.NotContain("FechaOperacion>");
    }

    [Fact]
    public async Task Una_factura_anulada_no_se_envia_al_sii()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (factura, _) = await FacturarAsync(c, await ClienteAsync(c), "2026-04-10", null);
        (await c.PostAsJsonAsync($"/facturas/{factura.Id}/anular", new { Motivo = "Emitida por error" })).StatusCode.Should().Be(HttpStatusCode.OK);

        (await c.GetStringAsync("/informes/sii?tipo=Emitidas&ejercicio=2026&periodo=4")).Should().NotContain(factura.NumeroCompleto);
    }

    [Fact]
    public async Task Una_entrega_a_otro_pais_de_la_union_se_declara_el_15_del_mes_siguiente_si_se_factura_mas_tarde()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var italiano = (await (await c.PostAsJsonAsync("/clientes", new
        {
            Nombre = "Vendite SRL", NifFiscal = "X1234567L", NifIva = "IT12345678901", Calle = "Via Roma 1", CodigoPostal = "20121", Poblacion = "Milano", Pais = "IT", RegimenIva = "Intracomunitario",
        })).Content.ReadFromJsonAsync<IdResp>())!.Id;

        var (tarde, avisos) = await FacturarAsync(c, italiano, "2026-07-02", "2026-05-20", 700m);
        var (pronto, _) = await FacturarAsync(c, italiano, "2026-07-03", "2026-06-30", 300m);

        tarde.FechaDevengo.Should().Be(F("2026-06-15"));
        pronto.FechaDevengo.Should().Be(F("2026-07-03"), "se factura antes del día 15 del mes siguiente al envío");
        avisos.Should().BeEmpty("no lleva cuota");
        (await c.GetFromJsonAsync<Modelo349>("/informes/modelo-349?anio=2026&trimestre=2"))!.Operadores.Should().Equal(new Operador("E", "IT12345678901", 700m));
        (await c.GetFromJsonAsync<Modelo349>("/informes/modelo-349?anio=2026&trimestre=3"))!.Operadores.Should().Equal(new Operador("E", "IT12345678901", 300m));
    }

    [Fact]
    public async Task Avisa_si_el_iva_es_de_un_trimestre_que_ya_se_ha_tenido_que_declarar()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var hoy = Ayudas.Hoy;
        var haceUnAnio = hoy.AddYears(-1);

        var (_, avisos) = await FacturarAsync(c, cliente, hoy.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), haceUnAnio.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        avisos.Should().ContainSingle().Which.Should().StartWith($"El IVA de esta factura corresponde al {((haceUnAnio.Month - 1) / 3) + 1}T de {haceUnAnio.Year}");

        var (_, deHoy) = await FacturarAsync(c, cliente, hoy.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), null);
        deHoy.Should().BeEmpty();
    }

    [Fact]
    public async Task Una_rectificativa_se_declara_cuando_se_hace()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (factura, _) = await FacturarAsync(c, await ClienteAsync(c), "2026-04-03", "2026-03-31");

        var resp = await c.PostAsJsonAsync($"/facturas/{factura.Id}/rectificar", new
        {
            Motivo = "Precio equivocado",
            FechaEmision = "2026-05-08",
            Lineas = new[] { new { Cantidad = 1m, Descripcion = "Aceite", PrecioUnitario = 900m, CodigoIva = "IVA21" } },
        });
        resp.IsSuccessStatusCode.Should().BeTrue("{0}", await resp.Content.ReadAsStringAsync());

        (await resp.Content.ReadFromJsonAsync<FacturaResp>())!.FechaDevengo.Should().Be(F("2026-05-08"));
        (await TrimestreAsync(c, 1)).Modelo303.IvaDevengadoCuota.Should().Be(210m, "la venta ya se declaró en su trimestre");
        (await TrimestreAsync(c, 2)).Modelo303.IvaDevengadoCuota.Should().Be(-21m);
    }
}
