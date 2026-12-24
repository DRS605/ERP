using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Xml.Linq;
using FluentAssertions;
using UglyToad.PdfPig;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Cambiar tickets por una factura completa: que no cuente dos veces, que se cobre en ellos, y qué pasa al corregir y al anular.</summary>
public sealed class CanjeDeTicketsEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public CanjeDeTicketsEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private static async Task<JsonElement> LeerAsync(HttpClient c, string ruta) => await c.GetFromJsonAsync<JsonElement>(ruta);

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage resp)
    {
        resp.IsSuccessStatusCode.Should().BeTrue("{0}", await resp.Content.ReadAsStringAsync());
        return resp.StatusCode == HttpStatusCode.NoContent ? default : await resp.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<JsonElement> CrearAsync(HttpClient c, string ruta, object cuerpo) => await JsonAsync(await c.PostAsJsonAsync(ruta, cuerpo));

    private static async Task<string> RechazoAsync(HttpClient c, string ruta, object cuerpo, HttpStatusCode estado = HttpStatusCode.Conflict)
    {
        var resp = await c.PostAsJsonAsync(ruta, cuerpo);
        resp.StatusCode.Should().Be(estado, await resp.Content.ReadAsStringAsync());
        return (await resp.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("codigo").GetString()!;
    }

    private static List<string> Avisos(HttpResponseMessage resp) =>
        resp.Headers.TryGetValues("X-Avisos", out var suyos) ? JsonSerializer.Deserialize<List<string>>(Uri.UnescapeDataString(suyos.Single()))! : [];

    private static Guid Id(JsonElement e, string nombre = "id") => e.GetProperty(nombre).GetGuid();

    private static decimal N(JsonElement e, string nombre) => e.GetProperty(nombre).GetDecimal();

    private static string? T(JsonElement e, string nombre) => e.GetProperty(nombre).GetString();

    private static JsonElement[] L(JsonElement e, string? nombre = null) => (nombre is null ? e : e.GetProperty(nombre)).EnumerateArray().ToArray();

    private static async Task<Guid> ClienteAsync(HttpClient c, string nombre = "Bar La Plaza SL", string? nif = "B12345674") => Id(await CrearAsync(c, "/clientes",
        new { Nombre = nombre, NifFiscal = nif, Calle = "Mayor 1", CodigoPostal = "30001", Poblacion = "Murcia", Provincia = "Murcia" }));

    /// <summary>Un ticket cobrado en efectivo, salvo que se diga cuánto se paga.</summary>
    private static Task<JsonElement> VenderAsync(HttpClient c, decimal precio, Guid? cliente = null, decimal? pagado = null, string iva = "IVA21", DateOnly? fecha = null) => CrearAsync(c, "/tickets", new
    {
        ClienteId = cliente, FechaEmision = fecha,
        Lineas = new[] { new { Descripcion = $"Encargo de {precio:0}", Cantidad = 2m, PrecioConIva = precio / 2m, CodigoIva = iva } },
        Cobros = pagado == 0m ? [] : new[] { new { Metodo = "Efectivo", Importe = pagado ?? precio } },
    });

    private static object Canje(Guid? cliente, params JsonElement[] tickets) => new { ClienteId = cliente, TicketIds = tickets.Select(t => Id(t)) };

    private static Task<JsonElement> CambiarAsync(HttpClient c, Guid? cliente, params JsonElement[] tickets) => CrearAsync(c, "/tickets/canje", Canje(cliente, tickets));

    /// <summary>Quita unidades de la única línea de cada ticket.</summary>
    private static async Task<HttpResponseMessage> CorregirAsync(HttpClient c, decimal quedan, params JsonElement[] tickets)
    {
        var propuesta = await LeerAsync(c, $"/facturas/rectificar/propuesta?{string.Join('&', tickets.Select(t => $"ids={Id(t)}"))}");
        return await c.PostAsJsonAsync("/facturas/rectificar", new
        {
            FacturaIds = tickets.Select(t => Id(t)), Causa = "DevolucionMercancia", Metodo = "Diferencias",
            Lineas = L(propuesta, "facturas").Select(f => new { LineaId = Id(L(f, "lineas").Single()), Cantidad = quedan }),
        });
    }

    private static Task<JsonElement> FacturaAsync(HttpClient c, JsonElement f, string nombre = "id") => LeerAsync(c, $"/facturas/{Id(f, nombre)}");

    [Fact]
    public async Task Un_ticket_pagado_se_cambia_por_una_factura_que_no_cuenta_otra_vez()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await JsonAsync(await c.PutAsJsonAsync("/empresas/actual/modalidad-facturacion", new { ModalidadFacturacion = "Verifactu" }));
        var cliente = await ClienteAsync(c);
        var ticket = await VenderAsync(c, 121m);
        var trimestre = $"anio={Ayudas.Hoy.Year}&trimestre={((Ayudas.Hoy.Month - 1) / 3) + 1}";
        var antes = await c.GetStringAsync($"/informes/resumen-trimestral?{trimestre}");

        T(L(await LeerAsync(c, "/tickets/canjeables"), "tickets").Single(), "numero").Should().Be(T(ticket, "numeroCompleto"));
        var prevista = await CrearAsync(c, "/tickets/canje/prever", Canje(cliente, ticket));
        (T(prevista, "serie"), T(prevista, "nif"), N(prevista.GetProperty("importes"), "total"), N(prevista, "pendiente")).Should().Be(("FA", "B12345674", 121m, 0m));
        L(await LeerAsync(c, "/tickets/canjeables"), "tickets").Should().HaveCount(1, "prever no cambia nada");

        var factura = await CambiarAsync(c, cliente, ticket);
        (T(factura, "tipo"), T(factura, "codigoTipo"), N(factura, "total"), T(factura, "clienteNombre"), T(factura, "numeroCompleto")).Should()
            .Be(("Ordinaria", "F3", 121m, "Bar La Plaza SL", $"FA{Ayudas.Hoy.Year}/000001"));
        T(L(factura, "canjeados").Single(), "numero").Should().Be(T(ticket, "numeroCompleto"));
        T(await FacturaAsync(c, ticket), "canjeadaEnNumero").Should().Be(T(factura, "numeroCompleto"));
        L(await LeerAsync(c, "/tickets/canjeables"), "tickets").Should().BeEmpty();

        // El dinero sigue en el ticket, y en la factura se ve cómo va.
        var cobro = await LeerAsync(c, $"/facturas/{Id(factura)}/cobro");
        (N(cobro, "cobrado"), N(cobro, "pendiente"), T(cobro, "situacion")).Should().Be((121m, 0m, "EnTickets"));
        T(L(cobro, "tickets").Single(), "numero").Should().Be(T(ticket, "numeroCompleto"));
        (await RechazoAsync(c, "/cobros", new { FacturaId = Id(factura), Importe = 10m, Metodo = "Efectivo" })).Should().Be("factura.de_canje");

        // Ni en la declaración, ni en las ventas, ni en lo que falta por cobrar suma dos veces.
        (await c.GetStringAsync($"/informes/resumen-trimestral?{trimestre}")).Should().Be(antes);
        L(await LeerAsync(c, "/facturas")).Should().ContainSingle("la lista de ventas es la de lo vendido");
        var lista = L(await LeerAsync(c, "/facturas/lista"), "facturas");
        lista.Select(f => (T(f, "numeroCompleto"), T(f, "situacion"))).Should().BeEquivalentTo([(T(ticket, "numeroCompleto"), "Cobrada"), (T(factura, "numeroCompleto"), "EnTickets")]);
        L(await LeerAsync(c, $"/facturas/lista?texto={Uri.EscapeDataString(T(ticket, "numeroCompleto")!)}"), "facturas").Should().HaveCount(2, "por el número de uno se encuentran los dos");
        var libro = L(await LeerAsync(c, $"/informes/libro-iva?tipo=Repercutido&desde={Ayudas.Hoy:yyyy-MM}-01&hasta={Ayudas.Hoy:yyyy-MM-dd}"), "asientos");
        libro.Select(a => (T(a, "tipoDocumento"), N(a, "base"), N(a, "cuota"))).Should().BeEquivalentTo([("F2", 100m, 21m), ("F3", 0m, 0m)]);

        var xml = XDocument.Parse(await c.GetStringAsync($"/facturas/{Id(factura)}/verifactu.xml"));
        string[] Valores(string nombre) => xml.Descendants().Where(e => e.Name.LocalName == nombre).Select(e => e.Value).ToArray();
        Valores("TipoFactura").First().Should().Be("F3");
        xml.Descendants().Single(e => e.Name.LocalName == "IDFacturaSustituida").Elements().Select(e => e.Value).Should().Contain(T(ticket, "numeroCompleto")).And.Contain($"{Ayudas.Hoy:dd-MM-yyyy}");

        using var a4 = PdfDocument.Open(await c.GetByteArrayAsync($"/facturas/{Id(factura)}/pdf"));
        a4.GetPages().First().Text.Should().Contain("sustitución de la factura simplificada").And.Contain(T(ticket, "numeroCompleto")).And.Contain("B12345674");
        using var rollo = PdfDocument.Open(await c.GetByteArrayAsync($"/facturas/{Id(factura)}/pdf?rollo=true"));
        rollo.GetPage(1).Width.Should().BeApproximately(204, 25);
        (await c.GetStringAsync($"/facturas/{Id(factura)}/facturae.xml")).Should().Contain("sustitución de las facturas simplificadas");
    }

    [Fact]
    public async Task Varios_tickets_van_en_una_factura_y_lo_que_se_debe_lo_debe_quien_lo_debia()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var bar = await ClienteAsync(c);
        var otro = await ClienteAsync(c, "Hotel Mar SA", "A28123453");
        var sinNif = await ClienteAsync(c, "Pepe", null);
        var (uno, dos, tres) = (await VenderAsync(c, 60.5m), await VenderAsync(c, 110m, iva: "IVA10"), await VenderAsync(c, 24.2m, bar, pagado: 4.2m));
        var directa = await CrearAsync(c, "/facturas", new { ClienteId = bar, Lineas = new[] { new { Descripcion = "Obra", Cantidad = 1m, PrecioUnitario = 50m, CodigoIva = "IVA21" } } });

        (await RechazoAsync(c, "/tickets/canje", new { ClienteId = bar }, HttpStatusCode.BadRequest)).Should().Be("canje.sin_tickets");
        (await RechazoAsync(c, "/tickets/canje", Canje(null, uno), HttpStatusCode.BadRequest)).Should().Be("canje.sin_cliente");
        (await RechazoAsync(c, "/tickets/canje", Canje(sinNif, uno), HttpStatusCode.BadRequest)).Should().Be("canje.sin_nif");
        (await RechazoAsync(c, "/tickets/canje", Canje(bar, directa), HttpStatusCode.BadRequest)).Should().Be("canje.no_es_ticket");
        (await RechazoAsync(c, "/tickets/canje", Canje(otro, uno, tres))).Should().Be("canje.debe_otro", "faltan 20 € que debe el bar");

        var factura = await CambiarAsync(c, bar, uno, dos, tres);
        (T(factura, "numeroCompleto"), N(factura, "total"), L(factura, "lineas").Length).Should().Be(($"FA{Ayudas.Hoy.Year}/000002", 194.7m, 3), "los intentos no gastan números");
        L(factura, "lineas").Select(l => T(l.GetProperty("ticket"), "numero")).Should().Equal(T(uno, "numeroCompleto"), T(dos, "numeroCompleto"), T(tres, "numeroCompleto"));
        N(await LeerAsync(c, $"/facturas/{Id(factura)}/cobro"), "pendiente").Should().Be(20m);
        (await RechazoAsync(c, "/tickets/canje", Canje(bar, uno))).Should().Be("canje.ya_canjeado");

        // Se paga en su ticket.
        await CrearAsync(c, "/cobros", new { FacturaId = Id(tres), Importe = 20m, Metodo = "Tarjeta" });
        var cobro = await LeerAsync(c, $"/facturas/{Id(factura)}/cobro");
        (N(cobro, "cobrado"), N(cobro, "pendiente")).Should().Be((194.7m, 0m));

        // La venta es de quien tiene la factura: los dos que se vendieron sin nombre cuentan con el bar.
        var ventas = await LeerAsync(c, $"/informes/ventas-cliente?desde={Ayudas.Hoy:yyyy-MM-dd}&hasta={Ayudas.Hoy:yyyy-MM-dd}");
        L(ventas, "clientes").Select(v => (T(v, "cliente"), N(v, "total"))).Should().Equal(("Bar La Plaza SL", 255.2m));

        // Pagado del todo, sí se puede poner a nombre de otro, y se avisa.
        var suyo = await VenderAsync(c, 12.1m, bar);
        var resp = await c.PostAsJsonAsync("/tickets/canje", Canje(otro, suyo));
        T(await JsonAsync(resp), "clienteNombre").Should().Be("Hotel Mar SA");
        Avisos(resp).Should().ContainSingle(a => a.Contains("Bar La Plaza SL", StringComparison.Ordinal) && a.Contains("Hotel Mar SA", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Lo_que_se_corrige_del_ticket_se_le_dice_al_cliente_en_otra_factura()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var bar = await ClienteAsync(c);
        var (ticket, suelto) = (await VenderAsync(c, 121m, bar), await VenderAsync(c, 60.5m, bar));
        var factura = await CambiarAsync(c, bar, ticket);
        (await RechazoAsync(c, $"/facturas/{Id(factura)}/rectificar", new { Motivo = "Mal", Lineas = new[] { new { Descripcion = "Otra cosa", Cantidad = 1m, PrecioUnitario = 5m, CodigoIva = "IVA21" } } })).Should()
            .Be("rectificativa.de_canje");

        var juntos = await c.GetAsync($"/facturas/rectificar/propuesta?ids={Id(ticket)}&ids={Id(suelto)}");
        ((int)juntos.StatusCode, (await juntos.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("codigo").GetString()).Should().Be((400, "rectificativa.canje_mezclado"));

        var resp = await CorregirAsync(c, 1m, ticket);
        var abono = await JsonAsync(resp);
        (T(abono, "codigoTipo"), N(abono, "total")).Should().Be(("R5", -60.5m));
        var segunda = await FacturaAsync(c, abono, "canjeadaEnId");
        (T(segunda, "codigoTipo"), N(segunda, "total"), T(segunda, "clienteNombre"), T(L(segunda, "canjeados").Single(), "numero")).Should()
            .Be(("F3", -60.5m, "Bar La Plaza SL", T(abono, "numeroCompleto")));
        Avisos(resp).Should().Contain(a => a.Contains(T(segunda, "numeroCompleto")!, StringComparison.Ordinal));

        // Lo que se corrige antes de cambiarlo va en la misma factura, aunque no se diga.
        await JsonAsync(await CorregirAsync(c, 1m, suelto));
        var canjeable = L(await LeerAsync(c, "/tickets/canjeables"), "tickets").Single();
        (N(canjeable, "total"), N(canjeable, "corregido")).Should().Be((60.5m, -30.25m));
        var conAbono = await CambiarAsync(c, bar, suelto);
        (N(conAbono, "total"), L(conAbono, "canjeados").Length).Should().Be((30.25m, 2));

        L(await LeerAsync(c, $"/tickets/canjeables?clienteId={bar}"), "tickets").Should().BeEmpty();

        // Se anula de la última a la primera, y los tickets vuelven a poder cambiarse.
        async Task<HttpResponseMessage> AnularAsync(JsonElement f) => await c.PostAsJsonAsync($"/facturas/{Id(f)}/anular", new { Motivo = "A nombre de otro" });
        (await RechazoAsync(c, $"/facturas/{Id(ticket)}/anular", new { Motivo = "Error" })).Should().Be("factura.canjeada");
        (await RechazoAsync(c, $"/facturas/{Id(factura)}/anular", new { Motivo = "Error" })).Should().Be("factura.con_otra_despues");
        await JsonAsync(await AnularAsync(segunda));
        var porCompletar = L(await LeerAsync(c, "/tickets/canjeables"), "tickets").Single();
        (Id(porCompletar), L(porCompletar, "corrige").Single().GetString()).Should().Be((Id(abono), T(ticket, "numeroCompleto")));

        // Es de quien tiene la factura, y los que no dicen de quién son no son de nadie.
        await VenderAsync(c, 12.1m);
        Id(L(await LeerAsync(c, $"/tickets/canjeables?clienteId={bar}"), "tickets").Single()).Should().Be(Id(abono));
        L(await LeerAsync(c, "/tickets/canjeables"), "tickets").Should().HaveCount(2);
        T(await CambiarAsync(c, null, abono), "clienteNombre").Should().Be("Bar La Plaza SL", "sin decirlo, va con los datos de la primera");
        T(await JsonAsync(await AnularAsync(conAbono)), "estado").Should().Be("Anulada");
        var hotel = await ClienteAsync(c, "Hotel Mar SA", "A28123453");
        (N(await CambiarAsync(c, hotel, suelto), "total"), N(await LeerAsync(c, $"/facturas/{Id(suelto)}/saldo"), "liquidado")).Should().Be((30.25m, 60.5m), "los cobros no se tocan");
    }

    [Fact]
    public async Task En_el_SII_dice_que_tickets_agrupa_y_son_todos_del_mismo_mes()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await JsonAsync(await c.PutAsJsonAsync("/empresas/actual/modalidad-facturacion", new { ModalidadFacturacion = "Sii" }));
        var bar = await ClienteAsync(c);
        var mesPasado = new DateOnly(Ayudas.Hoy.Year, Ayudas.Hoy.Month, 1).AddDays(-3);
        var (viejo, tambien) = (await VenderAsync(c, 121m, fecha: mesPasado), await VenderAsync(c, 60.5m, fecha: mesPasado));
        var nuevo = await VenderAsync(c, 24.2m);
        (await RechazoAsync(c, "/tickets/canje", Canje(bar, viejo, nuevo), HttpStatusCode.BadRequest)).Should().Be("canje.varios_meses");

        var factura = await CambiarAsync(c, bar, viejo, tambien);
        var sii = XDocument.Parse(await c.GetStringAsync($"/informes/sii?tipo=Emitidas&ejercicio={mesPasado.Year}&periodo={mesPasado.Month}"));
        var suya = sii.Descendants().Single(e => e.Name.LocalName == "TipoFactura" && e.Value == "F3").Parent!;
        suya.Descendants().Where(e => e.Name.LocalName == "IDFacturaAgrupada").Select(e => e.Elements().First().Value).Should().Equal(T(viejo, "numeroCompleto"), T(tambien, "numeroCompleto"));
        sii.Descendants().Where(e => e.Name.LocalName == "NumSerieFacturaEmisor" && e.Value == T(factura, "numeroCompleto")).Should().ContainSingle();
    }

    [Fact]
    public async Task Dos_que_lo_cambian_a_la_vez_hacen_una_sola_factura()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var bar = await ClienteAsync(c);
        for (var vez = 0; vez < 3; vez++)
        {
            var ticket = await VenderAsync(c, 12.1m);
            var respuestas = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => c.PostAsJsonAsync("/tickets/canje", Canje(bar, ticket))));
            respuestas.Select(r => r.StatusCode).Should().BeEquivalentTo([HttpStatusCode.Created, HttpStatusCode.Conflict, HttpStatusCode.Conflict]);
        }

        L(await LeerAsync(c, "/facturas/lista?tipo=Ordinaria"), "facturas").Select(f => T(f, "numeroCompleto")).Should()
            .BeEquivalentTo(Enumerable.Range(1, 3).Select(n => $"FA{Ayudas.Hoy.Year}/{n:000000}"), "sin huecos");
    }
}
