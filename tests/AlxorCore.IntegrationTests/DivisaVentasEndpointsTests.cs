using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Xml.Linq;
using FluentAssertions;
using UglyToad.PdfPig;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// V2d2: presupuesto, pedido, albarán y factura en la moneda del cliente. El cliente ve su moneda en todo; la contabilidad, los impuestos y los informes de la
/// empresa van en euros, al cambio de cada documento.
/// </summary>
public sealed class DivisaVentasEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public DivisaVentasEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdDto(Guid Id);
    private sealed record ProblemaDto(string? Codigo, string? Title);
    private sealed record LineaDocumentoDto(Guid Id, string Descripcion, decimal Cantidad, decimal PrecioUnitario);
    private sealed record TotalesDto(decimal Base, decimal Iva, decimal Total);
    private sealed record DocumentoDto(Guid Id, string NumeroCompleto, DateOnly Fecha, string Divisa, decimal Cambio, bool CambioPactado, TotalesDto? Totales, List<LineaDocumentoDto> Lineas);
    private sealed record ImportesDto(decimal Base, decimal Iva, decimal Total);
    private sealed record LineaFacturaDto(string Descripcion, decimal PrecioUnitario, decimal Base, decimal? PrecioDivisa, decimal? BaseDivisa);
    private sealed record PlazoDto(DateOnly Fecha, decimal Importe, decimal? ImporteDivisa);
    private sealed record FacturaDto(Guid Id, string NumeroCompleto, string Divisa, decimal Cambio, bool CambioPactado, decimal BaseImponible, decimal CuotaIva, decimal Total, ImportesDto? EnDivisa,
        List<LineaFacturaDto> Lineas, List<PlazoDto> Vencimientos);
    private sealed record PrevistaDto(string Divisa, decimal Cambio, decimal Base, decimal Total, List<string> Avisos);
    private sealed record EnListaDto(Guid Id, string NumeroCompleto, decimal Base, decimal Total, string Divisa, decimal? BaseDivisa, decimal? TotalDivisa, decimal BasePendiente, decimal? BasePendienteDivisa);
    private sealed record ListaDto(List<EnListaDto>? Pedidos, List<EnListaDto>? Albaranes, List<EnListaDto>? Facturas);
    private sealed record EnTrazaDto(string Tipo, string NumeroCompleto, decimal Importe, string Divisa);
    private sealed record PropuestaDto(List<PropuestaFacturaDto> Facturas);
    private sealed record PropuestaFacturaDto(string? Detalle, PrevistaEnBloqueDto? Factura, string? Impedimento, JsonElement? Peticion);
    private sealed record PrevistaEnBloqueDto(string Divisa, decimal Total, decimal? TotalDivisa);
    private sealed record PrecioDto(decimal Precio);
    private sealed record CargoDto(string Concepto, decimal Valor);
    private sealed record PropuestaCabeceraDto(string Divisa);
    private sealed record RecuperableDto(string NumeroCompleto, string Divisa, decimal Cambio, bool CambioPactado);
    private sealed record EmpezarDto(PropuestaCabeceraDto Propuesta, List<RecuperableDto> Documentos);
    private sealed record ApunteDto(string CuentaCodigo, decimal Debe, decimal Haber);
    private sealed record AsientoDto(Guid Id, string Concepto, List<ApunteDto> Apuntes);
    private sealed record Modelo303Dto(decimal IvaDevengadoBase, decimal IvaDevengadoCuota);
    private sealed record TrimestralDto(Modelo303Dto Modelo303);
    private sealed record ClienteDto(Guid Id, string Nombre, string? Divisa);
    private sealed record ErrorFilaDto(int Fila, string Mensaje);
    private sealed record ImportacionDto(int Importadas, List<ErrorFilaDto> Errores);
    private sealed record AccesoDto(string Token);
    private sealed record SituacionDto(decimal TotalAlbaranes);
    private sealed record ArticuloPortalDto(Guid Id, decimal Precio, string Divisa);
    private sealed record PedidoPortalDto(Guid Id, decimal Total, string Divisa);
    private sealed record FacturaPortalDto(decimal Total, string Divisa, decimal? TotalDivisa);
    private sealed record ResumenPortalDto(List<FacturaPortalDto> Facturas);

    private static async Task<T> LeerAsync<T>(HttpResponseMessage r)
    {
        r.IsSuccessStatusCode.Should().BeTrue("{0}", await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task<string> ProblemaAsync(HttpResponseMessage r, HttpStatusCode estado, string codigo)
    {
        r.StatusCode.Should().Be(estado, "{0}", await r.Content.ReadAsStringAsync());
        var problema = (await r.Content.ReadFromJsonAsync<ProblemaDto>())!;
        problema.Codigo.Should().Be(codigo);
        return problema.Title!;
    }

    private static List<string> Avisos(HttpResponseMessage r) => r.Headers.TryGetValues("X-Avisos", out var v) ? JsonSerializer.Deserialize<List<string>>(Uri.UnescapeDataString(v.Single()))! : [];

    private static async Task<Guid> CrearAsync(HttpClient c, string ruta, object datos) => (await LeerAsync<IdDto>(await c.PostAsJsonAsync(ruta, datos))).Id;

    private static Task<HttpResponseMessage> PonerCambioAsync(HttpClient c, string divisa, decimal porEuro, DateOnly? fecha = null) =>
        c.PostAsJsonAsync("/tipos-cambio", new { Divisa = divisa, Fecha = fecha ?? Ayudas.Hoy, PorEuro = porEuro });

    private static Task<Guid> ClienteAsync(HttpClient c, string? divisa = "USD", string nombre = "Trading Levante SL", Guid? facturarA = null) => CrearAsync(c, "/clientes", new
    {
        Nombre = nombre, NifFiscal = Ayudas.GenerarNif(), Calle = "Avenida del Puerto 5", CodigoPostal = "46001", Poblacion = "Valencia", Provincia = "Valencia", Pais = "ES", Divisa = divisa, FacturarAId = facturarA,
    });

    private static Task<Guid> ArticuloAsync(HttpClient c, decimal precio = 2m, string nombre = "Naranja") => CrearAsync(c, "/productos", new
    {
        Nombre = nombre, PrecioUnitario = precio, PrecioCompra = 1m, CodigoIva = "IVA21", Tipo = "Bien", ControlarStock = true, StockInicial = 100m,
    });

    private static async Task<DocumentoDto> DocumentoAsync(HttpClient c, string ruta, Guid id) => (await c.GetFromJsonAsync<DocumentoDto>($"/{ruta}/{id}"))!;

    private static async Task<FacturaDto> FacturaAsync(HttpClient c, Guid id) => (await c.GetFromJsonAsync<FacturaDto>($"/facturas/{id}"))!;

    private static object[] Unidades(Guid articulo, decimal cantidad) => [new { ProductoId = articulo, Cantidad = cantidad }];

    private static async Task<DocumentoDto> PedidoAsync(HttpClient c, Guid cliente, Guid articulo, decimal cantidad = 10m, string? divisa = null, decimal? cambio = null) =>
        await DocumentoAsync(c, "pedidos-venta", await CrearAsync(c, "/pedidos-venta", new { ClienteId = cliente, Lineas = Unidades(articulo, cantidad), Confirmar = true, Divisa = divisa, Cambio = cambio }));

    private static async Task<DocumentoDto> AlbaranAsync(HttpClient c, Guid cliente, object[] lineas, string? divisa = null, decimal? cambio = null, DateOnly? fecha = null) =>
        await DocumentoAsync(c, "albaranes-venta", await CrearAsync(c, "/albaranes-venta", new { ClienteId = cliente, Lineas = lineas, Divisa = divisa, Cambio = cambio, Fecha = fecha }));

    private static object De(DocumentoDto pedido, decimal cantidad) => new { PedidoId = pedido.Id, LineaPedidoId = pedido.Lineas[0].Id, Cantidad = cantidad };

    private static async Task<FacturaDto> FacturarAsync(HttpClient c, params Guid[] albaranes) =>
        await FacturaAsync(c, (await LeerAsync<IdDto>(await c.PostAsJsonAsync("/albaranes-venta/facturar", new { AlbaranIds = albaranes }))).Id);

    private static async Task<string> TextoAsync(HttpClient c, string ruta)
    {
        using var pdf = PdfDocument.Open(await c.GetByteArrayAsync(ruta));
        return string.Join(' ', pdf.GetPages().SelectMany(p => p.GetWords()).Select(w => w.Text));
    }

    private static object LineaLibre(decimal precio, decimal cantidad = 1m) => new { Descripcion = "Servicio", Cantidad = cantidad, PrecioUnitario = precio, CodigoIva = "IVA21" };

    // ------------------------------------------------------------------------- El circuito

    [Fact]
    public async Task Del_presupuesto_a_la_factura_en_dolares_y_los_impuestos_en_euros()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await LeerAsync<object>(await PonerCambioAsync(c, "USD", 1.1m));
        var (cliente, naranja) = (await ClienteAsync(c), await ArticuloAsync(c));

        // Lo propone su ficha, y el precio del catálogo, que está en euros, sale en dólares.
        var presupuesto = await DocumentoAsync(c, "presupuestos", await CrearAsync(c, "/presupuestos", new { ClienteId = cliente, Lineas = Unidades(naranja, 10m) }));
        (presupuesto.Divisa, presupuesto.Cambio, presupuesto.CambioPactado, presupuesto.Lineas.Single().PrecioUnitario).Should().Be(("USD", 1.1m, false, 2.2m));

        var pedido = await DocumentoAsync(c, "pedidos-venta", await CrearAsync(c, "/pedidos-venta/desde-presupuesto", new { PresupuestoId = presupuesto.Id, Confirmar = true }));
        (pedido.Divisa, pedido.Cambio, pedido.Totales).Should().Be(("USD", 1.1m, new TotalesDto(22m, 4.62m, 26.62m)));
        var albaran = await AlbaranAsync(c, cliente, [De(pedido, 10m)]);
        (albaran.Divisa, albaran.Totales!.Total).Should().Be(("USD", 26.62m));

        var factura = await FacturarAsync(c, albaran.Id);
        (factura.Divisa, factura.Cambio, factura.EnDivisa).Should().Be(("USD", 1.1m, new ImportesDto(22m, 4.62m, 26.62m)));
        (factura.BaseImponible, factura.CuotaIva, factura.Total).Should().Be((20m, 4.2m, 24.2m));
        factura.Lineas.Single().Should().Match<LineaFacturaDto>(l => l.PrecioDivisa == 2.2m && l.PrecioUnitario == 2m && l.BaseDivisa == 22m && l.Base == 20m);
        factura.Vencimientos.Should().OnlyContain(v => v.ImporteDivisa == 26.62m && v.Importe == 24.2m);

        // La traza y las listas: cada uno en la suya, y lo que suma la lista, en euros.
        (await c.GetFromJsonAsync<List<EnTrazaDto>>($"/ventas/traza?tipo=Presupuesto&id={presupuesto.Id}"))!.Should().HaveCount(4).And.OnlyContain(t => t.Divisa == "USD");
        (await c.GetFromJsonAsync<ListaDto>("/pedidos-venta/lista"))!.Pedidos!.Single().Should().Match<EnListaDto>(p => p.Divisa == "USD" && p.BaseDivisa == 22m && p.Base == 20m);
        (await c.GetFromJsonAsync<ListaDto>("/facturas/lista"))!.Facturas!.Single().Should().Match<EnListaDto>(f => f.Divisa == "USD" && f.TotalDivisa == 26.62m && f.Total == 24.2m);
        (await c.GetFromJsonAsync<ListaDto>("/albaranes-venta"))!.Albaranes!.Single().Should().Match<EnListaDto>(a => a.BasePendiente == 0m && a.BasePendienteDivisa == 0m);

        // A Hacienda se le declara en euros, y la factura lleva la cuota también en euros.
        (await c.GetStringAsync($"/facturas/{factura.Id}/verifactu.xml")).Should().Contain("<sf:ImporteTotal>24.20</sf:ImporteTotal>").And.NotContain("26.62");
        var facturae = XDocument.Parse(await c.GetStringAsync($"/facturas/{factura.Id}/facturae.xml"));
        facturae.Descendants("InvoiceCurrencyCode").Select(x => x.Value).Distinct().Should().Equal("USD");
        facturae.Descendants("TaxCurrencyCode").Single().Value.Should().Be("EUR");
        facturae.Descendants("InvoiceTotal").Single().Value.Should().StartWith("26.62");
        facturae.Descendants("ExchangeRateDetails").Should().ContainSingle();
        var papel = await TextoAsync(c, $"/facturas/{factura.Id}/pdf");
        papel.Should().Contain("26,62 USD").And.Contain("4,20 €").And.Contain("1 € = 1,10 USD");
        (await TextoAsync(c, $"/pedidos-venta/{pedido.Id}/pdf")).Should().Contain("26,62 USD").And.NotContain("€");

        var hoy = Ayudas.Hoy;
        (await c.GetFromJsonAsync<TrimestralDto>($"/informes/resumen-trimestral?anio={hoy.Year}&trimestre={((hoy.Month - 1) / 3) + 1}"))!.Modelo303.Should().Be(new Modelo303Dto(20m, 4.2m));
    }

    [Fact]
    public async Task El_cambio_acordado_pasa_de_uno_a_otro_y_el_que_no_es_el_del_dia_de_cada_uno()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await LeerAsync<object>(await PonerCambioAsync(c, "USD", 1.1m, Ayudas.Hoy.AddDays(-3)));
        await LeerAsync<object>(await PonerCambioAsync(c, "USD", 1.25m));
        var (cliente, naranja) = (await ClienteAsync(c), await ArticuloAsync(c));

        // Entregado hace tres días y facturado hoy: el IVA va al cambio del día en que se entregó.
        var albaran = await AlbaranAsync(c, cliente, Unidades(naranja, 10m), fecha: Ayudas.Hoy.AddDays(-3));
        (albaran.Cambio, albaran.Totales!.Base).Should().Be((1.1m, 22m));
        var factura = await FacturarAsync(c, albaran.Id);
        (factura.Cambio, factura.BaseImponible, factura.EnDivisa!.Base).Should().Be((1.1m, 20m, 22m));

        // Con uno de hoy, el de hoy.
        var deHoy = await AlbaranAsync(c, cliente, Unidades(naranja, 10m));
        (deHoy.Cambio, deHoy.Totales!.Base).Should().Be((1.25m, 25m));

        // Acordado en el pedido: el mismo hasta la factura.
        var pedido = await PedidoAsync(c, cliente, naranja, cambio: 1.2m);
        (pedido.Cambio, pedido.CambioPactado, pedido.Lineas[0].PrecioUnitario).Should().Be((1.2m, true, 2.4m));
        var entregado = await AlbaranAsync(c, cliente, [De(pedido, 10m)]);
        (entregado.Cambio, entregado.CambioPactado).Should().Be((1.2m, true));
        var suya = await FacturarAsync(c, entregado.Id);
        (suya.Cambio, suya.CambioPactado, suya.EnDivisa!.Base, suya.BaseImponible).Should().Be((1.2m, true, 24m, 20m));

        // Uno que se aleja se admite, pero se dice.
        var raro = await c.PostAsJsonAsync("/pedidos-venta", new { ClienteId = cliente, Lineas = Unidades(naranja, 1m), Cambio = 0.8m });
        await LeerAsync<IdDto>(raro);
        Avisos(raro).Should().Contain(a => a.Contains("difiere del registrado en Divisas"));
    }

    [Fact]
    public async Task Sin_cambio_no_se_puede_salvo_que_se_haya_acordado_uno()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (cliente, naranja) = (await ClienteAsync(c), await ArticuloAsync(c));
        object Pedido(string? divisa = null, decimal? cambio = null) => new { ClienteId = cliente, Lineas = Unidades(naranja, 10m), Divisa = divisa, Cambio = cambio };

        (await ProblemaAsync(await c.PostAsJsonAsync("/pedidos-venta", Pedido()), HttpStatusCode.BadRequest, "divisa.sin_tasa")).Should().Contain("Regístralo en Divisas o indica el acordado");
        await ProblemaAsync(await c.PostAsJsonAsync("/pedidos-venta", Pedido("XXZ")), HttpStatusCode.BadRequest, "divisa.desconocida");
        await ProblemaAsync(await c.PostAsJsonAsync("/pedidos-venta", Pedido("JPY", 160m)), HttpStatusCode.BadRequest, "divisa.sin_centimos");
        await ProblemaAsync(await c.PostAsJsonAsync("/pedidos-venta", Pedido("USD", -1m)), HttpStatusCode.BadRequest, "divisa.cambio_invalido");
        await ProblemaAsync(await c.PostAsJsonAsync("/facturas", new { ClienteId = cliente, Lineas = new[] { LineaLibre(100m) } }), HttpStatusCode.BadRequest, "divisa.sin_tasa");

        (await PedidoAsync(c, cliente, naranja, cambio: 1.2m)).Cambio.Should().Be(1.2m);
        // En euros, aunque sea de los que pagan en dólares.
        (await PedidoAsync(c, cliente, naranja, divisa: "EUR")).Should().Match<DocumentoDto>(p => p.Divisa == "EUR" && p.Cambio == 1m && p.Lineas[0].PrecioUnitario == 2m);
    }

    // ------------------------------------------------------------------------- Cambiarla y juntarlas

    [Fact]
    public async Task Al_cambiar_de_moneda_un_pedido_sus_precios_y_cargos_se_pasan_a_la_nueva()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await LeerAsync<object>(await PonerCambioAsync(c, "USD", 1.1m));
        var (cliente, naranja) = (await ClienteAsync(c, null), await ArticuloAsync(c));
        var pedido = await DocumentoAsync(c, "pedidos-venta", await CrearAsync(c, "/pedidos-venta", new
        {
            ClienteId = cliente, Confirmar = true, Lineas = new object[] { new { ProductoId = naranja, Cantidad = 10m, PrecioUnitario = 3m } }, Cargos = new[] { new { Concepto = "Portes", Valor = 10m, CodigoIva = "IVA21" } },
        }));
        (pedido.Divisa, pedido.Totales).Should().Be(("EUR", new TotalesDto(40m, 8.4m, 48.4m)));

        var enDolares = await LeerAsync<DocumentoDto>(await c.PutAsJsonAsync($"/pedidos-venta/{pedido.Id}", new { Divisa = "USD" }));
        (enDolares.Divisa, enDolares.Cambio, enDolares.Lineas[0].PrecioUnitario, enDolares.Totales!.Base).Should().Be(("USD", 1.1m, 3.3m, 44m));

        // Con algo entregado ya no se puede; el cambio, sí.
        await LeerAsync<object>(await c.PostAsJsonAsync($"/pedidos-venta/{pedido.Id}/entregar", new { Lineas = new[] { new { LineaPedidoId = pedido.Lineas[0].Id, Cantidad = 4m } } }));
        await ProblemaAsync(await c.PutAsJsonAsync($"/pedidos-venta/{pedido.Id}", new { Divisa = "EUR" }), HttpStatusCode.Conflict, "pedidoventa.divisa_con_entregas");
        var acordado = await LeerAsync<DocumentoDto>(await c.PutAsJsonAsync($"/pedidos-venta/{pedido.Id}", new { Cambio = 1.2m }));
        (acordado.Cambio, acordado.CambioPactado, acordado.Lineas[0].PrecioUnitario).Should().Be((1.2m, true, 3.3m), "el precio es el que se le dijo");
    }

    [Fact]
    public async Task No_se_juntan_monedas_y_en_bloque_sale_una_factura_por_cada_una()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await LeerAsync<object>(await PonerCambioAsync(c, "USD", 1.1m));
        var (cliente, naranja) = (await ClienteAsync(c), await ArticuloAsync(c));
        var (dolares, euros) = (await PedidoAsync(c, cliente, naranja), await PedidoAsync(c, cliente, naranja, divisa: "EUR"));

        (await ProblemaAsync(await c.PostAsJsonAsync("/albaranes-venta", new { ClienteId = cliente, Lineas = new[] { De(dolares, 5m), De(euros, 5m) } }), HttpStatusCode.BadRequest, "albaranventa.varias_divisas"))
            .Should().Contain("en USD").And.Contain("en EUR");
        await ProblemaAsync(await c.PostAsJsonAsync("/albaranes-venta", new { ClienteId = cliente, Lineas = new[] { De(dolares, 5m) }, Divisa = "EUR" }), HttpStatusCode.BadRequest, "albaranventa.otra_divisa");
        var (a, b) = (await AlbaranAsync(c, cliente, [De(dolares, 10m)]), await AlbaranAsync(c, cliente, [De(euros, 10m)]));
        await ProblemaAsync(await c.PostAsJsonAsync("/albaranes-venta/facturar", new { AlbaranIds = new[] { a.Id, b.Id } }), HttpStatusCode.BadRequest, "factura.varias_divisas");

        (await c.GetFromJsonAsync<ListaDto>("/albaranes-venta"))!.Albaranes!.Select(x => (x.Divisa, x.BasePendiente, x.BasePendienteDivisa)).Should().BeEquivalentTo(new[] { ("USD", 20m, (decimal?)22m), ("EUR", 20m, null) });
        // El riesgo y la situación del cliente, en euros.
        (await c.GetFromJsonAsync<SituacionDto>($"/clientes/{cliente}/situacion"))!.TotalAlbaranes.Should().Be(48.4m, "con sus impuestos");
        var propuesta = await LeerAsync<PropuestaDto>(await c.PostAsJsonAsync("/albaranes-venta/facturacion/propuesta", new { }));
        propuesta.Facturas.Should().OnlyContain(f => f.Impedimento == null);
        propuesta.Facturas.Select(f => f.Factura).Should().BeEquivalentTo(new[] { new PrevistaEnBloqueDto("USD", 24.2m, 26.62m), new PrevistaEnBloqueDto("EUR", 24.2m, null) });
        propuesta.Facturas.Select(f => f.Detalle).Should().Contain(d => d!.Contains("En USD")).And.Contain(d => d!.Contains("En euros"));
        await LeerAsync<object>(await c.PostAsJsonAsync("/albaranes-venta/facturacion", propuesta.Facturas.Select(f => f.Peticion)));
        (await c.GetFromJsonAsync<ListaDto>("/facturas/lista"))!.Facturas!.Select(f => (f.Divisa, f.Total)).Should().BeEquivalentTo(new[] { ("USD", 24.2m), ("EUR", 24.2m) });
    }

    [Fact]
    public async Task La_factura_a_mano_recupera_lineas_en_su_moneda_y_sus_vencimientos_se_escriben_en_ella()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await LeerAsync<object>(await PonerCambioAsync(c, "USD", 1.1m));
        var (cliente, naranja) = (await ClienteAsync(c), await ArticuloAsync(c));
        var albaran = await AlbaranAsync(c, cliente, Unidades(naranja, 10m), cambio: 1.2m);

        var empezar = (await c.GetFromJsonAsync<EmpezarDto>($"/facturas/nueva?clienteId={cliente}"))!;
        empezar.Propuesta.Divisa.Should().Be("USD");
        empezar.Documentos.Single().Should().Match<RecuperableDto>(d => d.Divisa == "USD" && d.Cambio == 1.2m && d.CambioPactado);

        object Factura(object? vencimientos = null) => new
        {
            ClienteId = cliente, Lineas = new object[] { new { AlbaranId = albaran.Id, LineaAlbaranId = albaran.Lineas[0].Id, Cantidad = 10m }, LineaLibre(6m) }, Vencimientos = vencimientos,
        };
        var prevista = await LeerAsync<PrevistaDto>(await c.PostAsJsonAsync("/facturas/prever", Factura()));
        (prevista.Divisa, prevista.Cambio, prevista.Base, prevista.Total).Should().Be(("USD", 1.2m, 30m, 36.3m));

        var hoy = Ayudas.Hoy;
        (await ProblemaAsync(await c.PostAsJsonAsync("/facturas", Factura(new[] { new { Fecha = hoy, Importe = 30m } })), HttpStatusCode.BadRequest, "factura.vencimientos_no_suman")).Should().Contain("36,30 USD");
        var emitida = await LeerAsync<FacturaDto>(await c.PostAsJsonAsync("/facturas", Factura(new[] { new { Fecha = hoy, Importe = 20m }, new { Fecha = hoy.AddDays(30), Importe = 16.3m } })));
        (emitida.BaseImponible, emitida.CuotaIva, emitida.Total).Should().Be((25m, 5.25m, 30.25m));
        emitida.Vencimientos.Select(v => (v.ImporteDivisa, v.Importe)).Should().Equal((20m, 16.67m), (16.3m, 13.58m));

        // La que la corrige va en su moneda y a su cambio.
        await LeerAsync<object>(await PonerCambioAsync(c, "USD", 1.5m));
        var rectificativa = await LeerAsync<FacturaDto>(await c.PostAsJsonAsync($"/facturas/{emitida.Id}/rectificar", new { Motivo = "Precio", Lineas = new[] { LineaLibre(24m) } }));
        (rectificativa.Divisa, rectificativa.Cambio, rectificativa.EnDivisa!.Base, rectificativa.BaseImponible).Should().Be(("USD", 1.2m, 24m, 20m));
    }

    // ------------------------------------------------------------------------- Precios

    [Fact]
    public async Task Una_tarifa_en_dolares_da_su_precio_exacto_y_los_cargos_de_siempre_se_convierten()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await LeerAsync<object>(await PonerCambioAsync(c, "USD", 1.1m));
        var (cliente, naranja, limon) = (await ClienteAsync(c), await ArticuloAsync(c), await ArticuloAsync(c, 0.37m, "Limón"));
        var tarifa = await CrearAsync(c, "/tarifas", new { Nombre = "Export", Divisa = "USD", EsDefecto = true });
        (await c.PutAsJsonAsync($"/tarifas/{tarifa}/precios", new { ProductoId = naranja, Precio = 2.3457m })).IsSuccessStatusCode.Should().BeTrue();

        async Task<decimal> PrecioAsync(Guid articulo, string? divisa, decimal? cambio = null) => (await LeerAsync<List<PrecioDto>>(await c.PostAsJsonAsync("/precios-venta", new
        {
            ClienteId = cliente, Lineas = new[] { new { ProductoId = articulo, Cantidad = 1m } }, Divisa = divisa, Cambio = cambio,
        }))).Single().Precio;
        (await PrecioAsync(naranja, "USD")).Should().Be(2.3457m);
        (await PrecioAsync(naranja, "USD", 1.2m)).Should().Be(2.3457m, "la tarifa ya está en dólares");
        (await PrecioAsync(limon, "USD")).Should().Be(0.407m);
        (await PrecioAsync(limon, "USD", 1.2m)).Should().Be(0.444m);

        await CrearAsync(c, "/parametros/cargos-defecto", new { Concepto = "Portes", Valor = 10m, CodigoIva = "IVA21" });
        (await c.GetFromJsonAsync<List<CargoDto>>($"/ventas/cargos/cliente/{cliente}?divisa=USD"))!.Single().Valor.Should().Be(11m);
        (await c.GetFromJsonAsync<List<CargoDto>>($"/ventas/cargos/cliente/{cliente}"))!.Single().Valor.Should().Be(10m);
        var pedido = await PedidoAsync(c, cliente, naranja);
        pedido.Lineas[0].PrecioUnitario.Should().Be(2.3457m);
    }

    // ------------------------------------------------------------------------- Contabilidad, ficha y portal

    [Fact]
    public async Task Los_asientos_van_en_euros_y_la_factura_salda_lo_reconocido_con_el_albaran_a_otro_cambio()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await LeerAsync<object>(await c.PutAsJsonAsync("/contabilidad/modo", new { Modo = "Completo" }));
        await c.PutAsJsonAsync("/contabilidad/contabilizacion-automatica", new { Automatica = true });
        await LeerAsync<object>(await c.PutAsJsonAsync("/contabilidad/contabilizar-albaranes", new { Contabilizar = true }));
        await LeerAsync<object>(await PonerCambioAsync(c, "USD", 1.1m));
        var cliente = await ClienteAsync(c);

        var pedido = await DocumentoAsync(c, "pedidos-venta", await CrearAsync(c, "/pedidos-venta", new { ClienteId = cliente, Lineas = new[] { LineaLibre(110m, 10m) }, Confirmar = true }));
        var albaran = await AlbaranAsync(c, cliente, [De(pedido, 10m)]);
        await LeerAsync<object>(await PonerCambioAsync(c, "USD", 1.25m));
        var factura = await FacturarAsync(c, albaran.Id);
        (factura.EnDivisa!.Base, factura.BaseImponible, factura.Total).Should().Be((1100m, 880m, 1064.8m));

        var diario = (await c.GetFromJsonAsync<List<AsientoDto>>($"/contabilidad/diario?ejercicio={Ayudas.Hoy.Year}"))!;
        diario.Should().HaveCount(2).And.OnlyContain(a => a.Apuntes.Sum(x => x.Debe) == a.Apuntes.Sum(x => x.Haber));
        decimal Saldo(Func<ApunteDto, bool> cual) => diario.SelectMany(a => a.Apuntes).Where(cual).Sum(x => x.Debe - x.Haber);
        Saldo(x => x.CuentaCodigo == "4309").Should().Be(0m, "lo que se reconoció al entregar queda saldado");
        Saldo(x => x.CuentaCodigo == "430").Should().Be(1064.8m);
        Saldo(x => x.CuentaCodigo == "477").Should().Be(-184.8m);
        Saldo(x => x.CuentaCodigo.StartsWith('7')).Should().Be(-880m, "se ha vendido por lo que dice la factura");
    }

    [Fact]
    public async Task La_moneda_se_elige_en_la_ficha_y_es_la_del_que_paga()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await LeerAsync<object>(await PonerCambioAsync(c, "USD", 1.1m));
        var central = await ClienteAsync(c, " usd ");
        (await c.GetFromJsonAsync<ClienteDto>($"/clientes/{central}"))!.Divisa.Should().Be("USD");
        (await ProblemaAsync(await c.PutAsJsonAsync($"/clientes/{central}", new { Divisa = "JPY" }), HttpStatusCode.BadRequest, "cliente.divisa")).Should().Contain("sin céntimos");
        await ProblemaAsync(await c.PutAsJsonAsync($"/clientes/{central}", new { Divisa = "ZZZ" }), HttpStatusCode.BadRequest, "cliente.divisa");
        (await LeerAsync<ClienteDto>(await c.PutAsJsonAsync($"/clientes/{central}", new { Telefono = "961234567" }))).Divisa.Should().Be("USD");

        // La tienda no dice nada: se le factura a la central, que paga en dólares.
        var tienda = await ClienteAsync(c, null, "Tienda Ruzafa SL", central);
        (await c.GetFromJsonAsync<EmpezarDto>($"/pedidos-venta/nuevo?clienteId={tienda}"))!.Propuesta.Divisa.Should().Be("USD");
        (await PedidoAsync(c, tienda, await ArticuloAsync(c))).Divisa.Should().Be("USD");
        (await LeerAsync<ClienteDto>(await c.PutAsJsonAsync($"/clientes/{central}", new { Divisa = "EUR" }))).Divisa.Should().BeNull();

        var csv = $"nombre;nif;pais;moneda\nExport Uno SL;{Ayudas.GenerarNif()};ES;USD\nExport Dos SL;{Ayudas.GenerarNif()};ES;EUR\nExport Tres SL;{Ayudas.GenerarNif()};ES;pesetas";
        var importado = await LeerAsync<ImportacionDto>(await c.PostAsJsonAsync("/clientes/importar", new { Contenido = csv, Previsualizar = false }));
        importado.Importadas.Should().Be(2);
        importado.Errores.Should().ContainSingle(e => e.Mensaje.Contains("No hay ninguna moneda con el código «pesetas»"));
        (await c.GetFromJsonAsync<List<ClienteDto>>("/clientes"))!.Where(x => x.Nombre.StartsWith("Export")).Select(x => (x.Nombre, x.Divisa)).Should().BeEquivalentTo(new[] { ("Export Uno SL", "USD"), ("Export Dos SL", null) });
    }

    [Fact]
    public async Task En_el_portal_ve_y_pide_en_su_moneda()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (cliente, naranja) = (await ClienteAsync(c), await ArticuloAsync(c));
        var acceso = await LeerAsync<AccesoDto>(await c.PostAsJsonAsync($"/clientes/{cliente}/portal/acceso", new { DiasValidez = 30 }));
        using var portal = _fabrica.CreateClient();
        portal.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", acceso.Token);

        // Sin cambio todavía, en euros: es mejor que no poder pedir.
        (await portal.GetFromJsonAsync<List<ArticuloPortalDto>>("/portal/catalogo"))!.Single().Should().Be(new ArticuloPortalDto(naranja, 2m, "EUR"));
        await LeerAsync<object>(await PonerCambioAsync(c, "USD", 1.1m));
        (await portal.GetFromJsonAsync<List<ArticuloPortalDto>>("/portal/catalogo"))!.Single().Should().Be(new ArticuloPortalDto(naranja, 2.2m, "USD"));
        (await LeerAsync<PedidoPortalDto>(await portal.PostAsJsonAsync("/portal/pedidos", new { Lineas = Unidades(naranja, 10m) }))).Should().Match<PedidoPortalDto>(p => p.Total == 22m && p.Divisa == "USD");

        await FacturarAsync(c, (await AlbaranAsync(c, cliente, Unidades(naranja, 10m))).Id);
        (await portal.GetFromJsonAsync<ResumenPortalDto>("/portal/resumen"))!.Facturas.Single().Should().Be(new FacturaPortalDto(24.2m, "USD", 26.62m));
    }
}
