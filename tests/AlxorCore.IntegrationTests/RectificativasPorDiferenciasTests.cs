using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Xml.Linq;
using FluentAssertions;
using UglyToad.PdfPig;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Las rectificativas que solo llevan lo que cambia, de una o de varias facturas, que siguen valiendo por lo demás.</summary>
public sealed class RectificativasPorDiferenciasTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public RectificativasPorDiferenciasTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private static async Task<JsonElement> LeerAsync(HttpClient c, string ruta) => await c.GetFromJsonAsync<JsonElement>(ruta);

    private static async Task<JsonElement> CrearAsync(HttpClient c, string ruta, object cuerpo)
    {
        var resp = await c.PostAsJsonAsync(ruta, cuerpo);
        resp.IsSuccessStatusCode.Should().BeTrue("{0}", await resp.Content.ReadAsStringAsync());
        return await resp.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<string> RechazoAsync(HttpClient c, object cuerpo)
    {
        var resp = await c.PostAsJsonAsync("/facturas/rectificar", cuerpo);
        resp.IsSuccessStatusCode.Should().BeFalse();
        return (await resp.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("codigo").GetString()!;
    }

    private static List<string> Avisos(HttpResponseMessage resp) => resp.Headers.TryGetValues("X-Avisos", out var valores)
        ? JsonSerializer.Deserialize<List<string>>(Uri.UnescapeDataString(valores.Single()))! : [];

    private static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();

    private static decimal N(JsonElement e, string nombre) => e.GetProperty(nombre).GetDecimal();

    private static string T(JsonElement e, string nombre) => e.GetProperty(nombre).GetString()!;

    private static JsonElement[] L(JsonElement e, string nombre) => e.GetProperty(nombre).EnumerateArray().ToArray();

    private static async Task<Guid> ClienteAsync(HttpClient c, string nombre = "Bar La Plaza SL", object? datos = null) =>
        Id(await CrearAsync(c, "/clientes", datos ?? new { Nombre = nombre, NifFiscal = Ayudas.GenerarNif(), Calle = "Mayor 1", CodigoPostal = "30001", Poblacion = "Murcia", Provincia = "Murcia" }));

    private static async Task<Guid> ArticuloAsync(HttpClient c, string nombre, decimal precio, decimal stock = 100m) =>
        Id(await CrearAsync(c, "/productos", new { Nombre = nombre, PrecioUnitario = precio, PrecioCompra = 4m, Tipo = "Bien", CodigoIva = "IVA21", ControlarStock = true, StockInicial = stock }));

    private static object Linea(decimal cantidad, decimal? precio = null, Guid? articulo = null, string descripcion = "Aceite", string? iva = null) =>
        new { Cantidad = cantidad, Descripcion = descripcion, PrecioUnitario = precio, CodigoIva = iva ?? (articulo is null ? "IVA21" : null), ProductoId = articulo };

    private static async Task<JsonElement> FacturaAsync(HttpClient c, Guid cliente, string fecha, params object[] lineas) =>
        await CrearAsync(c, "/facturas", new { ClienteId = cliente, FechaEmision = fecha, Lineas = lineas });

    private static async Task<JsonElement> PropuestaAsync(HttpClient c, params Guid[] facturas) =>
        await LeerAsync(c, $"/facturas/rectificar/propuesta?{string.Join("&", facturas.Select(f => $"ids={f}"))}");

    private static async Task<decimal> StockAsync(HttpClient c, Guid articulo) => N(await LeerAsync(c, $"/productos/{articulo}"), "stock");

    private static async Task<decimal> PendienteAsync(HttpClient c, Guid factura) => N(await LeerAsync(c, $"/facturas/{factura}/saldo"), "pendiente");

    private static object Diferencias(Guid factura, string causa, string fecha, params object[] lineas) =>
        new { FacturaIds = new[] { factura }, Metodo = "Diferencias", Causa = causa, FechaEmision = fecha, Lineas = lineas };

    [Fact]
    public async Task Lo_que_se_devuelve_va_en_negativo_vuelve_al_almacen_y_se_descuenta_de_lo_que_se_debe()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await c.PutAsJsonAsync("/contabilidad/modo", new { Modo = "Completo" })).IsSuccessStatusCode.Should().BeTrue();
        (await c.PutAsJsonAsync("/contabilidad/contabilizacion-automatica", new { Automatica = true })).IsSuccessStatusCode.Should().BeTrue();
        var cliente = await ClienteAsync(c);
        var aceite = await ArticuloAsync(c, "Aceite", 10m);
        var original = await FacturaAsync(c, cliente, "2026-02-10", Linea(10m, 10m, aceite), Linea(1m, 25m, descripcion: "Transporte"));
        (await StockAsync(c, aceite)).Should().Be(90m);

        var propuesta = await PropuestaAsync(c, Id(original));
        propuesta.GetProperty("noSePuedeRehacer").ValueKind.Should().Be(JsonValueKind.Null);
        (T(propuesta, "serie"), T(propuesta, "clienteNombre"), propuesta.GetProperty("deTicket").GetBoolean()).Should().Be(("R", "Bar La Plaza SL", false));
        var lineas = L(L(propuesta, "facturas").Single(), "lineas");
        lineas.Select(l => (T(l, "descripcion"), N(l, "facturada"), N(l, "cantidad"), N(l, "precioUnitario"), N(l, "base"))).Should().Equal(("Aceite", 10m, 10m, 10m, 100m), ("Transporte", 1m, 1m, 25m, 25m));

        var pedido = Diferencias(Id(original), "DevolucionMercancia", "2026-05-04", new { LineaId = Id(lineas[0]), Cantidad = 7m });
        var prevista = await CrearAsync(c, "/facturas/rectificar/prever", pedido);
        (T(prevista, "tipo"), T(prevista, "fechaOperacion"), T(prevista, "fechaDevengo"), prevista.GetProperty("quitaMercancia").GetBoolean()).Should().Be(("R1", "2026-02-10", "2026-05-04", true));
        (N(prevista.GetProperty("antes"), "total"), N(prevista.GetProperty("despues"), "total"), N(prevista.GetProperty("diferencia"), "total")).Should().Be((151.25m, 114.95m, -36.30m));

        var resp = await c.PostAsJsonAsync("/facturas/rectificar", pedido);
        resp.StatusCode.Should().Be(HttpStatusCode.Created, await resp.Content.ReadAsStringAsync());
        var rect = await resp.Content.ReadFromJsonAsync<JsonElement>();
        (T(rect, "codigoTipo"), N(rect, "baseImponible"), N(rect, "cuotaIva"), N(rect, "total"), rect.GetProperty("vuelveMercancia").GetBoolean()).Should().Be(("R1", -30m, -6.30m, -36.30m, true));
        L(rect, "lineas").Select(l => (T(l, "descripcion"), N(l, "cantidad"), N(l, "precioUnitario"), N(l, "base"), N(l, "costeUnitario"))).Should().Equal(("Aceite", -3m, 10m, -30m, 4m));
        var r = rect.GetProperty("rectificacion");
        (T(r, "metodo"), N(r.GetProperty("importe"), "total"), N(L(r, "facturas").Single().GetProperty("cambia"), "base")).Should().Be(("Diferencias", -36.30m, -30m));
        Avisos(resp).Should().ContainSingle(a => a.Contains("36,30", StringComparison.Ordinal) && a.Contains("importe pendiente de cobro", StringComparison.Ordinal));

        // La original sigue valiendo, corregida, y nadie debe lo devuelto.
        var hoy = await LeerAsync(c, $"/facturas/{Id(original)}");
        T(hoy, "estado").Should().Be("Emitida");
        L(hoy, "correcciones").Select(x => (T(x, "numero"), N(x.GetProperty("cambia"), "total"))).Should().Equal((T(rect, "numeroCompleto"), -36.30m));
        (await PendienteAsync(c, Id(original)), await PendienteAsync(c, Id(rect))).Should().Be((114.95m, 0m));
        (await StockAsync(c, aceite)).Should().Be(93m);
        var lista = L(await LeerAsync(c, "/facturas/lista"), "facturas").ToDictionary(f => Id(f));
        L(lista[Id(original)], "corregidaPor").Select(x => x.GetString()).Should().Equal(T(rect, "numeroCompleto"));
        L(lista[Id(rect)], "corrige").Select(x => x.GetString()).Should().Equal(T(original, "numeroCompleto"));

        // El asiento lleva solo lo que cambia.
        var asiento = (await LeerAsync(c, "/contabilidad/diario?ejercicio=2026")).EnumerateArray().Single(a => T(a, "concepto").Contains(T(rect, "numeroCompleto"), StringComparison.Ordinal));
        T(asiento, "concepto").Should().Contain(T(original, "numeroCompleto"));
        L(asiento, "apuntes").Sum(a => N(a, "debe") - N(a, "haber")).Should().Be(0m);
        L(asiento, "apuntes").Where(a => T(a, "cuentaCodigo").StartsWith("477", StringComparison.Ordinal)).Sum(a => N(a, "debe") - N(a, "haber")).Should().Be(6.30m);

        // Cada trimestre lleva lo suyo.
        var tercero = (await LeerAsync(c, "/informes/resumen-trimestral?anio=2026&trimestre=2")).GetProperty("modelo303");
        (N(tercero, "ivaDevengadoBase"), N(tercero, "rectificativasBase"), N(tercero, "rectificativasCuota")).Should().Be((-30m, -30m, -6.30m));
        N((await LeerAsync(c, "/informes/resumen-trimestral?anio=2026&trimestre=1")).GetProperty("modelo303"), "ivaDevengadoBase").Should().Be(125m);
        L(await LeerAsync(c, "/informes/margen-cliente?desde=2026-05-01&hasta=2026-05-31"), "clientes").Sum(x => N(x, "ingresos")).Should().Be(-30m);
    }

    [Fact]
    public async Task Otro_precio_quita_la_linea_y_la_pone_bien_sin_mover_el_almacen_y_se_puede_corregir_otra_vez()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var aceite = await ArticuloAsync(c, "Aceite", 10m);
        var original = Id(await FacturaAsync(c, cliente, "2026-02-10", Linea(10m, 10m, aceite)));
        var linea = Id(L(L(await PropuestaAsync(c, original), "facturas")[0], "lineas")[0]);

        var rebaja = await CrearAsync(c, "/facturas/rectificar", Diferencias(original, "CambioDePrecio", "2026-02-20", new { LineaId = linea, Cantidad = 10m, PrecioUnitario = 9m }));
        L(rebaja, "lineas").Select(l => (N(l, "cantidad"), N(l, "precioUnitario"), N(l, "base"))).Should().Equal((-10m, 10m, -100m), (10m, 9m, 90m));
        (N(rebaja, "total"), rebaja.GetProperty("vuelveMercancia").ValueKind).Should().Be((-12.10m, JsonValueKind.Null));
        (await StockAsync(c, aceite)).Should().Be(90m);

        // La siguiente parte de cómo ha quedado.
        var hoy = L(await PropuestaAsync(c, original), "facturas")[0];
        (N(hoy.GetProperty("importes"), "total"), N(hoy.GetProperty("emitida"), "total")).Should().Be((108.90m, 121m));
        L(hoy, "lineas").Select(l => (Id(l), N(l, "cantidad"), N(l, "precioUnitario"))).Should().Equal((linea, 10m, 9m));
        var devuelve = await CrearAsync(c, "/facturas/rectificar", Diferencias(original, "DevolucionMercancia", "2026-02-25", new { LineaId = linea, Cantidad = 6m }));
        L(devuelve, "lineas").Select(l => (N(l, "cantidad"), N(l, "precioUnitario"))).Should().Equal((-4m, 9m));
        (await StockAsync(c, aceite)).Should().Be(94m);
        (await PendienteAsync(c, original)).Should().Be(65.34m);

        // Corregida así, ni se anula ni se puede rehacer entera; y a la que solo lleva lo que cambia no se la corrige: se corrige la original.
        (await c.PostAsJsonAsync($"/facturas/{original}/anular", new { Motivo = "Error" })).StatusCode.Should().Be(HttpStatusCode.Conflict);
        T(await PropuestaAsync(c, original), "noSePuedeRehacer").Should().Contain(T(devuelve, "numeroCompleto"));
        (await RechazoAsync(c, new { FacturaIds = new[] { original }, Metodo = "Sustitucion", Causa = "ErrorImporte", FechaEmision = "2026-03-01", Lineas = Array.Empty<object>() })).Should().Be("rectificativa.ya_corregida");
        (await RechazoAsync(c, Diferencias(Id(rebaja), "ErrorImporte", "2026-03-01", new { LineaId = linea, Cantidad = 1m }))).Should().Be("rectificativa.es_diferencia");

        // Lo que queda se quita entero.
        await CrearAsync(c, "/facturas/rectificar", Diferencias(original, "OperacionSinEfecto", "2026-03-01", new { LineaId = linea, Cantidad = 0m }));
        (await PendienteAsync(c, original), await StockAsync(c, aceite)).Should().Be((0m, 100m));
        N((await LeerAsync(c, "/informes/resumen-trimestral?anio=2026&trimestre=1")).GetProperty("modelo303"), "ivaDevengadoBase").Should().Be(0m);
        (await RechazoAsync(c, Diferencias(original, "OperacionSinEfecto", "2026-03-01", new { LineaId = linea, Cantidad = 0m }))).Should().Be("rectificativa.sin_cambios");
    }

    [Fact]
    public async Task Un_descuento_por_lo_que_suman_varias_facturas_las_nombra_a_todas_y_se_reparte()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var enero = await FacturaAsync(c, cliente, "2026-01-20", Linea(1m, 1000m));
        var abril = await FacturaAsync(c, cliente, "2026-04-20", Linea(1m, 3000m));
        (await c.PostAsJsonAsync("/cobros", new { FacturaId = Id(enero), Importe = 1210m, Metodo = "Transferencia" })).IsSuccessStatusCode.Should().BeTrue();

        object Rapel(string iva, decimal precio) => new
        {
            FacturaIds = new[] { Id(abril), Id(enero) }, Metodo = "Diferencias", Causa = "DescuentoPosterior", Motivo = "Rápel del primer semestre", FechaEmision = "2026-07-02",
            Lineas = new[] { new { Cantidad = 1m, Descripcion = "Rápel 2 %", PrecioUnitario = precio, CodigoIva = iva } },
        };
        (await RechazoAsync(c, Rapel("IVA10", -80m))).Should().Be("rectificativa.iva_no_facturado");
        (await RechazoAsync(c, Rapel("IVA21", -4000.10m))).Should().Be("rectificativa.quita_de_mas");

        var resp = await c.PostAsJsonAsync("/facturas/rectificar", Rapel("IVA21", -80m));
        resp.StatusCode.Should().Be(HttpStatusCode.Created, await resp.Content.ReadAsStringAsync());
        var rect = await resp.Content.ReadFromJsonAsync<JsonElement>();
        (T(rect, "numeroCompleto"), N(rect, "total"), T(rect, "fechaOperacion"), rect.GetProperty("rectificaFacturaId").ValueKind).Should().Be(("R2026/000001", -96.80m, "2026-04-20", JsonValueKind.Null));
        var numeros = new[] { T(enero, "numeroCompleto"), T(abril, "numeroCompleto") };
        L(rect.GetProperty("rectificacion"), "facturas").Select(f => (T(f, "numero"), N(f.GetProperty("cambia"), "base"), N(f.GetProperty("cambia"), "total")))
            .Should().Equal((numeros[0], -20m, -24.20m), (numeros[1], -60m, -72.60m));

        // La de enero está pagada: todo se descuenta de la otra.
        (await PendienteAsync(c, Id(enero)), await PendienteAsync(c, Id(abril)), await PendienteAsync(c, Id(rect))).Should().Be((0m, 3533.20m, 0m));

        var verifactu = XDocument.Parse(await c.GetStringAsync($"/facturas/{Id(rect)}/verifactu.xml"));
        string[] Valores(string nombre) => verifactu.Descendants().Where(e => e.Name.LocalName == nombre).Select(e => e.Value).ToArray();
        (Valores("TipoRectificativa").Single(), Valores("ImporteRectificacion").Length, Valores("ImporteTotal").Single()).Should().Be(("I", 0, "-96.80"));
        verifactu.Descendants().Where(e => e.Name.LocalName == "IDFacturaRectificada").Select(e => e.Elements().ElementAt(1).Value).Should().Equal(numeros);

        var facturae = XDocument.Parse(await c.GetStringAsync($"/facturas/{Id(rect)}/facturae.xml")).Descendants().Single(e => e.Name.LocalName == "Corrective");
        facturae.Descendants().Where(e => !e.HasElements).Select(e => e.Value).Should().Equal(numeros[0], "83", "Base imponible modificada por descuentos y bonificaciones", "2026-01-01", "2026-06-30", "02",
            "Rectificación por diferencias", $"Descuento posterior a la venta. Rápel del primer semestre Rectifica a las facturas {numeros[0]}, {numeros[1]}.", "2026-01-20");

        using var pdf = PdfDocument.Open(await c.GetByteArrayAsync($"/facturas/{Id(rect)}/pdf"));
        var texto = string.Concat(pdf.GetPages().Select(p => p.Text));
        texto.Should().Contain("Rectifica a las facturas:").And.Contain($"Factura {numeros[0]} de 20/01/2026: -24,20").And.Contain($"Factura {numeros[1]} de 20/04/2026: -72,60").And.Contain("siguen vigentes");

        // La traza las une.
        var traza = (await LeerAsync(c, $"/ventas/traza?tipo=Factura&id={Id(enero)}")).EnumerateArray().ToList();
        traza.Select(d => (T(d, "tipo"), T(d, "numero"))).Should().Contain(("Rectificativa", "R2026/000001"));
        (await LeerAsync(c, $"/ventas/traza?tipo=Factura&id={Id(rect)}")).EnumerateArray().Select(d => T(d, "numero")).Should().Contain(numeros);
    }

    [Fact]
    public async Task A_cada_factura_se_le_descuenta_lo_suyo_y_ninguna_se_queda_en_negativo_con_un_IVA()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var libros = await FacturaAsync(c, cliente, "2026-03-10", Linea(2m, 20m, descripcion: "Libro", iva: "IVA4"));
        var menus = await FacturaAsync(c, cliente, "2026-03-12", Linea(100m, 10m, descripcion: "Menú", iva: "IVA10"));
        var libro = Id(L(L(await PropuestaAsync(c, Id(libros)), "facturas")[0], "lineas")[0]);
        object Juntas(params object[] lineas) => new { FacturaIds = new[] { Id(libros), Id(menus) }, Metodo = "Diferencias", Causa = "DescuentoPosterior", FechaEmision = "2026-04-01", Lineas = lineas };
        object Descuento(decimal importe, string iva) => new { Descripcion = "Descuento", Cantidad = 1m, PrecioUnitario = -importe, CodigoIva = iva };

        // Entre las dos suman 1.040 €, pero al 4 % solo hay 40 y, si se devuelve un libro, 20: no se devuelve un IVA que no se ha cobrado.
        (await RechazoAsync(c, Juntas(Descuento(50m, "IVA4")))).Should().Be("rectificativa.quita_de_mas");
        (await RechazoAsync(c, Juntas(new { LineaId = libro, Cantidad = 1m }, Descuento(30m, "IVA4")))).Should().Be("rectificativa.quita_de_mas");
        (await RechazoAsync(c, Diferencias(Id(libros), "DescuentoPosterior", "2026-04-01", Descuento(41m, "IVA4")))).Should().Be("rectificativa.quita_de_mas");

        var rect = await CrearAsync(c, "/facturas/rectificar", Juntas(new { LineaId = libro, Cantidad = 1m }, Descuento(1m, "IVA4"), Descuento(50m, "IVA10")));
        (T(rect, "numeroCompleto"), N(rect, "total")).Should().Be(("R2026/000001", -76.84m));
        L(rect.GetProperty("rectificacion"), "facturas").Select(f => N(f.GetProperty("cambia"), "total")).Should().Equal(-21.84m, -55m);
        (await PendienteAsync(c, Id(libros)), await PendienteAsync(c, Id(menus)), await PendienteAsync(c, Id(rect))).Should().Be((19.76m, 1045m, 0m));

        // Lo que ya se le ha quitado a cada una cuenta: de la de los libros quedan 19 € de base, aunque en sus líneas ponga 20.
        (await RechazoAsync(c, Diferencias(Id(libros), "DescuentoPosterior", "2026-04-02", Descuento(19.5m, "IVA4")))).Should().Be("rectificativa.quita_de_mas");
    }

    [Fact]
    public async Task Un_articulo_que_faltaba_va_con_el_IVA_del_regimen_del_cliente()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c, datos: new { Nombre = "Obst GmbH", Pais = "DE", NifIva = "DE136695976", RegimenIva = "Intracomunitario" });
        var aceite = await ArticuloAsync(c, "Aceite", 10m);
        var original = await FacturaAsync(c, cliente, "2026-03-10", Linea(10m, 10m, aceite));

        foreach (var (metodo, total) in new[] { ("Diferencias", 20m), ("Sustitucion", 120m) })
        {
            var prevista = await CrearAsync(c, "/facturas/rectificar/prever",
                new { FacturaIds = new[] { Id(original) }, Metodo = metodo, Causa = "ErrorImporte", FechaEmision = "2026-03-20", Lineas = new[] { new { ProductoId = aceite, Cantidad = 2m } } });
            (N(prevista.GetProperty("importes"), "iva"), N(prevista.GetProperty("importes"), "total")).Should().Be((0m, total));
        }
    }

    [Fact]
    public async Task Si_la_mercancia_no_vuelve_no_entra_en_el_almacen_y_lo_que_ya_estaba_pagado_queda_a_favor()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var aceite = await ArticuloAsync(c, "Aceite", 10m);
        var original = Id(await FacturaAsync(c, cliente, "2026-02-10", Linea(10m, 10m, aceite)));
        (await c.PostAsJsonAsync("/cobros", new { FacturaId = original, Importe = 100m, Metodo = "Transferencia" })).IsSuccessStatusCode.Should().BeTrue();
        var linea = Id(L(L(await PropuestaAsync(c, original), "facturas")[0], "lineas")[0]);

        var resp = await c.PostAsJsonAsync("/facturas/rectificar", new
        {
            FacturaIds = new[] { original }, Metodo = "Diferencias", Causa = "OperacionSinEfecto", Motivo = "Llegó en mal estado y se tira", FechaEmision = "2026-02-12", VuelveMercancia = false,
            Lineas = new[] { new { LineaId = linea, Cantidad = 5m } },
        });
        resp.StatusCode.Should().Be(HttpStatusCode.Created, await resp.Content.ReadAsStringAsync());
        var rect = await resp.Content.ReadFromJsonAsync<JsonElement>();
        rect.GetProperty("vuelveMercancia").GetBoolean().Should().BeFalse();
        (await StockAsync(c, aceite)).Should().Be(90m);

        // Debía 21: se descuentan, y los otros 39,50 son suyos.
        (await PendienteAsync(c, original), await PendienteAsync(c, Id(rect))).Should().Be((0m, -39.50m));
        Avisos(resp).Should().ContainSingle(a => a.Contains("21,00", StringComparison.Ordinal) && a.Contains("39,50", StringComparison.Ordinal) && a.Contains("a favor", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Lo_que_no_se_puede_se_rechaza_sin_gastar_un_numero()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var original = Id(await FacturaAsync(c, cliente, "2026-02-10", Linea(10m, 10m)));
        var ajena = Id(await FacturaAsync(c, await ClienteAsync(c, "Otro SL"), "2026-02-10", Linea(1m, 10m)));
        var linea = Id(L(L(await PropuestaAsync(c, original), "facturas")[0], "lineas")[0]);
        object Dos(params object[] lineas) => new { FacturaIds = new[] { original, ajena }, Metodo = "Diferencias", Causa = "ErrorImporte", FechaEmision = "2026-03-01", Lineas = lineas };

        (await RechazoAsync(c, Diferencias(original, "ErrorImporte", "2026-03-01"))).Should().Be("rectificativa.sin_cambios");
        (await RechazoAsync(c, Diferencias(original, "ErrorImporte", "2026-03-01", new { LineaId = linea, Cantidad = 10m }))).Should().Be("rectificativa.sin_cambios");
        (await RechazoAsync(c, Diferencias(original, "ErrorImporte", "2026-03-01", new { LineaId = linea, Cantidad = -1m }))).Should().Be("rectificativa.cantidad");
        (await RechazoAsync(c, Diferencias(original, "ErrorImporte", "2026-03-01", new { LineaId = Guid.NewGuid(), Cantidad = 1m }))).Should().Be("rectificativa.linea_no_existe");
        (await RechazoAsync(c, Diferencias(original, "ErrorDatosCliente", "2026-03-01", new { LineaId = linea, Cantidad = 1m }))).Should().Be("rectificativa.datos_cliente");
        (await RechazoAsync(c, Diferencias(original, "Otra", "2026-03-01", new { LineaId = linea, Cantidad = 1m }))).Should().Be("rectificativa.sin_motivo");
        (await RechazoAsync(c, Diferencias(original, "ErrorImporte", "2026-02-09", new { LineaId = linea, Cantidad = 1m }))).Should().Be("rectificativa.fecha_anterior");
        (await RechazoAsync(c, Diferencias(Guid.NewGuid(), "ErrorImporte", "2026-03-01"))).Should().Be("factura.no_encontrada");
        (await RechazoAsync(c, Dos(new { LineaId = linea, Cantidad = 1m }))).Should().Be("rectificativa.varios_clientes");
        (await c.GetAsync(new Uri($"/facturas/rectificar/propuesta?ids={original}&ids={ajena}", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await c.PutAsJsonAsync("/parametros/bloqueos", new[] { new { Tipo = "Rectificativa", Fecha = "2026-03-31" } })).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await RechazoAsync(c, Diferencias(original, "ErrorImporte", "2026-03-31", new { LineaId = linea, Cantidad = 1m }))).Should().Be("rectificativa.periodo_bloqueado");

        T(await CrearAsync(c, "/facturas/rectificar", Diferencias(original, "ErrorImporte", "2026-04-01", new { LineaId = linea, Cantidad = 1m })), "numeroCompleto").Should().Be("R2026/000001");

        // Ni las de otra empresa ni quien solo puede mirar.
        var (otra, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await otra.GetAsync(new Uri($"/facturas/rectificar/propuesta?ids={original}", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Dos_correcciones_a_la_vez_de_la_misma_factura_no_quitan_dos_veces_lo_mismo()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var original = Id(await FacturaAsync(c, await ClienteAsync(c), "2026-02-10", Linea(10m, 10m)));
        var linea = Id(L(L(await PropuestaAsync(c, original), "facturas")[0], "lineas")[0]);
        var pedidos = Enumerable.Range(0, 4).Select(_ => c.PostAsJsonAsync("/facturas/rectificar", Diferencias(original, "OperacionSinEfecto", "2026-02-11", new { LineaId = linea, Cantidad = 0m })));
        var estados = (await Task.WhenAll(pedidos)).Select(r => r.StatusCode).ToList();
        estados.Count(e => e == HttpStatusCode.Created).Should().Be(1);
        estados.Count(e => e == HttpStatusCode.BadRequest).Should().Be(3);
        N(L(await PropuestaAsync(c, original), "facturas")[0].GetProperty("importes"), "total").Should().Be(0m);
    }

    [Fact]
    public async Task Un_ticket_se_abona_en_parte_al_precio_con_IVA_que_pago()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var ticket = await CrearAsync(c, "/tickets", new { Lineas = new[] { new { Cantidad = 3m, Descripcion = "Miel", PrecioUnitario = 9.08m, CodigoIva = "IVA10" } } });
        N(ticket, "total").Should().Be(29.97m);
        var linea = Id(L(L(await PropuestaAsync(c, Id(ticket)), "facturas")[0], "lineas")[0]);
        var rect = await CrearAsync(c, "/facturas/rectificar", Diferencias(Id(ticket), "DevolucionMercancia", Ayudas.Hoy.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), new { LineaId = linea, Cantidad = 2m }));
        (T(rect, "codigoTipo"), N(rect, "total")).Should().Be(("R5", -9.99m));
        await CrearAsync(c, "/facturas/rectificar", Diferencias(Id(ticket), "DevolucionMercancia", Ayudas.Hoy.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), new { LineaId = linea, Cantidad = 0m }));
        N(L(await PropuestaAsync(c, Id(ticket)), "facturas")[0].GetProperty("importes"), "total").Should().Be(0m);
    }

    [Fact]
    public async Task El_impuesto_de_los_envases_se_devuelve_con_ellos()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var garrafa = Id(await CrearAsync(c, "/productos", new
        {
            Nombre = "Garrafa", PrecioUnitario = 10m, Tipo = "Bien", CodigoIva = "IVA21", Plastico = new { Clave = "Envase", Kg = 0.5m, KgReciclado = 0m, Regimen = "Sujeto", Fabricado = true },
        }));
        var original = await FacturaAsync(c, await ClienteAsync(c), "2026-02-10", Linea(10m, 10m, garrafa, "Garrafa"));
        L(original, "lineas").Select(l => N(l, "base")).Should().Equal(100m, 2.25m);
        var factura = L(await PropuestaAsync(c, Id(original)), "facturas")[0];
        factura.GetProperty("impuestoPlasticoAparte").GetBoolean().Should().BeTrue();
        var linea = L(factura, "lineas").Should().ContainSingle("el impuesto se calcula solo").Which;

        var rect = await CrearAsync(c, "/facturas/rectificar", Diferencias(Id(original), "DevolucionMercancia", "2026-02-20", new { LineaId = Id(linea), Cantidad = 0m }));
        L(rect, "lineas").Select(l => (N(l, "cantidad"), N(l, "base"))).Should().Equal((-10m, -100m), (-5m, -2.25m));
        N(L(await PropuestaAsync(c, Id(original)), "facturas")[0].GetProperty("importes"), "total").Should().Be(0m);
        var modelo = await LeerAsync(c, "/impuesto-plastico?actividad=Fabricante&ejercicio=2026&periodo=1T");
        modelo.ToString().Should().Contain(T(rect, "numeroCompleto"));
    }

    [Fact]
    public async Task Entera_o_por_diferencias_en_otra_moneda_al_cambio_de_la_original()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c, datos: new { Nombre = "Acme Inc", Pais = "US", RegimenIva = "Exportacion" });
        var original = Id(await CrearAsync(c, "/facturas", new { ClienteId = cliente, FechaEmision = "2026-02-10", Divisa = "USD", Cambio = 1.25m, Lineas = new[] { Linea(10m, 10m, iva: "IVA0") } }));
        var propuesta = await PropuestaAsync(c, original);
        T(propuesta, "divisa").Should().Be("USD");
        var linea = L(L(propuesta, "facturas")[0], "lineas")[0];
        (N(linea, "precioUnitario"), N(linea, "base")).Should().Be((10m, 100m));

        var rect = await CrearAsync(c, "/facturas/rectificar", Diferencias(original, "DevolucionMercancia", "2026-06-20", new { LineaId = Id(linea), Cantidad = 6m }));
        (T(rect, "divisa"), N(rect, "cambio"), N(rect, "total"), N(rect.GetProperty("enDivisa"), "total")).Should().Be(("USD", 1.25m, -32m, -40m));
        N(L(await PropuestaAsync(c, original), "facturas")[0].GetProperty("importes"), "total").Should().Be(60m);
        N(await LeerAsync(c, $"/facturas/{original}/saldo"), "pendiente").Should().Be(48m);
    }

    [Fact]
    public async Task Entera_lleva_tambien_las_lineas_que_no_se_tocan_con_su_coste_y_quien_las_recibio()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var paga = await ClienteAsync(c);
        var tienda = await ClienteAsync(c, "Tienda Centro SL");
        var aceite = await ArticuloAsync(c, "Aceite", 10m);
        var albaran = Id(await CrearAsync(c, "/albaranes-venta", new { ClienteId = tienda, FacturarAId = paga, Fecha = "2026-02-10", Lineas = new[] { new { ProductoId = aceite, Cantidad = 10m } } }));
        var original = Id((await CrearAsync(c, "/albaranes-venta/facturar", new { AlbaranIds = new[] { albaran }, FechaEmision = "2026-02-10" })));
        (await c.PutAsJsonAsync($"/productos/{aceite}", new { PrecioCompra = 6m })).IsSuccessStatusCode.Should().BeTrue();
        var linea = Id(L(L(await PropuestaAsync(c, original), "facturas")[0], "lineas")[0]);

        var rect = await CrearAsync(c, "/facturas/rectificar", new
        {
            FacturaIds = new[] { original }, Metodo = "Sustitucion", Causa = "ErrorImporte", FechaEmision = Ayudas.Hoy.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            Lineas = new object[] { new { Cantidad = 1m, Descripcion = "Portes que faltaban", PrecioUnitario = 5m, CodigoIva = "IVA21" } },
        });
        var lineas = L(rect, "lineas");
        lineas.Select(l => (T(l, "descripcion"), N(l, "cantidad"), N(l, "precioUnitario"))).Should().Equal(("Aceite", 10m, 10m), ("Portes que faltaban", 1m, 5m));
        (N(lineas[0], "costeUnitario"), T(lineas[0], "entregadoANombre"), lineas[0].GetProperty("entregadoAId").GetGuid()).Should().Be((4m, "Tienda Centro SL", tienda));
        T(await LeerAsync(c, $"/facturas/{original}"), "estado").Should().Be("Rectificada");
        L(await LeerAsync(c, $"/facturas/{original}"), "correcciones").Select(x => T(x, "metodo")).Should().Equal("Sustitucion");
        linea.Should().NotBeEmpty();
    }
}
