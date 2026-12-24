using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using UglyToad.PdfPig;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Lo que devuelven los clientes: de un albarán, de una factura o de un ticket, su entrada en el almacén y cómo se les abona.</summary>
public sealed class DevolucionesVentaEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public DevolucionesVentaEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private static async Task<JsonElement> LeerAsync(HttpClient c, string ruta) => await c.GetFromJsonAsync<JsonElement>(ruta);

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage resp)
    {
        resp.IsSuccessStatusCode.Should().BeTrue("{0}", await resp.Content.ReadAsStringAsync());
        return resp.StatusCode == HttpStatusCode.NoContent ? default : await resp.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<JsonElement> CrearAsync(HttpClient c, string ruta, object cuerpo) => await JsonAsync(await c.PostAsJsonAsync(ruta, cuerpo));

    private static async Task<string> RechazoAsync(HttpResponseMessage resp, HttpStatusCode? estado = null)
    {
        resp.IsSuccessStatusCode.Should().BeFalse();
        if (estado is { } esperado)
        {
            resp.StatusCode.Should().Be(esperado, await resp.Content.ReadAsStringAsync());
        }

        return (await resp.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("codigo").GetString()!;
    }

    private static async Task<string> RechazoAsync(HttpClient c, string ruta, object cuerpo, HttpStatusCode? estado = null) => await RechazoAsync(await c.PostAsJsonAsync(ruta, cuerpo), estado);

    private static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();

    private static Guid Id(JsonElement e, string nombre) => e.GetProperty(nombre).GetGuid();

    private static decimal N(JsonElement e, string nombre) => e.GetProperty(nombre).GetDecimal();

    private static string? T(JsonElement e, string nombre) => e.GetProperty(nombre).GetString();

    private static JsonElement[] L(JsonElement e, string nombre) => e.GetProperty(nombre).EnumerateArray().ToArray();

    private static async Task<Guid> ClienteAsync(HttpClient c, string nombre = "Bar La Plaza SL", object? datos = null) =>
        Id(await CrearAsync(c, "/clientes", datos ?? new { Nombre = nombre, NifFiscal = Ayudas.GenerarNif(), Calle = "Mayor 1", CodigoPostal = "30001", Poblacion = "Murcia", Provincia = "Murcia" }));

    private static async Task<Guid> ArticuloAsync(HttpClient c, string nombre, decimal precio, decimal stock = 100m) =>
        Id(await CrearAsync(c, "/productos", new { Nombre = nombre, PrecioUnitario = precio, PrecioCompra = 4m, Tipo = "Bien", CodigoIva = "IVA21", ControlarStock = true, StockInicial = stock }));

    private static object Linea(Guid articulo, decimal cantidad, decimal? precio = null) => new { ProductoId = articulo, Cantidad = cantidad, PrecioUnitario = precio };

    private static async Task<JsonElement> AlbaranAsync(HttpClient c, Guid cliente, params object[] lineas) => await CrearAsync(c, "/albaranes-venta", new { ClienteId = cliente, Lineas = lineas });

    private static async Task<JsonElement> AlbaranAsync(HttpClient c, Guid id) => await LeerAsync(c, $"/albaranes-venta/{id}");

    private static async Task<JsonElement> FacturarAsync(HttpClient c, JsonElement albaran, decimal? cantidad = null) => await CrearAsync(c, "/albaranes-venta/facturar", new
    {
        AlbaranIds = new[] { Id(albaran) },
        Lineas = cantidad is { } parte ? new[] { new { LineaAlbaranId = Id(L(albaran, "lineas")[0]), Cantidad = parte } } : null,
    });

    private static async Task<decimal> StockAsync(HttpClient c, Guid articulo) => N(await LeerAsync(c, $"/productos/{articulo}"), "stock");

    private static async Task<decimal> PendienteAsync(HttpClient c, Guid factura) => N(await LeerAsync(c, $"/facturas/{factura}/saldo"), "pendiente");

    private static async Task<Guid> MotivoAsync(HttpClient c, string codigo) => Id((await LeerAsync(c, "/motivos-incidencia")).EnumerateArray().Single(m => T(m, "codigo") == codigo));

    /// <summary>Lo que se devuelve de una línea de un albarán.</summary>
    private static object Vuelve(JsonElement albaran, decimal cantidad, int linea = 0, string? lote = null, string? destino = null, Guid? facturaId = null) =>
        new { Cantidad = cantidad, AlbaranId = Id(albaran), LineaAlbaranId = Id(L(albaran, "lineas")[linea]), Lote = lote, Destino = destino, FacturaId = facturaId };

    /// <summary>Lo que se devuelve de una línea de una factura o de un ticket.</summary>
    private static object VuelveDeFactura(JsonElement factura, decimal cantidad, int linea = 0) => new { Cantidad = cantidad, FacturaId = Id(factura), LineaFacturaId = Id(L(factura, "lineas")[linea]) };

    private static async Task<JsonElement> DevolverAsync(HttpClient c, object[] lineas, string motivo = "NOQUIERE", bool recibida = true) =>
        await CrearAsync(c, "/devoluciones-venta", new { MotivoId = await MotivoAsync(c, motivo), Lineas = lineas, Recibida = recibida });

    private static async Task<JsonElement> AbonarAsync(HttpClient c, JsonElement devolucion, object? datos = null) => await CrearAsync(c, $"/devoluciones-venta/{Id(devolucion)}/abonar", datos ?? new { });

    /// <summary>Cuánto hay de un artículo en cada ubicación y de cada lote.</summary>
    private static async Task<List<(string? Ubicacion, string? Lote, decimal Cantidad)>> HuecosAsync(HttpClient c, Guid articulo) =>
        L(await LeerAsync(c, $"/inventario/disponibilidad/{articulo}"), "porAlmacen").SelectMany(a => L(a, "huecos")).Select(h => (T(h, "ubicacion"), T(h, "lote"), N(h, "cantidad"))).ToList();

    private static async Task<string> TextoAsync(HttpClient c, string ruta)
    {
        var resp = await c.GetAsync(new Uri(ruta, UriKind.Relative));
        resp.StatusCode.Should().Be(HttpStatusCode.OK, await resp.Content.ReadAsStringAsync());
        using var pdf = PdfDocument.Open(await resp.Content.ReadAsByteArrayAsync());
        return string.Concat(pdf.GetPages().Select(p => p.Text));
    }

    [Fact]
    public async Task Si_no_se_dice_el_lote_y_salio_de_uno_solo_consta_el_suyo()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var queso = await ArticuloAsync(c, "Queso", 10m, 0m);
        var almacen = Id(await CrearAsync(c, "/inventario/almacenes", new { Codigo = "Q", Nombre = "Cámara" }));
        foreach (var (lote, dias) in new[] { ("Q-1", 60), ("Q-2", 90) })
        {
            await CrearAsync(c, "/inventario/entrada", new { ProductoId = queso, AlmacenId = almacen, Cantidad = 6m, Lote = lote, Caducidad = Ayudas.Hoy.AddDays(dias) });
        }

        // El primero sale entero del Q-1; el segundo, de lo que queda de los dos.
        var deUno = await CrearAsync(c, "/albaranes-venta", new { ClienteId = cliente, AlmacenId = almacen, Lineas = new[] { Linea(queso, 4m) } });
        var deDos = await CrearAsync(c, "/albaranes-venta", new { ClienteId = cliente, AlmacenId = almacen, Lineas = new[] { Linea(queso, 5m) } });
        var dv = await DevolverAsync(c, [Vuelve(deUno, 1m), Vuelve(deDos, 1m)]);
        L(dv, "lineas").Select(l => T(l, "lote")).Should().Equal("Q-1", null);
        (await TextoAsync(c, $"/devoluciones-venta/{Id(dv)}/pdf")).Should().Contain("Q-1");
        (await HuecosAsync(c, queso)).Where(h => h.Lote == "Q-1").Sum(h => h.Cantidad).Should().Be(1m);
    }

    [Fact]
    public async Task Lo_facturado_vuelve_al_almacen_con_su_lote_y_se_abona_con_una_rectificativa()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var queso = await ArticuloAsync(c, "Queso", 10m, 0m);
        var almacen = Id(await CrearAsync(c, "/inventario/almacenes", new { Codigo = "Q", Nombre = "Cámara" }));
        foreach (var (lote, dias) in new[] { ("Q-1", 60), ("Q-2", 90) })
        {
            await CrearAsync(c, "/inventario/entrada", new { ProductoId = queso, AlmacenId = almacen, Cantidad = 6m, Lote = lote, Caducidad = Ayudas.Hoy.AddDays(dias) });
        }

        var albaran = await CrearAsync(c, "/albaranes-venta", new { ClienteId = cliente, AlmacenId = almacen, Lineas = new[] { Linea(queso, 10m) } });
        var factura = await FacturarAsync(c, albaran);
        (await StockAsync(c, queso)).Should().Be(2m);

        // Qué puede devolver, y con qué lotes salió.
        var puede = await LeerAsync(c, $"/devoluciones-venta/devolvible?albaranId={Id(albaran)}");
        T(puede, "clienteNombre").Should().Be("Bar La Plaza SL");
        var linea = L(puede, "lineas").Single();
        (T(linea, "numero"), N(linea, "entregada"), N(linea, "devuelta"), N(linea, "devolvible"), N(linea, "porFacturar"), N(linea, "precioUnitario")).Should()
            .Be((T(albaran, "numeroCompleto"), 10m, 0m, 10m, 0m, 10m));
        L(linea, "facturas").Select(f => f.GetString()).Should().Equal(T(factura, "numeroCompleto"));
        L((await LeerAsync(c, $"/devoluciones-venta/lotes?albaranId={Id(albaran)}")).EnumerateArray().Single(), "lotes").Select(l => (T(l, "lote"), N(l, "cantidad"))).Should().BeEquivalentTo([("Q-1", 6m), ("Q-2", 4m)]);

        var dv = await DevolverAsync(c, [Vuelve(albaran, 3m, lote: "Q-2")]);
        T(dv, "numeroCompleto").Should().Be($"DV{Ayudas.Hoy.Year}/00001");
        (T(dv, "estado"), T(dv, "motivoNombre"), N(dv, "base"), N(dv, "basePorAbonar"), T(dv, "clienteNombre")).Should().Be(("PorAbonar", "Desistimiento del cliente", 30m, 30m, "Bar La Plaza SL"));
        (await HuecosAsync(c, queso)).Where(h => h.Lote == "Q-2").Sum(h => h.Cantidad).Should().Be(5m);
        var trasDevolver = await AlbaranAsync(c, Id(albaran));
        (T(trasDevolver, "estado"), N(L(trasDevolver, "lineas")[0], "cantidadDevuelta")).Should().Be(("Facturado", 3m));
        L(trasDevolver, "devoluciones").Select(d => T(d, "numero")).Should().Equal(T(dv, "numeroCompleto"));

        // Lo que se le abonaría, y el abono: una rectificativa por diferencias que ya no mueve el almacén.
        var prevista = L(await CrearAsync(c, $"/devoluciones-venta/{Id(dv)}/abonar/prever", new { }), "rectificativas").Single();
        (L(prevista, "facturas").Single().GetString(), N(prevista.GetProperty("prevista").GetProperty("diferencia"), "total")).Should().Be((T(factura, "numeroCompleto"), -36.30m));
        var abonada = await AbonarAsync(c, dv);
        abonada.GetProperty("error").ValueKind.Should().Be(JsonValueKind.Null);
        T(abonada.GetProperty("devolucion"), "estado").Should().Be("Abonada");
        var abono = L(abonada, "abonos").Single();
        N(abono, "total").Should().Be(-36.30m);
        var rect = await LeerAsync(c, $"/facturas/{Id(abono)}");
        (T(rect, "codigoTipo"), T(rect.GetProperty("rectificacion"), "causa"), T(rect.GetProperty("rectificacion"), "metodo"), T(rect, "devolucionVentaNumero"), Id(rect, "devolucionVentaId")).Should()
            .Be(("R1", "DevolucionMercancia", "Diferencias", T(dv, "numeroCompleto"), Id(dv)));
        L(rect, "lineas").Select(l => (T(l, "descripcion"), N(l, "cantidad"), N(l, "precioUnitario"), N(l, "base"))).Should().Equal(("Queso", -3m, 10m, -30m));
        (await StockAsync(c, queso), await PendienteAsync(c, Id(factura)), await PendienteAsync(c, Id(rect))).Should().Be((5m, 84.70m, 0m));

        // Desde cualquiera de los documentos se ve por dónde ha pasado.
        foreach (var (tipo, id) in new[] { ("Albaran", Id(albaran)), ("Devolucion", Id(dv)), ("Factura", Id(factura)), ("Rectificativa", Id(rect)) })
        {
            var traza = (await LeerAsync(c, $"/ventas/traza?tipo={tipo}&id={id}")).EnumerateArray().ToList();
            traza.Select(d => T(d, "tipo")).Should().Equal("Albaran", "Factura", "Devolucion", "Rectificativa");
            L(traza[2], "origenes").Select(o => o.GetGuid()).Should().Equal(Id(albaran));
            L(traza[3], "origenes").Select(o => o.GetGuid()).Should().BeEquivalentTo([Id(factura), Id(dv)]);
            (T(traza[2], "estado"), N(traza[2], "base")).Should().Be(("Abonada", -30m));
        }

        // Ya abonada no se anula, y no se puede devolver más de lo que queda.
        (await RechazoAsync(c, $"/devoluciones-venta/{Id(dv)}/anular", new { Motivo = "Error" }, HttpStatusCode.Conflict)).Should().Be("devolucion.con_abono");
        (await RechazoAsync(c, $"/devoluciones-venta/{Id(dv)}/abonar", new { }, HttpStatusCode.Conflict)).Should().Be("devolucion.abonada");
        (await RechazoAsync(c, "/devoluciones-venta", new { MotivoId = await MotivoAsync(c, "NOQUIERE"), Lineas = new[] { Vuelve(albaran, 7.5m) } })).Should().Be("devolucion.excede");
        N(L(await LeerAsync(c, $"/devoluciones-venta/devolvible?clienteId={cliente}"), "lineas").Single(), "devolvible").Should().Be(7m);
    }

    [Fact]
    public async Task Lo_que_no_se_habia_facturado_se_descuenta_de_lo_que_falta_y_si_vuelve_todo_no_hay_factura()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var aceite = await ArticuloAsync(c, "Aceite", 10m);
        var albaran = await AlbaranAsync(c, cliente, Linea(aceite, 10m), Linea(aceite, 2m, 5m));

        var dv = await DevolverAsync(c, [Vuelve(albaran, 4m)], "ERROR");
        (T(dv, "estado"), N(dv, "base"), N(dv, "basePorAbonar"), N(L(dv, "lineas")[0], "cantidadDescontada"), N(L(dv, "lineas")[0], "porAbonar")).Should().Be(("Descontada", 40m, 0m, 4m, 0m));
        (await StockAsync(c, aceite)).Should().Be(92m);
        var lista = L(await LeerAsync(c, "/albaranes-venta?pendientes=true"), "albaranes").Single();
        (N(lista, "base"), N(lista, "basePendiente")).Should().Be((110m, 70m));
        (await RechazoAsync(c, $"/devoluciones-venta/{Id(dv)}/abonar", new { }, HttpStatusCode.Conflict)).Should().Be("devolucion.nada_que_abonar");

        // Se factura lo que se ha quedado.
        var factura = await FacturarAsync(c, albaran);
        L(factura, "lineas").Select(l => (N(l, "cantidad"), N(l, "base"))).Should().Equal((6m, 60m), (2m, 10m));
        T(await AlbaranAsync(c, Id(albaran)), "estado").Should().Be("Facturado");

        // Otro que vuelve entero.
        var otro = await AlbaranAsync(c, cliente, Linea(aceite, 3m));
        var entero = await DevolverAsync(c, [Vuelve(otro, 3m)], "RECHAZADO");
        (T(entero, "estado"), T(await AlbaranAsync(c, Id(otro)), "estado")).Should().Be(("Descontada", "Devuelto"));
        L(await LeerAsync(c, "/albaranes-venta?pendientes=true"), "albaranes").Should().BeEmpty();
        (await RechazoAsync(c, "/albaranes-venta/facturar", new { AlbaranIds = new[] { Id(otro) } })).Should().Be("albaranventa.devuelto");
        (await RechazoAsync(c, $"/albaranes-venta/{Id(otro)}/anular", new { Motivo = "Error" }, HttpStatusCode.Conflict)).Should().Be("albaranventa.con_devolucion");

        // Al final no lo devolvía: vuelve a salir y a quedar por facturar.
        var anulada = await CrearAsync(c, $"/devoluciones-venta/{Id(entero)}/anular", new { Motivo = "Se lo queda" });
        (T(anulada, "estado"), T(anulada, "motivoCierre")).Should().Be(("Anulada", "Se lo queda"));
        var vuelto = await AlbaranAsync(c, Id(otro));
        (T(vuelto, "estado"), L(vuelto, "devoluciones").Length, await StockAsync(c, aceite)).Should().Be(("PendienteFacturar", 0, 89m));
        N(await FacturarAsync(c, vuelto), "baseImponible").Should().Be(30m);
    }

    [Fact]
    public async Task De_un_albaran_facturado_en_parte_primero_se_descuenta_lo_pendiente_y_el_resto_se_abona()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var aceite = await ArticuloAsync(c, "Aceite", 10m);
        var albaran = await AlbaranAsync(c, cliente, Linea(aceite, 10m));
        var primera = await FacturarAsync(c, albaran, 4m);
        var segunda = await FacturarAsync(c, albaran, 3m);

        // Quedan 3 por facturar: de 5 que vuelven, 2 se abonan, de la última factura.
        var dv = await DevolverAsync(c, [Vuelve(albaran, 5m)]);
        (T(dv, "estado"), N(L(dv, "lineas")[0], "cantidadDescontada"), N(L(dv, "lineas")[0], "porAbonar"), N(dv, "basePorAbonar")).Should().Be(("PorAbonar", 3m, 2m, 20m));
        T(await AlbaranAsync(c, Id(albaran)), "estado").Should().Be("Facturado");
        await AbonarAsync(c, dv);
        (await PendienteAsync(c, Id(primera)), await PendienteAsync(c, Id(segunda))).Should().Be((48.40m, 12.10m));

        // Si se dice de qué factura, de esa.
        var otra = await DevolverAsync(c, [Vuelve(albaran, 1m, facturaId: Id(primera))]);
        T(L(otra, "lineas")[0], "facturaNumero").Should().Be(T(primera, "numeroCompleto"));
        await AbonarAsync(c, otra);
        (await PendienteAsync(c, Id(primera)), await PendienteAsync(c, Id(segunda))).Should().Be((36.30m, 12.10m));

        // Lo de las dos facturas, con una sola rectificativa.
        var todo = await DevolverAsync(c, [Vuelve(albaran, 4m)]);
        var abonos = L(await AbonarAsync(c, todo), "abonos");
        abonos.Should().ContainSingle();
        L((await LeerAsync(c, $"/facturas/{Id(abonos[0])}")).GetProperty("rectificacion"), "facturas").Should().HaveCount(2);
        (await PendienteAsync(c, Id(primera)), await PendienteAsync(c, Id(segunda)), await StockAsync(c, aceite)).Should().Be((0m, 0m, 100m));
        (await RechazoAsync(c, "/devoluciones-venta", new { MotivoId = await MotivoAsync(c, "NOQUIERE"), Lineas = new[] { Vuelve(albaran, 1m) } })).Should().Be("devolucion.excede");
    }

    [Fact]
    public async Task Se_devuelve_de_una_factura_sin_albaran_y_de_un_ticket_sin_cliente()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var aceite = await ArticuloAsync(c, "Aceite", 10m);
        var factura = await CrearAsync(c, "/facturas", new { ClienteId = cliente, Lineas = new object[] { Linea(aceite, 8m), new { Cantidad = 1m, Descripcion = "Transporte", PrecioUnitario = 12m, CodigoIva = "IVA21" } } });

        // El transporte no es mercancía: no se devuelve.
        L(await LeerAsync(c, $"/devoluciones-venta/devolvible?facturaId={Id(factura)}"), "lineas").Select(l => (T(l, "descripcion"), N(l, "devolvible"), l.GetProperty("esTicket").GetBoolean())).Should().Equal(("Aceite", 8m, false));
        var motivo = await MotivoAsync(c, "NOQUIERE");
        (await RechazoAsync(c, "/devoluciones-venta", new { MotivoId = motivo, Lineas = new[] { VuelveDeFactura(factura, 1m, 1) } })).Should().Be("devolucion.sin_articulo");
        var dv = await DevolverAsync(c, [VuelveDeFactura(factura, 3m)]);
        (T(dv, "estado"), N(dv, "basePorAbonar"), await StockAsync(c, aceite)).Should().Be(("PorAbonar", 30m, 95m));
        L(dv, "facturas").Select(f => T(f, "numero")).Should().Equal(T(factura, "numeroCompleto"));

        // En partes: primero dos, y luego lo que falta.
        var linea = Id(L(dv, "lineas")[0]);
        (await RechazoAsync(c, $"/devoluciones-venta/{Id(dv)}/abonar", new { Lineas = new[] { new { LineaId = linea, Cantidad = 4m } } })).Should().Be("devolucion.abono_de_mas");
        var parte = await AbonarAsync(c, dv, new { Lineas = new[] { new { LineaId = linea, Cantidad = 2m } } });
        (T(parte.GetProperty("devolucion"), "estado"), N(parte.GetProperty("devolucion"), "basePorAbonar"), await PendienteAsync(c, Id(factura))).Should().Be(("PorAbonar", 10m, 87.12m));
        T((await AbonarAsync(c, dv)).GetProperty("devolucion"), "estado").Should().Be("Abonada");
        (await PendienteAsync(c, Id(factura)), await StockAsync(c, aceite)).Should().Be((75.02m, 95m));
        N(L(await LeerAsync(c, $"/devoluciones-venta/devolvible?facturaId={Id(factura)}"), "lineas").Single(), "devolvible").Should().Be(5m);

        // Un ticket de caja: el abono es también simplificado y no lleva cliente.
        var ticket = await CrearAsync(c, "/tickets", new { Lineas = new[] { Linea(aceite, 2m) } });
        var deTicket = await DevolverAsync(c, [VuelveDeFactura(ticket, 1m)], "DEFECTO");
        (deTicket.GetProperty("clienteId").ValueKind, T(deTicket, "estado"), N(deTicket, "base")).Should().Be((JsonValueKind.Null, "PorAbonar", 10m));
        var abono = L(await AbonarAsync(c, deTicket), "abonos").Single();
        (N(abono, "total"), T(await LeerAsync(c, $"/facturas/{Id(abono)}"), "codigoTipo")).Should().Be((-12.10m, "R5"));

        // De un cliente y de un ticket sin él, cada uno en la suya.
        (await RechazoAsync(c, "/devoluciones-venta", new { MotivoId = motivo, Lineas = new[] { VuelveDeFactura(factura, 1m), VuelveDeFactura(ticket, 1m) } })).Should().Be("devolucion.varios_clientes");
    }

    [Fact]
    public async Task Por_recibir_no_mueve_nada_se_puede_cambiar_y_al_llegar_entra()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var (aceite, vino) = (await ArticuloAsync(c, "Aceite", 10m), await ArticuloAsync(c, "Vino", 6m));
        var transportista = Id(await CrearAsync(c, "/transportistas", new { Nombre = "Transportes Sur SA" }));
        var albaran = await AlbaranAsync(c, cliente, Linea(aceite, 10m), Linea(vino, 5m));
        await FacturarAsync(c, albaran);

        var motivo = await MotivoAsync(c, "NOQUIERE");
        var dv = await DevolverAsync(c, [Vuelve(albaran, 4m)], recibida: false);
        (T(dv, "estado"), dv.GetProperty("fechaRecepcion").ValueKind, N(dv, "basePorAbonar"), await StockAsync(c, aceite)).Should().Be(("PorRecibir", JsonValueKind.Null, 0m, 90m));
        N(L(await AlbaranAsync(c, Id(albaran)), "lineas")[0], "cantidadDevuelta").Should().Be(0m);
        (await RechazoAsync(c, $"/devoluciones-venta/{Id(dv)}/abonar", new { }, HttpStatusCode.Conflict)).Should().Be("devolucion.sin_recibir");

        // Antes de que llegue se puede cambiar lo que trae.
        var cambiada = await JsonAsync(await c.PutAsJsonAsync($"/devoluciones-venta/{Id(dv)}", new
        {
            MotivoId = motivo, TransportistaId = transportista, Matricula = "1234 ABC", Bultos = 2, Referencia = "RMA-7", Observaciones = "Recoger por la tarde", NotasInternas = "Es buen cliente",
            Lineas = new[] { Vuelve(albaran, 3m), Vuelve(albaran, 5m, 1) },
        }));
        (T(cambiada, "numeroCompleto"), T(cambiada, "transportistaNombre"), T(cambiada, "matricula"), cambiada.GetProperty("bultos").GetInt32(), T(cambiada, "referencia"), N(cambiada, "base")).Should()
            .Be((T(dv, "numeroCompleto"), "Transportes Sur SA", "1234 ABC", 2, "RMA-7", 60m));

        // Mientras tanto se devuelve parte por otro lado: ya no cabe.
        var otra = await DevolverAsync(c, [Vuelve(albaran, 8m)]);
        (await RechazoAsync(c, $"/devoluciones-venta/{Id(dv)}/recibir", new { })).Should().Be("devolucion.excede");
        await CrearAsync(c, $"/devoluciones-venta/{Id(otra)}/anular", new { Motivo = "No era" });
        (await RechazoAsync(c, $"/devoluciones-venta/{Id(dv)}/recibir", new { Fecha = Ayudas.Hoy.AddDays(1) })).Should().Be("devolucion.fecha_futura");
        var recibida = await CrearAsync(c, $"/devoluciones-venta/{Id(dv)}/recibir", new { });
        (T(recibida, "estado"), T(recibida, "fechaRecepcion"), N(recibida, "basePorAbonar")).Should().Be(("PorAbonar", Ayudas.Hoy.ToString("yyyy-MM-dd"), 60m));
        (await StockAsync(c, aceite), await StockAsync(c, vino)).Should().Be((93m, 100m));

        // Una vez dentro, las líneas no se tocan; los datos, sí.
        (await RechazoAsync(await c.PutAsJsonAsync($"/devoluciones-venta/{Id(dv)}", new { MotivoId = motivo, Lineas = new[] { Vuelve(albaran, 1m) } }), HttpStatusCode.Conflict)).Should().Be("devolucion.ya_recibida");
        T(await JsonAsync(await c.PutAsJsonAsync($"/devoluciones-venta/{Id(dv)}", new { MotivoId = motivo, Referencia = "RMA-8" })), "referencia").Should().Be("RMA-8");
        (await RechazoAsync(c, $"/devoluciones-venta/{Id(dv)}/recibir", new { }, HttpStatusCode.Conflict)).Should().Be("devolucion.ya_recibida");

        // Se decide no abonarla, y luego sí.
        (await RechazoAsync(c, $"/devoluciones-venta/{Id(dv)}/cerrar", new { })).Should().Be("devolucion.sin_motivo");
        T(await CrearAsync(c, $"/devoluciones-venta/{Id(dv)}/cerrar", new { Motivo = "Llegó rota por su culpa" }), "estado").Should().Be("SinAbono");
        T(await CrearAsync(c, $"/devoluciones-venta/{Id(dv)}/reabrir", new { }), "estado").Should().Be("PorAbonar");
    }

    [Fact]
    public async Task El_motivo_dice_donde_va_lo_que_vuelve_y_se_puede_decir_otra_cosa()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var aceite = await ArticuloAsync(c, "Aceite", 10m);
        var albaran = await AlbaranAsync(c, cliente, Linea(aceite, 10m));

        // Defectuoso: a la ubicación de devoluciones, de la que no se sirve. Roto: no entra. Y si se dice otra cosa, manda lo que se dice.
        T(L(await DevolverAsync(c, [Vuelve(albaran, 2m)], "DEFECTO"), "lineas")[0], "destino").Should().Be("Revision");
        T(L(await DevolverAsync(c, [Vuelve(albaran, 1m)], "ROTURA"), "lineas")[0], "destino").Should().Be("NoVuelve");
        await DevolverAsync(c, [Vuelve(albaran, 1m, destino: "Almacen")], "ROTURA");
        (await StockAsync(c, aceite)).Should().Be(93m);
        (await HuecosAsync(c, aceite)).Where(h => h.Ubicacion == "DEVOLUCIONES").Sum(h => h.Cantidad).Should().Be(2m);
        (T(await AlbaranAsync(c, Id(albaran)), "estado"), N(L(await AlbaranAsync(c, Id(albaran)), "lineas")[0], "cantidadDevuelta")).Should().Be(("PendienteFacturar", 4m));

        // Hay motivos que piden explicación, otros no son para devolver y el que ya no se usa no se puede poner.
        object Con(Guid motivo, string? explicacion = null) => new { MotivoId = motivo, Explicacion = explicacion, Lineas = new[] { Vuelve(albaran, 1m) } };
        (await RechazoAsync(c, "/devoluciones-venta", Con(await MotivoAsync(c, "OTRO")))).Should().Be("devolucion.sin_explicacion");
        T(await CrearAsync(c, "/devoluciones-venta", Con(await MotivoAsync(c, "OTRO"), "Se confundió de tienda")), "explicacion").Should().Be("Se confundió de tienda");
        (await RechazoAsync(c, "/devoluciones-venta", Con(await MotivoAsync(c, "RETRASO")))).Should().Be("motivo_incidencia.no_vale");
        (await RechazoAsync(c, "/devoluciones-venta", new { Lineas = new[] { Vuelve(albaran, 1m) } })).Should().Be("devolucion.sin_motivo");

        // Los motivos son del grupo, se dan de alta, se cambian y se borran si no se han usado.
        (await LeerAsync(c, "/motivos-incidencia")).GetArrayLength().Should().Be(12);
        var nuevo = await CrearAsync(c, "/motivos-incidencia", new { Codigo = "talla", Nombre = "No es su talla", ParaDevoluciones = true, Destino = "Almacen" });
        T(nuevo, "codigo").Should().Be("TALLA");
        (await RechazoAsync(c, "/motivos-incidencia", new { Codigo = "TALLA", Nombre = "Otra vez" }, HttpStatusCode.Conflict)).Should().Be("motivo_incidencia.codigo_duplicado");
        await CrearAsync(c, "/devoluciones-venta", new { MotivoId = await MotivoAsync(c, "NOQUIERE"), Lineas = new[] { new { Cantidad = 1m, AlbaranId = Id(albaran), LineaAlbaranId = Id(L(albaran, "lineas")[0]), MotivoId = Id(nuevo) } } });
        (await RechazoAsync(await c.DeleteAsync(new Uri($"/motivos-incidencia/{Id(nuevo)}", UriKind.Relative)), HttpStatusCode.Conflict)).Should().Be("motivo_incidencia.en_uso");
        await JsonAsync(await c.PutAsJsonAsync($"/motivos-incidencia/{Id(nuevo)}", new { Codigo = "TALLA", Nombre = "No es su talla", ParaDevoluciones = true, Destino = "Almacen", Activo = false }));
        (await RechazoAsync(c, "/devoluciones-venta", Con(Id(nuevo)))).Should().Be("motivo_incidencia.no_vale");
        var sinUso = await CrearAsync(c, "/motivos-incidencia", new { Codigo = "X", Nombre = "Sobra" });
        (await c.DeleteAsync(new Uri($"/motivos-incidencia/{Id(sinUso)}", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task El_descuento_de_la_factura_baja_en_proporcion_y_se_pueden_quitar_los_gastos()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var aceite = await ArticuloAsync(c, "Aceite", 10m);
        var factura = await CrearAsync(c, "/facturas", new
        {
            ClienteId = cliente, Lineas = new[] { Linea(aceite, 10m) },
            Cargos = new object[] { new { Concepto = "Descuento de campaña", Valor = 10m, Porcentaje = true, EsAbono = true }, new { Concepto = "Portes", Valor = 15m, Porcentaje = false, EsAbono = false, Destino = "Aparte", CodigoIva = "IVA21" } },
        });
        N(factura, "baseImponible").Should().Be(105m);
        var dv = await DevolverAsync(c, [VuelveDeFactura(factura, 4m)]);

        // 4 a 10 € son 40, y el 10 % que se le había descontado, 4 menos; los portes no se devuelven.
        var prevista = L(await CrearAsync(c, $"/devoluciones-venta/{Id(dv)}/abonar/prever", new { }), "rectificativas").Single().GetProperty("prevista");
        N(prevista.GetProperty("diferencia"), "base").Should().Be(-36m);
        (await RechazoAsync(c, $"/devoluciones-venta/{Id(dv)}/abonar", new { Gastos = 37m })).Should().Be("devolucion.gastos_de_mas");
        (await RechazoAsync(c, $"/devoluciones-venta/{Id(dv)}/abonar", new { Gastos = -1m })).Should().Be("devolucion.gastos");
        var abono = L(await AbonarAsync(c, dv, new { Gastos = 6m, ConceptoGastos = "Porte de vuelta" }), "abonos").Single();
        var rect = await LeerAsync(c, $"/facturas/{Id(abono)}");
        (N(rect, "baseImponible"), N(rect, "cuotaIva")).Should().Be((-30m, -6.30m));
        L(rect, "lineas").Should().Contain(l => T(l, "descripcion") == "Porte de vuelta" && N(l, "base") == 6m);
        (await StockAsync(c, aceite)).Should().Be(94m);

        // Lo que queda, entero: con su parte del descuento, y siguen los portes y los gastos.
        await AbonarAsync(c, await DevolverAsync(c, [VuelveDeFactura(factura, 6m)]));
        (await PendienteAsync(c, Id(factura))).Should().Be(25.41m);
    }

    [Fact]
    public async Task Al_anular_la_factura_lo_devuelto_de_su_albaran_ya_no_hay_que_abonarlo()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var aceite = await ArticuloAsync(c, "Aceite", 10m);
        var albaran = await AlbaranAsync(c, cliente, Linea(aceite, 10m));
        var factura = await FacturarAsync(c, albaran);
        var dv = await DevolverAsync(c, [Vuelve(albaran, 4m)]);

        // A mano no se corrige lo mismo, que se le abonaría dos veces.
        var linea = Id(L(L(await LeerAsync(c, $"/facturas/rectificar/propuesta?ids={Id(factura)}"), "facturas")[0], "lineas")[0]);
        (await RechazoAsync(c, "/facturas/rectificar", new { FacturaIds = new[] { Id(factura) }, Metodo = "Diferencias", Causa = "DevolucionMercancia", Lineas = new[] { new { LineaId = linea, Cantidad = 6m } } },
            HttpStatusCode.Conflict)).Should().Be("rectificativa.devolucion_pendiente");

        await CrearAsync(c, $"/facturas/{Id(factura)}/anular", new { Motivo = "Se rehace" });
        var ahora = await LeerAsync(c, $"/devoluciones-venta/{Id(dv)}");
        (T(ahora, "estado"), N(ahora, "basePorAbonar"), await StockAsync(c, aceite)).Should().Be(("Descontada", 0m, 94m));
        N(await FacturarAsync(c, albaran), "baseImponible").Should().Be(60m);

        // Una factura sin albarán con algo devuelto y sin abonar no se anula: su mercancía volvería dos veces.
        var directa = await CrearAsync(c, "/facturas", new { ClienteId = cliente, Lineas = new[] { Linea(aceite, 5m) } });
        var suya = await DevolverAsync(c, [VuelveDeFactura(directa, 2m)]);
        (await RechazoAsync(c, $"/facturas/{Id(directa)}/anular", new { Motivo = "Error" }, HttpStatusCode.Conflict)).Should().Be("factura.con_devolucion");
        await CrearAsync(c, $"/devoluciones-venta/{Id(suya)}/anular", new { Motivo = "No era" });
        await CrearAsync(c, $"/facturas/{Id(directa)}/anular", new { Motivo = "Error" });
        (await StockAsync(c, aceite)).Should().Be(94m);
    }

    [Fact]
    public async Task Un_kit_vuelve_con_sus_componentes_y_se_abona_al_que_se_factura()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var central = await ClienteAsync(c, "Central de Compras SL");
        var tienda = await ClienteAsync(c, "Tienda Norte SL", new { Nombre = "Tienda Norte SL", NifFiscal = Ayudas.GenerarNif(), FacturarAId = central });
        var (aceite, vino) = (await ArticuloAsync(c, "Aceite", 10m), await ArticuloAsync(c, "Vino", 6m));
        var pack = Id(await CrearAsync(c, "/productos", new { Nombre = "Pack", PrecioUnitario = 36m, CodigoIva = "IVA21", Tipo = "Bien" }));
        await JsonAsync(await c.PutAsJsonAsync($"/productos/{pack}/composicion", new { Tipo = "Kit", Componentes = new[] { new { ComponenteId = aceite, Cantidad = 2m }, new { ComponenteId = vino, Cantidad = 1m } } }));
        var albaran = await AlbaranAsync(c, tienda, Linea(pack, 3m));
        var factura = await FacturarAsync(c, albaran);
        (await StockAsync(c, aceite), await StockAsync(c, vino)).Should().Be((94m, 97m));

        var dv = await DevolverAsync(c, [Vuelve(albaran, 2m)]);
        (T(dv, "clienteNombre"), T(dv, "facturarANombre"), await StockAsync(c, aceite), await StockAsync(c, vino)).Should().Be(("Tienda Norte SL", "Central de Compras SL", 98m, 99m));
        var abono = L(await AbonarAsync(c, dv), "abonos").Single();
        (T(await LeerAsync(c, $"/facturas/{Id(abono)}"), "clienteNombre"), await PendienteAsync(c, Id(factura))).Should().Be(("Central de Compras SL", 43.56m));

        // Se encuentra tanto por el que lo devuelve como por el que lo paga.
        foreach (var cliente in new[] { tienda, central })
        {
            var suya = L(await LeerAsync(c, $"/devoluciones-venta?clienteId={cliente}"), "devoluciones").Single();
            (T(suya, "articulos"), T(suya, "estado"), N(suya, "base"), L(suya, "abonos").Length).Should().Be(("Pack", "Abonada", 72m, 1));
        }
    }

    [Fact]
    public async Task La_lista_se_filtra_se_imprime_y_se_exporta_y_el_justificante_sale_en_el_idioma_del_cliente()
    {
        var (c, empresa) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c, datos: new { Nombre = "Fruit GmbH", NifFiscal = Ayudas.GenerarNif(), Idioma = "de", Email = "einkauf@fruit.example" });
        var aceite = Id(await CrearAsync(c, "/productos", new { Nombre = "Aceite", PrecioUnitario = 10m, Tipo = "Bien", CodigoIva = "IVA21", ControlarStock = true, StockInicial = 50m, NombreEnIdiomas = new { de = "Olivenöl" } }));
        var albaran = await AlbaranAsync(c, cliente, Linea(aceite, 10m));
        var dv = await DevolverAsync(c, [Vuelve(albaran, 4m)]);
        var otra = await DevolverAsync(c, [Vuelve(albaran, 1m)], recibida: false);

        async Task<IEnumerable<string?>> BuscarAsync(string filtro) => L(await LeerAsync(c, $"/devoluciones-venta?{filtro}"), "devoluciones").Select(d => T(d, "numeroCompleto"));
        (await BuscarAsync(string.Empty)).Should().Equal(T(otra, "numeroCompleto"), T(dv, "numeroCompleto"));
        (await BuscarAsync("estado=PorRecibir")).Should().Equal(T(otra, "numeroCompleto"));
        (await BuscarAsync($"albaranId={Id(albaran)}&texto=aceite")).Should().HaveCount(2);
        (await BuscarAsync("texto=nada")).Should().BeEmpty();
        (await BuscarAsync($"hasta={Ayudas.Hoy.AddDays(-1):yyyy-MM-dd}")).Should().BeEmpty();

        var texto = await TextoAsync(c, $"/devoluciones-venta/{Id(dv)}/pdf");
        texto.Should().Contain("Warenrücksendung").And.Contain("Olivenöl").And.Contain(T(dv, "numeroCompleto")!);
        (await TextoAsync(c, $"/devoluciones-venta/{Id(dv)}/pdf?idioma=es")).Should().Contain("Justificante de devolución").And.Contain("Aceite").And.Contain("Desistimiento del cliente");
        (await TextoAsync(c, $"/devoluciones-venta/{Id(otra)}/pdf?idioma=es")).Should().Contain("Pendiente de recibir");
        (await TextoAsync(c, "/devoluciones-venta/lista.pdf")).Should().Contain("Devoluciones de venta").And.Contain("Por recibir");
        (await c.GetStringAsync(new Uri("/devoluciones-venta/lista.csv", UriKind.Relative))).Should().Contain("Descontada antes de facturar").And.Contain(T(albaran, "numeroCompleto"));
        (await LeerAsync(c, $"/devoluciones-venta/{Id(dv)}/destinatarios")).EnumerateArray().Select(d => T(d, "email")).Should().Contain("einkauf@fruit.example");
        (await c.PostAsJsonAsync($"/devoluciones-venta/{Id(dv)}/enviar", new { })).StatusCode.Should().Be(HttpStatusCode.NoContent);

        // Quien solo lee la ve, pero no la hace; y otra empresa ni la ve.
        var email = Ayudas.EmailUnico();
        var invitado = await CrearAsync(c, "/usuarios/invitar", new { Email = email, Nombre = "Lee", Rol = "solo_lectura" });
        var lee = _fabrica.CreateClient();
        await JsonAsync(await lee.PostAsJsonAsync("/auth/restablecer", new { Token = T(invitado, "enlaceContrasena"), NuevaContrasena = "contrasena123" }));
        lee.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", T(await CrearAsync(lee, "/auth/login", new { Email = email, Contrasena = "contrasena123" }), "token"));
        lee.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", T(await JsonAsync(await lee.PostAsync(new Uri($"/empresas/{empresa}/seleccionar", UriKind.Relative), null)), "token"));
        T(await LeerAsync(lee, $"/devoluciones-venta/{Id(dv)}"), "estado").Should().Be("Descontada");
        (await lee.PostAsJsonAsync($"/devoluciones-venta/{Id(otra)}/recibir", new { })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var (ajena, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await RechazoAsync(await ajena.GetAsync(new Uri($"/devoluciones-venta/{Id(dv)}", UriKind.Relative)), HttpStatusCode.NotFound)).Should().Be("devolucion.no_encontrada");
        (await RechazoAsync(ajena, "/devoluciones-venta", new { MotivoId = await MotivoAsync(ajena, "NOQUIERE"), Lineas = new[] { Vuelve(albaran, 1m) } })).Should().Be("devolucion.linea_desconocida");
    }

    /// <summary>Haber menos debe de las cuentas que empiezan así, en todos los asientos.</summary>
    private static async Task<decimal> SaldoAsync(HttpClient c, string cuenta) =>
        (await LeerAsync(c, $"/contabilidad/diario?ejercicio={Ayudas.Hoy.Year}")).EnumerateArray().SelectMany(a => L(a, "apuntes")).Where(a => T(a, "cuentaCodigo")!.StartsWith(cuenta, StringComparison.Ordinal))
            .Sum(a => N(a, "haber") - N(a, "debe"));

    [Fact]
    public async Task Con_los_albaranes_contabilizados_la_venta_queda_en_lo_que_se_ha_quedado_el_cliente()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await JsonAsync(await c.PutAsJsonAsync("/contabilidad/modo", new { Modo = "Completo" }));
        await JsonAsync(await c.PutAsJsonAsync("/contabilidad/contabilizacion-automatica", new { Automatica = true }));
        await JsonAsync(await c.PutAsJsonAsync("/contabilidad/contabilizar-albaranes", new { Contabilizar = true }));
        var cliente = await ClienteAsync(c);
        var aceite = await ArticuloAsync(c, "Aceite", 10m);
        var albaran = await AlbaranAsync(c, cliente, Linea(aceite, 10m));
        (await SaldoAsync(c, "4309"), await SaldoAsync(c, "70")).Should().Be((-100m, 100m));

        // Sin facturar aún: el albarán vale menos.
        var primera = await DevolverAsync(c, [Vuelve(albaran, 2m)]);
        (await SaldoAsync(c, "4309"), await SaldoAsync(c, "70")).Should().Be((-80m, 80m));
        await CrearAsync(c, $"/devoluciones-venta/{Id(primera)}/anular", new { Motivo = "No era" });
        (await SaldoAsync(c, "4309"), await SaldoAsync(c, "70")).Should().Be((-100m, 100m));

        // Con seis facturadas y cinco que vuelven, cuatro se descuentan y una se abona.
        await FacturarAsync(c, albaran, 6m);
        var dv = await DevolverAsync(c, [Vuelve(albaran, 5m)]);
        (await SaldoAsync(c, "4309"), await SaldoAsync(c, "70"), await SaldoAsync(c, "430") - await SaldoAsync(c, "4309")).Should().Be((0m, 60m, -72.60m));
        await AbonarAsync(c, dv);
        (await SaldoAsync(c, "4309"), await SaldoAsync(c, "70"), await SaldoAsync(c, "477"), await SaldoAsync(c, "430")).Should().Be((0m, 50m, 10.50m, -60.50m));
    }

    [Fact]
    public async Task El_pedido_y_el_albaran_saben_lo_que_ha_vuelto()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var aceite = await ArticuloAsync(c, "Aceite", 10m);
        var pedido = await CrearAsync(c, "/pedidos-venta", new { ClienteId = cliente, Lineas = new[] { new { ProductoId = aceite, Cantidad = 10m, PrecioUnitario = 10m, CodigoIva = "IVA21" } } });
        await JsonAsync(await c.PostAsync(new Uri($"/pedidos-venta/{Id(pedido)}/confirmar", UriKind.Relative), null));
        var albaran = await AlbaranAsync(c, cliente, new { PedidoId = Id(pedido), LineaPedidoId = Id(L(pedido, "lineas")[0]), Cantidad = 10m });
        var dv = await DevolverAsync(c, [Vuelve(albaran, 4m)]);
        await FacturarAsync(c, albaran);
        T(await LeerAsync(c, $"/pedidos-venta/{Id(pedido)}"), "estado").Should().Be("Facturado");

        // En un albarán con algo devuelto no se puede poner menos de lo devuelto, y si cambia el precio cambia en la devolución.
        var otro = await AlbaranAsync(c, cliente, Linea(aceite, 10m));
        var suya = await DevolverAsync(c, [Vuelve(otro, 4m)]);
        object Con(decimal cantidad, decimal precio) => new { Lineas = new[] { new { Id = Id(L(otro, "lineas")[0]), Cantidad = cantidad, PrecioUnitario = precio } } };
        (await RechazoAsync(await c.PutAsJsonAsync($"/albaranes-venta/{Id(otro)}", Con(3m, 10m)))).Should().Be("albaranventa.linea_devuelta");
        await JsonAsync(await c.PutAsJsonAsync($"/albaranes-venta/{Id(otro)}", Con(5m, 9m)));
        N(await LeerAsync(c, $"/devoluciones-venta/{Id(suya)}"), "base").Should().Be(36m);
        (await StockAsync(c, aceite)).Should().Be(93m);
        L(await LeerAsync(c, "/albaranes-venta?pendientes=true"), "albaranes").Select(a => N(a, "basePendiente")).Should().Equal(9m);
        T(dv, "estado").Should().Be("Descontada");
    }

    [Fact]
    public async Task Lo_que_no_se_puede_corregir_junto_se_abona_con_varias_rectificativas_y_en_su_moneda()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var aceite = await ArticuloAsync(c, "Aceite", 10m);
        async Task<JsonElement> ConRetencionAsync(decimal irpf) => await CrearAsync(c, "/facturas", new { ClienteId = cliente, PorcentajeIrpf = irpf, Lineas = new[] { Linea(aceite, 5m) } });
        var (sin, con) = (await ConRetencionAsync(0m), await ConRetencionAsync(15m));
        var dv = await DevolverAsync(c, [VuelveDeFactura(sin, 1m), VuelveDeFactura(con, 2m)]);
        L(await CrearAsync(c, $"/devoluciones-venta/{Id(dv)}/abonar/prever", new { }), "rectificativas").Select(r => L(r, "facturas").Single().GetString()).Should()
            .Equal(T(sin, "numeroCompleto"), T(con, "numeroCompleto"));
        var abonada = await AbonarAsync(c, dv);
        L(abonada, "abonos").Select(a => N(a, "total")).Should().Equal(-12.10m, -21.20m);
        T(abonada.GetProperty("devolucion"), "estado").Should().Be("Abonada");

        // En dólares, en dólares.
        var fuera = await ClienteAsync(c, datos: new { Nombre = "Acme Inc", Pais = "US", RegimenIva = "Exportacion" });
        var enDolares = await CrearAsync(c, "/facturas", new { ClienteId = fuera, Divisa = "USD", Cambio = 1.25m, Lineas = new[] { new { ProductoId = aceite, Cantidad = 5m, PrecioUnitario = 20m, CodigoIva = "IVA0" } } });
        var suya = await DevolverAsync(c, [VuelveDeFactura(enDolares, 2m)]);
        (T(suya, "divisa"), N(suya, "cambio"), N(suya, "base")).Should().Be(("USD", 1.25m, 40m));
        N(L(await LeerAsync(c, $"/devoluciones-venta?clienteId={fuera}"), "devoluciones").Single(), "base").Should().Be(32m);
        var abono = L(await AbonarAsync(c, suya), "abonos").Single();
        (T(abono, "divisa"), N(abono, "total"), N(await LeerAsync(c, $"/facturas/{Id(abono)}"), "total")).Should().Be(("USD", -40m, -32m));
    }

    [Fact]
    public async Task Con_el_periodo_cerrado_no_entra_nada_y_el_plastico_se_descuenta_el_dia_que_vuelve()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var garrafa = Id(await CrearAsync(c, "/productos", new
        {
            Nombre = "Garrafa", PrecioUnitario = 10m, Tipo = "Bien", CodigoIva = "IVA21", ControlarStock = true, StockInicial = 50m, Plastico = new { Clave = "Envase", Kg = 0.5m, KgReciclado = 0m, Regimen = "Sujeto", Fabricado = true },
        }));
        var albaran = await AlbaranAsync(c, cliente, Linea(garrafa, 10m));
        var factura = await FacturarAsync(c, albaran);
        N(factura, "baseImponible").Should().Be(102.25m);

        await JsonAsync(await c.PutAsJsonAsync("/parametros/bloqueos", new[] { new { Tipo = "DevolucionVenta", Fecha = Ayudas.Hoy } }));
        (await RechazoAsync(c, "/devoluciones-venta", new { MotivoId = await MotivoAsync(c, "ENVASES"), Lineas = new[] { Vuelve(albaran, 4m) } })).Should().Be("devolucion.periodo_bloqueado");
        await JsonAsync(await c.PutAsJsonAsync("/parametros/bloqueos", new[] { new { Tipo = "DevolucionVenta", Fecha = (DateOnly?)null } }));

        // Los envases tienen su propia causa, y con ellos vuelve el impuesto que se cobró.
        var dv = await DevolverAsync(c, [Vuelve(albaran, 4m)], "ENVASES");
        dv.GetProperty("esDeEnvases").GetBoolean().Should().BeTrue();
        var rect = await LeerAsync(c, $"/facturas/{Id(L(await AbonarAsync(c, dv), "abonos").Single())}");
        (T(rect.GetProperty("rectificacion"), "causa"), N(rect, "baseImponible")).Should().Be(("DevolucionEnvases", -40.90m));
        var trimestre = ((Ayudas.Hoy.Month - 1) / 3) + 1;
        var modelo = (await LeerAsync(c, $"/impuesto-plastico?actividad=Fabricante&ejercicio={Ayudas.Hoy.Year}&periodo={trimestre}T")).ToString();
        modelo.Should().Contain(T(dv, "numeroCompleto")).And.NotContain(T(rect, "numeroCompleto"));
    }

    [Fact]
    public async Task Dos_devoluciones_a_la_vez_no_devuelven_mas_de_lo_entregado()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var aceite = await ArticuloAsync(c, "Aceite", 10m);
        var albaran = await AlbaranAsync(c, cliente, Linea(aceite, 10m));
        var motivo = await MotivoAsync(c, "NOQUIERE");
        var hechas = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => c.PostAsJsonAsync("/devoluciones-venta", new { MotivoId = motivo, Lineas = new[] { Vuelve(albaran, 4m) } })));
        hechas.Count(r => r.StatusCode == HttpStatusCode.Created).Should().Be(2);
        (await StockAsync(c, aceite), N(L(await AlbaranAsync(c, Id(albaran)), "lineas")[0], "cantidadDevuelta")).Should().Be((98m, 8m));
        L(await LeerAsync(c, "/devoluciones-venta"), "devoluciones").Select(d => T(d, "numeroCompleto")).Should().OnlyHaveUniqueItems().And.HaveCount(2);

        // Y si se factura a la vez que se devuelve, la cuenta sale igual.
        var otro = await AlbaranAsync(c, cliente, Linea(aceite, 10m));
        await Task.WhenAll(FacturarAsync(c, otro), DevolverAsync(c, [Vuelve(otro, 4m)]));
        var dv = L(await LeerAsync(c, $"/devoluciones-venta?albaranId={Id(otro)}"), "devoluciones").Single();
        if (T(dv, "estado") == "PorAbonar")
        {
            await AbonarAsync(c, dv);
        }

        L(await LeerAsync(c, "/facturas/lista"), "facturas").Sum(f => N(f, "total")).Should().Be(72.60m);
    }
}
