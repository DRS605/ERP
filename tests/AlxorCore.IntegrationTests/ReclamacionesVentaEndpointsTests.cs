using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using AlxorCore.Documentos.Aplicacion;
using FluentAssertions;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using UglyToad.PdfPig;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Lo que reclaman los clientes: de qué documento es, quién lo lleva, qué se les contesta y con qué se les compensa.</summary>
public sealed class ReclamacionesVentaEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    /// <summary>Un punto rojo en PNG.</summary>
    private const string Foto = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==";

    private readonly FabricaApiPruebas _fabrica;

    public ReclamacionesVentaEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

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

    private static async Task<string> TextoAsync(HttpClient c, string ruta)
    {
        var resp = await c.GetAsync(new Uri(ruta, UriKind.Relative));
        resp.StatusCode.Should().Be(HttpStatusCode.OK, await resp.Content.ReadAsStringAsync());
        using var pdf = PdfDocument.Open(await resp.Content.ReadAsByteArrayAsync());
        return string.Concat(pdf.GetPages().Select(p => p.Text));
    }

    /// <summary>Lo que se reclama de una línea de un albarán.</summary>
    private static object DeAlbaran(JsonElement albaran, decimal cantidad, int linea = 0, decimal? importe = null, string? lote = null) =>
        new { Cantidad = cantidad, AlbaranId = Id(albaran), LineaAlbaranId = Id(L(albaran, "lineas")[linea]), Importe = importe, Lote = lote };

    /// <summary>Lo que se reclama de una línea de una factura o de un ticket.</summary>
    private static object DeFactura(JsonElement factura, decimal cantidad, int linea = 0) => new { Cantidad = cantidad, FacturaId = Id(factura), LineaFacturaId = Id(L(factura, "lineas")[linea]) };

    private static async Task<JsonElement> ReclamarAsync(HttpClient c, string motivo, params object[] lineas) =>
        await CrearAsync(c, "/reclamaciones-venta", new { MotivoId = await MotivoAsync(c, motivo), Descripcion = "Ha llegado mal.", Lineas = lineas });

    private static async Task<JsonElement> VerAsync(HttpClient c, JsonElement reclamacion) => await LeerAsync(c, $"/reclamaciones-venta/{Id(reclamacion)}");

    /// <summary>Se le da la razón y se le compensa así la primera línea.</summary>
    private static async Task<JsonElement> AceptarAsync(HttpClient c, JsonElement reclamacion, string compensacion, decimal cantidad = 0m, decimal importe = 0m) =>
        await CrearAsync(c, $"/reclamaciones-venta/{Id(reclamacion)}/resolver", new
        {
            Acepta = true,
            Respuesta = "Tiene razón.",
            Lineas = new[] { new { LineaId = Id(L(reclamacion, "lineas")[0]), Compensacion = compensacion, Cantidad = cantidad, Importe = importe } },
        });

    private static async Task<JsonElement> AbonarAsync(HttpClient c, JsonElement reclamacion, object? datos = null) => await CrearAsync(c, $"/reclamaciones-venta/{Id(reclamacion)}/abonar", datos ?? new { });

    private static string Ultimo(JsonElement reclamacion) => T(L(reclamacion, "apuntes")[0], "texto")!;

    [Fact]
    public async Task De_lo_facturado_se_le_abona_un_importe_con_una_rectificativa_y_queda_cerrada()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var albaran = await AlbaranAsync(c, cliente, Linea(await ArticuloAsync(c, "Aceite", 10m), 10m));
        var factura = await FacturarAsync(c, albaran);

        // Lo que puede reclamar: lo entregado, en qué factura va y si ya reclamó.
        var puede = await LeerAsync(c, $"/reclamaciones-venta/reclamable?clienteId={cliente}");
        var suya = L(puede, "lineas").Single();
        (T(puede, "clienteNombre"), T(suya, "numero"), N(suya, "cantidad"), N(suya, "base"), L(suya, "facturas").Single().GetString(), L(suya, "reclamaciones").Length).Should()
            .Be(("Bar La Plaza SL", T(albaran, "numeroCompleto"), 10m, 100m, T(factura, "numeroCompleto"), 0));

        var r = await CrearAsync(c, "/reclamaciones-venta", new
        {
            MotivoId = await MotivoAsync(c, "RETRASO"),
            Descripcion = "Llegó dos días tarde y perdió la venta.",
            Canal = "Correo",
            Contacto = "Marta (compras@laplaza.es)",
            Referencia = "INC-77",
            NotasInternas = "Es buen cliente",
            Lineas = new[] { DeAlbaran(albaran, 10m, importe: 20m) },
        });
        (T(r, "numeroCompleto"), T(r, "estado"), T(r, "motivoNombre"), T(r, "canal"), T(r, "clienteNombre"), N(r, "reclamado"), r.GetProperty("contestarAntesDe").GetDateTime()).Should()
            .Be(($"RC{Ayudas.Hoy.Year}/00001", "Abierta", "Retraso en la entrega", "Correo", "Bar La Plaza SL", 20m, Ayudas.Hoy.AddDays(15).ToDateTime(default)));
        L(r, "albaranes").Select(a => T(a, "numero")).Should().Equal(T(albaran, "numeroCompleto"));
        L(r, "facturas").Select(f => T(f, "numero")).Should().Equal(T(factura, "numeroCompleto"));
        T(L(L(await LeerAsync(c, $"/reclamaciones-venta/reclamable?albaranId={Id(albaran)}"), "lineas").Single(), "reclamaciones").Single(), "numero").Should().Be(T(r, "numeroCompleto"));

        // Mientras no se le contesta, el documento es el acuse de recibo; sin las notas de dentro.
        var acuse = await TextoAsync(c, $"/reclamaciones-venta/{Id(r)}/pdf");
        acuse.Should().Contain("INC-77").And.Contain("perdió la venta").And.NotContain("Es buen cliente");
        (await TextoAsync(c, $"/reclamaciones-venta/{Id(r)}/pdf?interna=true")).Should().Contain("Es buen cliente").And.Contain("Alta.");
        (await RechazoAsync(c, $"/reclamaciones-venta/{Id(r)}/abonar", new { })).Should().Be("reclamacion.sin_resolver");

        r = await AceptarAsync(c, r, "Abono", importe: 15m);
        (T(r, "estado"), T(r, "resolucion"), N(r, "reconocido"), N(r, "porCompensar")).Should().Be(("PorCompensar", "EnParte", 15m, 15m));

        var previsto = await CrearAsync(c, $"/reclamaciones-venta/{Id(r)}/abonar/prever", new { });
        L(previsto, "enAlbaranes").Should().BeEmpty();
        N(L(previsto, "rectificativas").Single().GetProperty("prevista").GetProperty("diferencia"), "total").Should().Be(-18.15m);
        var hecha = await AbonarAsync(c, r);
        hecha.GetProperty("error").ValueKind.Should().Be(JsonValueKind.Null);
        var rect = await LeerAsync(c, $"/facturas/{Id(L(hecha, "hechas").Single())}");
        (T(rect, "codigoTipo"), N(rect, "total"), T(rect.GetProperty("rectificacion"), "causa")).Should().Be(("R1", -18.15m, "CambioDePrecio"));
        T(L(rect, "lineas").Single(), "descripcion").Should().Be($"Reclamación {T(r, "numeroCompleto")}: Aceite");
        (await PendienteAsync(c, Id(factura))).Should().Be(102.85m);
        r = hecha.GetProperty("reclamacion");
        (T(r, "estado"), N(r, "porCompensar"), T(L(r, "compensaciones").Single(), "numero")).Should().Be(("Cerrada", 0m, T(rect, "numeroCompleto")));
        Ultimo(r).Should().StartWith("Le abona 15,00").And.EndWith($"con la {T(rect, "numeroCompleto")}.");
        (await TextoAsync(c, $"/reclamaciones-venta/{Id(r)}/pdf")).Should().Contain("Tiene razón.").And.Contain(T(rect, "numeroCompleto"));

        // Desde cualquiera de los documentos se ve por dónde ha pasado.
        foreach (var (tipo, id) in new[] { ("Albaran", Id(albaran)), ("Reclamacion", Id(r)), ("Factura", Id(factura)), ("Rectificativa", Id(rect)) })
        {
            var traza = (await LeerAsync(c, $"/ventas/traza?tipo={tipo}&id={id}")).EnumerateArray().ToList();
            traza.Select(d => T(d, "tipo")).Should().Equal("Albaran", "Factura", "Reclamacion", "Rectificativa");
            T(traza[2], "estado").Should().Be("Cerrada");
        }

        // Con algo compensado ni se anula ni se compensa otra vez.
        (await RechazoAsync(c, $"/reclamaciones-venta/{Id(r)}/anular", new { Motivo = "Error" }, HttpStatusCode.Conflict)).Should().Be("reclamacion.compensada");
        (await RechazoAsync(c, $"/reclamaciones-venta/{Id(r)}/abonar", new { })).Should().Be("reclamacion.nada_que_compensar");
    }

    [Fact]
    public async Task Lo_que_aun_no_se_ha_facturado_se_descuenta_en_su_albaran()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var albaran = await AlbaranAsync(c, cliente, Linea(await ArticuloAsync(c, "Aceite", 10m), 10m));
        var r = await AceptarAsync(c, await ReclamarAsync(c, "PRECIO", DeAlbaran(albaran, 10m)), "Abono", importe: 12m);
        T(L(await CrearAsync(c, $"/reclamaciones-venta/{Id(r)}/abonar/prever", new { }), "enAlbaranes").Single(), "numero").Should().Be(T(albaran, "numeroCompleto"));

        var hecha = await AbonarAsync(c, r);
        (T(L(hecha, "hechas").Single(), "documento"), T(hecha.GetProperty("reclamacion"), "estado")).Should().Be(("AbonoEnAlbaran", "Cerrada"));
        albaran = await AlbaranAsync(c, Id(albaran));
        var abono = L(albaran, "cargos").Single();
        (T(abono, "concepto"), N(abono, "valor"), abono.GetProperty("esAbono").GetBoolean()).Should().Be(($"Reclamación {T(r, "numeroCompleto")}: Aceite", 12m, true));

        // El abono se deja o se quita entero: a medias no se sabría cuánto se le ha compensado.
        object Con(params object[] cargos) => new { Lineas = new[] { new { Id = Id(L(albaran, "lineas")[0]), Cantidad = 10m, PrecioUnitario = 10m } }, Cargos = cargos };
        (await RechazoAsync(await c.PutAsJsonAsync($"/albaranes-venta/{Id(albaran)}", Con(new { Concepto = T(abono, "concepto"), Valor = 5m, CodigoIva = "IVA21", EsAbono = true })), HttpStatusCode.Conflict)).Should()
            .Be("albaranventa.abono_de_reclamacion");
        await JsonAsync(await c.PutAsJsonAsync($"/albaranes-venta/{Id(albaran)}", Con()));
        r = await VerAsync(c, r);
        (T(r, "estado"), N(r, "porCompensar"), L(r, "compensaciones").Length).Should().Be(("PorCompensar", 12m, 0));

        // Se le vuelve a abonar, y va con él a la factura.
        await AbonarAsync(c, r);
        var factura = await FacturarAsync(c, albaran);
        N(factura, "total").Should().Be(106.48m);
        T(await VerAsync(c, r), "estado").Should().Be("Cerrada");
    }

    [Fact]
    public async Task Lo_facturado_en_varias_veces_se_abona_empezando_por_la_ultima_factura()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var aceite = await ArticuloAsync(c, "Aceite", 10m);
        var albaran = await AlbaranAsync(c, cliente, Linea(aceite, 10m));
        var primera = await FacturarAsync(c, albaran, 6m);
        var r = await AceptarAsync(c, await ReclamarAsync(c, "PRECIO", DeAlbaran(albaran, 10m)), "Abono", importe: 70m);

        // De los 70 €, 60 van en la factura; por el resto hay que esperar a que se facture.
        (await RechazoAsync(c, $"/reclamaciones-venta/{Id(r)}/abonar", new { }, HttpStatusCode.Conflict)).Should().Be("reclamacion.facturado_en_parte");
        var segunda = await FacturarAsync(c, albaran);
        var hecha = L(await AbonarAsync(c, r), "hechas").Single();
        var rect = await LeerAsync(c, $"/facturas/{Id(hecha)}");
        L(rect, "lineas").Select(l => (T(l, "descripcion"), N(l, "base"))).Should().BeEquivalentTo([($"Reclamación {T(r, "numeroCompleto")}: Aceite", -40m), ($"Reclamación {T(r, "numeroCompleto")}: Aceite", -30m)]);
        (await PendienteAsync(c, Id(primera)), await PendienteAsync(c, Id(segunda)), await PendienteAsync(c, Id(rect))).Should().Be((36.30m, 0m, 0m));
        L(await VerAsync(c, r), "facturas").Select(f => T(f, "numero")).Should().BeEquivalentTo([T(primera, "numeroCompleto"), T(segunda, "numeroCompleto")]);

        // Lo que no se va a cobrar no se abona.
        var gratis = await AlbaranAsync(c, cliente, Linea(aceite, 1m));
        var suya = await AceptarAsync(c, await ReclamarAsync(c, "PRECIO", DeAlbaran(gratis, 1m)), "Abono", importe: 1m);
        (await c.PostAsJsonAsync($"/albaranes-venta/{Id(gratis)}/cerrar", new { Motivo = "Muestra" })).IsSuccessStatusCode.Should().BeTrue();
        (await RechazoAsync(c, $"/reclamaciones-venta/{Id(suya)}/abonar", new { }, HttpStatusCode.Conflict)).Should().Be("reclamacion.no_se_cobro");
    }

    [Fact]
    public async Task Lo_que_se_repone_sale_del_almacen_sin_cobrarse_y_si_se_anula_vuelve_a_faltar()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var aceite = await ArticuloAsync(c, "Aceite", 10m);
        var albaran = await AlbaranAsync(c, cliente, Linea(aceite, 10m));
        await FacturarAsync(c, albaran);
        var r = await AceptarAsync(c, await ReclamarAsync(c, "ROTURA", DeAlbaran(albaran, 3m)), "Reposicion", 3m);
        (await StockAsync(c, aceite)).Should().Be(90m);
        (await RechazoAsync(c, $"/reclamaciones-venta/{Id(r)}/reponer", new { Lineas = new[] { new { LineaId = Id(L(r, "lineas")[0]), Cantidad = 4m } } })).Should().Be("reclamacion.compensa_de_mas");
        (await RechazoAsync(c, $"/reclamaciones-venta/{Id(r)}/abonar", new { })).Should().Be("reclamacion.nada_que_abonar");

        // En dos veces: al faltar algo sigue por compensar.
        var primera = await CrearAsync(c, $"/reclamaciones-venta/{Id(r)}/reponer", new { Lineas = new[] { new { LineaId = Id(L(r, "lineas")[0]), Cantidad = 1m } } });
        (T(primera.GetProperty("reclamacion"), "estado"), N(L(primera.GetProperty("reclamacion"), "lineas")[0], "cantidadPendiente")).Should().Be(("PorCompensar", 2m));
        var segunda = await CrearAsync(c, $"/reclamaciones-venta/{Id(r)}/reponer", new { });
        T(segunda.GetProperty("reclamacion"), "estado").Should().Be("Cerrada");
        (await StockAsync(c, aceite)).Should().Be(87m);

        // El albarán no se factura, ni se puede reabrir para facturarlo.
        var repuesto = await AlbaranAsync(c, Id(L(segunda, "hechas").Single()));
        (T(repuesto, "estado"), N(L(repuesto, "lineas").Single(), "cantidad"), L(repuesto, "lineas").Single().GetProperty("precioUnitario").ValueKind).Should().Be(("SinFactura", 2m, JsonValueKind.Null));
        T(repuesto, "observaciones").Should().Contain(T(r, "numeroCompleto"));
        (await RechazoAsync(await c.PostAsJsonAsync($"/albaranes-venta/{Id(repuesto)}/reabrir", new { }), HttpStatusCode.Conflict)).Should().Be("albaranventa.de_reclamacion");

        (await LeerAsync(c, $"/ventas/traza?tipo=Reclamacion&id={Id(r)}")).EnumerateArray().Select(d => T(d, "tipo")).Should().Equal("Albaran", "Albaran", "Albaran", "Factura", "Reclamacion");

        (await c.PostAsJsonAsync($"/albaranes-venta/{Id(repuesto)}/anular", new { Motivo = "No se llegó a mandar" })).IsSuccessStatusCode.Should().BeTrue();
        r = await VerAsync(c, r);
        (T(r, "estado"), N(L(r, "lineas")[0], "cantidadPendiente"), L(r, "compensaciones").Length, await StockAsync(c, aceite)).Should().Be(("PorCompensar", 2m, 1, 89m));
        Ultimo(r).Should().Contain(T(repuesto, "numeroCompleto"));
    }

    [Fact]
    public async Task Lo_que_se_le_quita_va_con_una_devolucion_que_compensa_la_reclamacion()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var (aceite, queso) = (await ArticuloAsync(c, "Aceite", 10m), await ArticuloAsync(c, "Queso", 5m));
        var albaran = await AlbaranAsync(c, cliente, Linea(aceite, 10m), Linea(queso, 4m));
        var factura = await FacturarAsync(c, albaran);
        var r = await ReclamarAsync(c, "FALTA", DeAlbaran(albaran, 2m));
        r.GetProperty("esFalta").GetBoolean().Should().BeTrue();
        r = await AceptarAsync(c, r, "Devolucion", 2m);

        object Devuelve(int linea, decimal cantidad, string destino = "NoVuelve") =>
            new { ReclamacionId = Id(r), Lineas = new[] { new { Cantidad = cantidad, AlbaranId = Id(albaran), LineaAlbaranId = Id(L(albaran, "lineas")[linea]), Destino = destino } }, Recibida = true };
        (await RechazoAsync(c, "/devoluciones-venta", Devuelve(1, 1m))).Should().Be("devolucion.no_es_lo_reclamado");

        // Le faltaban: no entra nada en el almacén, y esa parte de la venta queda sin efecto.
        var dv = await CrearAsync(c, "/devoluciones-venta", Devuelve(0, 2m));
        (T(dv, "numeroCompleto"), T(dv, "motivoNombre"), T(dv, "estado"), T(dv.GetProperty("reclamacion"), "numero"), await StockAsync(c, aceite)).Should()
            .Be(($"DV{Ayudas.Hoy.Year}/00001", "Falta de mercancía", "PorAbonar", T(r, "numeroCompleto"), 90m));
        (T(await VerAsync(c, r), "estado"), T(L(await VerAsync(c, r), "compensaciones").Single(), "documento")).Should().Be(("Cerrada", "Devolucion"));
        var abonada = await CrearAsync(c, $"/devoluciones-venta/{Id(dv)}/abonar", new { });
        var rect = await LeerAsync(c, $"/facturas/{Id(L(abonada, "abonos").Single())}");
        (T(rect.GetProperty("rectificacion"), "causa"), N(rect, "total")).Should().Be(("OperacionSinEfecto", -24.20m));
        (await PendienteAsync(c, Id(factura))).Should().Be(121m);
        (await RechazoAsync(c, "/devoluciones-venta", Devuelve(0, 1m))).Should().Be("reclamacion.nada_que_compensar");

        // Si la devolución se anula, vuelve a faltar.
        var otra = await AceptarAsync(c, await ReclamarAsync(c, "DEFECTO", DeAlbaran(albaran, 4m, 1)), "Devolucion", 4m);
        var suya = await CrearAsync(c, "/devoluciones-venta", new { ReclamacionId = Id(otra), Lineas = new[] { new { Cantidad = 4m, AlbaranId = Id(albaran), LineaAlbaranId = Id(L(albaran, "lineas")[1]) } } });
        T(await VerAsync(c, otra), "estado").Should().Be("Cerrada");
        await CrearAsync(c, $"/devoluciones-venta/{Id(suya)}/anular", new { Motivo = "Al final se lo queda" });
        (T(await VerAsync(c, otra), "estado"), N(await VerAsync(c, otra), "porCompensar")).Should().Be(("PorCompensar", 20m));
    }

    [Fact]
    public async Task Se_le_contesta_que_no_se_reabre_se_cierra_sin_compensar_y_se_anula()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var albaran = await AlbaranAsync(c, cliente, Linea(await ArticuloAsync(c, "Aceite", 10m), 10m));

        // Sin decir de qué línea: se le contesta, y no hay qué compensarle.
        var general = await CrearAsync(c, "/reclamaciones-venta", new { ClienteId = cliente, MotivoId = await MotivoAsync(c, "RETRASO"), Descripcion = "El repartidor fue maleducado.", SinPlazo = true });
        general.GetProperty("contestarAntesDe").ValueKind.Should().Be(JsonValueKind.Null);
        T(await CrearAsync(c, $"/reclamaciones-venta/{Id(general)}/resolver", new { Acepta = true, Respuesta = "Lo sentimos, hemos hablado con él." }), "estado").Should().Be("Cerrada");

        var r = await ReclamarAsync(c, "ROTURA", DeAlbaran(albaran, 2m));
        T(await CrearAsync(c, $"/reclamaciones-venta/{Id(r)}/estudiar", new { }), "estado").Should().Be("EnEstudio");
        Ultimo(await CrearAsync(c, $"/reclamaciones-venta/{Id(r)}/apuntes", new { Texto = "Llamo al transportista." })).Should().Be("Llamo al transportista.");
        (await RechazoAsync(c, $"/reclamaciones-venta/{Id(r)}/resolver", new { Acepta = false })).Should().Be("reclamacion.sin_respuesta");
        var no = await CrearAsync(c, $"/reclamaciones-venta/{Id(r)}/resolver", new { Acepta = false, Respuesta = "Se firmó sin reparos." });
        (T(no, "estado"), T(no, "resolucion"), N(no, "porCompensar")).Should().Be(("Rechazada", "Rechazada", 0m));

        // Contestada, ya no se cambia lo que reclama, pero sí sus notas.
        (await RechazoAsync(await c.PutAsJsonAsync($"/reclamaciones-venta/{Id(r)}", new { Descripcion = "Otra cosa" }), HttpStatusCode.Conflict)).Should().Be("reclamacion.resuelta");
        T(await JsonAsync(await c.PutAsJsonAsync($"/reclamaciones-venta/{Id(r)}", new { NotasInternas = "Guardar el albarán firmado" })), "notasInternas").Should().Be("Guardar el albarán firmado");

        T(await CrearAsync(c, $"/reclamaciones-venta/{Id(r)}/reabrir", new { }), "estado").Should().Be("EnEstudio");
        r = await AceptarAsync(c, r, "Abono", importe: 20m);
        (await RechazoAsync(c, $"/reclamaciones-venta/{Id(r)}/cerrar", new { })).Should().Be("reclamacion.sin_motivo");
        T(await CrearAsync(c, $"/reclamaciones-venta/{Id(r)}/cerrar", new { Motivo = "Renuncia al abono" }), "estado").Should().Be("Cerrada");

        var otra = await ReclamarAsync(c, "ROTURA", DeAlbaran(albaran, 1m));
        T(await CrearAsync(c, $"/reclamaciones-venta/{Id(otra)}/anular", new { Motivo = "Era de otro cliente" }), "estado").Should().Be("Anulada");
        (await RechazoAsync(c, $"/reclamaciones-venta/{Id(otra)}/reabrir", new { }, HttpStatusCode.Conflict)).Should().Be("reclamacion.anulada");

        // La lista y el resumen cuentan lo que hay; las anuladas no suman.
        var lista = L(await LeerAsync(c, "/reclamaciones-venta"), "reclamaciones");
        lista.Select(x => T(x, "estado")).Should().BeEquivalentTo(["Anulada", "Cerrada", "Cerrada"]);
        L(await LeerAsync(c, "/reclamaciones-venta?texto=maleducado"), "reclamaciones").Should().ContainSingle();
        L(await LeerAsync(c, "/reclamaciones-venta?pendientes=true"), "reclamaciones").Should().BeEmpty();
        L(await LeerAsync(c, $"/reclamaciones-venta?albaranId={Id(albaran)}"), "reclamaciones").Should().HaveCount(2);
        var total = (await LeerAsync(c, "/reclamaciones-venta/resumen?por=Motivo")).GetProperty("total");
        (total.GetProperty("total").GetInt32(), total.GetProperty("aceptadas").GetInt32(), N(total, "reclamado"), N(total, "reconocido")).Should().Be((2, 2, 20m, 20m));
        foreach (var por in new[] { "Motivo", "Cliente", "Articulo", "Responsable", "Mes" })
        {
            L(await LeerAsync(c, $"/reclamaciones-venta/resumen?por={por}"), "grupos").Should().NotBeEmpty(por);
        }

        (await TextoAsync(c, "/reclamaciones-venta/lista.pdf")).Should().Contain(T(r, "numeroCompleto"));
        (await TextoAsync(c, "/reclamaciones-venta/resumen.pdf?por=Cliente")).Should().Contain("Bar La Plaza SL");
        (await c.GetStringAsync("/reclamaciones-venta/lista.csv")).Should().Contain(T(r, "numeroCompleto"));
        (await c.GetStringAsync("/reclamaciones-venta/resumen.csv?por=Articulo")).Should().Contain("Aceite");
    }

    [Fact]
    public async Task No_se_apunta_una_reclamacion_que_no_puede_ser()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (cliente, otro, aceite) = (await ClienteAsync(c), await ClienteAsync(c, "Hotel Sol SL"), await ArticuloAsync(c, "Aceite", 10m));
        var (suyo, ajeno) = (await AlbaranAsync(c, cliente, Linea(aceite, 10m)), await AlbaranAsync(c, otro, Linea(aceite, 1m)));
        var motivo = await MotivoAsync(c, "ROTURA");
        async Task<string> Con(object datos) => await RechazoAsync(c, "/reclamaciones-venta", datos);

        (await Con(new { ClienteId = cliente, Descripcion = "x" })).Should().Be("reclamacion.sin_motivo");
        (await Con(new { ClienteId = cliente, MotivoId = Guid.NewGuid(), Descripcion = "x" })).Should().Be("motivo_incidencia.no_encontrado");
        (await Con(new { ClienteId = cliente, MotivoId = await MotivoAsync(c, "ENVASES"), Descripcion = "x" })).Should().Be("motivo_incidencia.no_vale");
        (await Con(new { MotivoId = motivo, Descripcion = "x" })).Should().Be("reclamacion.sin_origen");
        (await Con(new { ClienteId = cliente, MotivoId = motivo })).Should().Be("reclamacion.sin_descripcion");
        (await Con(new { MotivoId = motivo, Descripcion = "x", Lineas = new[] { DeAlbaran(suyo, 11m) } })).Should().Be("reclamacion.cantidad");
        (await Con(new { MotivoId = motivo, Descripcion = "x", Lineas = new[] { DeAlbaran(suyo, 1m, importe: 100.01m) } })).Should().Be("reclamacion.importe");
        (await Con(new { MotivoId = motivo, Descripcion = "x", Lineas = new[] { DeAlbaran(suyo, 1m), DeAlbaran(ajeno, 1m) } })).Should().Be("reclamacion.varios_clientes");
        (await Con(new { ClienteId = otro, MotivoId = motivo, Descripcion = "x", Lineas = new[] { DeAlbaran(suyo, 1m) } })).Should().Be("reclamacion.varios_clientes");
        (await Con(new { MotivoId = motivo, Descripcion = "x", Lineas = new[] { new { Cantidad = 1m, AlbaranId = Id(suyo), LineaAlbaranId = Guid.NewGuid() } } })).Should().Be("reclamacion.linea_desconocida");
        (await Con(new { MotivoId = motivo, Descripcion = "x", Fecha = Ayudas.Hoy.AddDays(1), Lineas = new[] { DeAlbaran(suyo, 1m) } })).Should().Be("reclamacion.fecha_futura");
        (await Con(new { MotivoId = motivo, Descripcion = "x", Fecha = Ayudas.Hoy.AddDays(-1), Lineas = new[] { DeAlbaran(suyo, 1m) } })).Should().Be("reclamacion.fecha");
        (await Con(new { MotivoId = motivo, Descripcion = "x", ResponsableId = Guid.NewGuid(), Lineas = new[] { DeAlbaran(suyo, 1m) } })).Should().Be("reclamacion.responsable");

        // Nada de eso ha gastado un número.
        T(await ReclamarAsync(c, "ROTURA", DeAlbaran(suyo, 1m)), "numeroCompleto").Should().EndWith("/00001");
        (await RechazoAsync(await c.GetAsync(new Uri($"/reclamaciones-venta/{Guid.NewGuid()}", UriKind.Relative)), HttpStatusCode.NotFound)).Should().Be("reclamacion.no_encontrada");
    }

    [Fact]
    public async Task Un_ticket_se_reclama_como_una_factura_y_solo_se_le_puede_abonar_o_quitar()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var aceite = await ArticuloAsync(c, "Aceite", 10m);
        var ticket = await CrearAsync(c, "/tickets", new { Lineas = new[] { new { ProductoId = aceite, Descripcion = "Aceite", Cantidad = 2m, PrecioUnitario = 10m, CodigoIva = "IVA21" } } });
        L(await LeerAsync(c, $"/reclamaciones-venta/reclamable?facturaId={Id(ticket)}"), "lineas").Single().GetProperty("esTicket").GetBoolean().Should().BeTrue();
        var r = await ReclamarAsync(c, "ROTURA", DeFactura(ticket, 1m));
        (await RechazoAsync(c, $"/reclamaciones-venta/{Id(r)}/resolver", new { Acepta = true, Respuesta = "Sí", Lineas = new[] { new { LineaId = Id(L(r, "lineas")[0]), Compensacion = "Reposicion", Cantidad = 1m } } }))
            .Should().Be("reclamacion.sin_cliente");
        var hecha = await AbonarAsync(c, await AceptarAsync(c, r, "Abono", importe: 5m));
        N(await LeerAsync(c, $"/facturas/{Id(L(hecha, "hechas").Single())}"), "total").Should().Be(-6.05m);
    }

    [Fact]
    public async Task Quien_la_lleva_recibe_un_aviso_y_quien_solo_lee_no_la_cambia()
    {
        var (c, empresa) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        async Task<HttpClient> EntraAsync(string nombre, string rol)
        {
            var email = Ayudas.EmailUnico();
            var invitado = await CrearAsync(c, "/usuarios/invitar", new { Email = email, Nombre = nombre, Rol = rol });
            var suyo = _fabrica.CreateClient();
            await JsonAsync(await suyo.PostAsJsonAsync("/auth/restablecer", new { Token = T(invitado, "enlaceContrasena"), NuevaContrasena = "contrasena123" }));
            suyo.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", T(await CrearAsync(suyo, "/auth/login", new { Email = email, Contrasena = "contrasena123" }), "token"));
            suyo.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", T(await JsonAsync(await suyo.PostAsync(new Uri($"/empresas/{empresa}/seleccionar", UriKind.Relative), null)), "token"));
            return suyo;
        }

        var lee = await EntraAsync("Lucía", "solo_lectura");
        var lucia = L(await LeerAsync(c, "/reclamaciones-venta/opciones"), "responsables").Single(u => T(u, "nombre") == "Lucía");
        var r = await CrearAsync(c, "/reclamaciones-venta", new { ClienteId = cliente, MotivoId = await MotivoAsync(c, "RETRASO"), Descripcion = "Siempre llegan tarde.", ResponsableId = Id(lucia) });
        T(r, "responsableNombre").Should().Be("Lucía");
        (await LeerAsync(c, "/reclamaciones-venta/opciones")).GetProperty("diasParaContestar").GetInt32().Should().Be(15);
        var aviso = (await LeerAsync(lee, "/avisos?buzon=recibidos")).EnumerateArray().Single();
        (T(aviso, "asunto"), T(aviso, "refRuta")).Should().Be(($"Reclamación {T(r, "numeroCompleto")} de Bar La Plaza SL", $"/reclamaciones/{Id(r)}"));

        // Se la queda quien la cambia: a sí mismo no se avisa, y se le puede quitar.
        var yo = L(await LeerAsync(c, "/reclamaciones-venta/opciones"), "responsables").Single(u => T(u, "nombre") != "Lucía");
        T(await JsonAsync(await c.PutAsJsonAsync($"/reclamaciones-venta/{Id(r)}", new { ResponsableId = Id(yo) })), "responsableNombre").Should().Be(T(yo, "nombre"));
        L(await LeerAsync(c, $"/reclamaciones-venta?responsableId={Id(yo)}"), "reclamaciones").Should().ContainSingle();
        (await JsonAsync(await c.PutAsJsonAsync($"/reclamaciones-venta/{Id(r)}", new { ResponsableId = Guid.Empty }))).GetProperty("responsableId").ValueKind.Should().Be(JsonValueKind.Null);
        (await LeerAsync(c, "/avisos?buzon=recibidos")).EnumerateArray().Should().BeEmpty();

        T(await VerAsync(lee, r), "estado").Should().Be("Abierta");
        (await lee.PostAsJsonAsync($"/reclamaciones-venta/{Id(r)}/estudiar", new { })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var (ajena, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await RechazoAsync(await ajena.GetAsync(new Uri($"/reclamaciones-venta/{Id(r)}", UriKind.Relative)), HttpStatusCode.NotFound)).Should().Be("reclamacion.no_encontrada");
    }

    [Fact]
    public async Task Las_fotos_se_guardan_con_ella_y_van_en_su_documento()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var r = await CrearAsync(c, "/reclamaciones-venta", new { ClienteId = await ClienteAsync(c), MotivoId = await MotivoAsync(c, "ROTURA"), Descripcion = "Vino abollado." });
        var sinFoto = (await c.GetByteArrayAsync($"/reclamaciones-venta/{Id(r)}/pdf")).Length;
        async Task<JsonElement> AdjuntarAsync(string nombre, string contenido) => await CrearAsync(c, $"/reclamaciones-venta/{Id(r)}/adjuntos", new { Nombre = nombre, Contenido = contenido });

        await AdjuntarAsync("palé.png", $"data:image/png;base64,{Foto}");
        r = await AdjuntarAsync("firmado.pdf", Convert.ToBase64String("%PDF-1.7 roto"u8));
        L(r, "adjuntos").Select(a => (T(a, "nombre"), T(a, "tipo"))).Should().BeEquivalentTo([("palé.png", "image/png"), ("firmado.pdf", "application/pdf")]);
        var foto = L(r, "adjuntos").Single(a => T(a, "nombre") == "palé.png");
        var bajada = await c.GetAsync(new Uri($"/reclamaciones-venta/{Id(r)}/adjuntos/{Id(foto)}", UriKind.Relative));
        (bajada.Content.Headers.ContentType!.MediaType, Convert.ToBase64String(await bajada.Content.ReadAsByteArrayAsync())).Should().Be(("image/png", Foto));

        var conFoto = await c.GetByteArrayAsync($"/reclamaciones-venta/{Id(r)}/pdf");
        conFoto.Length.Should().BeGreaterThan(sinFoto);
        using (var pdf = PdfDocument.Open(conFoto))
        {
            pdf.GetPages().Sum(p => p.NumberOfImages).Should().BeGreaterThan(0);
        }

        // Una foto que no se puede leer no impide sacar el documento.
        await AdjuntarAsync("rota.jpg", Convert.ToBase64String([0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3]));
        (await TextoAsync(c, $"/reclamaciones-venta/{Id(r)}/pdf")).Should().Contain("Vino abollado.");

        (await RechazoAsync(c, $"/reclamaciones-venta/{Id(r)}/adjuntos", new { Nombre = "x.exe", Contenido = Convert.ToBase64String("MZ..."u8) })).Should().Be("reclamacion.adjunto_formato");
        r = await JsonAsync(await c.DeleteAsync(new Uri($"/reclamaciones-venta/{Id(r)}/adjuntos/{Id(foto)}", UriKind.Relative)));
        L(r, "adjuntos").Should().HaveCount(2);
        (await RechazoAsync(await c.GetAsync(new Uri($"/reclamaciones-venta/{Id(r)}/adjuntos/{Id(foto)}", UriKind.Relative)), HttpStatusCode.NotFound)).Should().Be("reclamacion.adjunto_no_encontrado");
        for (var i = 2; i < 10; i++)
        {
            await AdjuntarAsync($"{i}.png", Foto);
        }

        (await RechazoAsync(c, $"/reclamaciones-venta/{Id(r)}/adjuntos", new { Nombre = "11.png", Contenido = Foto })).Should().Be("reclamacion.adjuntos");
    }

    [Fact]
    public async Task La_respuesta_se_envia_en_el_idioma_del_cliente_a_quien_reclamo_y_consta()
    {
        var correo = new CorreoCapturado();
        using var fabrica = _fabrica.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddScoped<IServicioCorreo>(_ => correo)));
        var (c, _) = await Ayudas.ConEmpresaAsync(fabrica);
        var cliente = await ClienteAsync(c, datos: new { Nombre = "London Food Ltd", NifFiscal = Ayudas.GenerarNif(), Email = "general@londonfood.co.uk", Idioma = "en" });
        var r = await CrearAsync(c, "/reclamaciones-venta", new { ClienteId = cliente, MotivoId = await MotivoAsync(c, "RETRASO"), Descripcion = "Late again.", Contacto = "Anne <anne@londonfood.co.uk>" });

        var destinatarios = (await LeerAsync(c, $"/reclamaciones-venta/{Id(r)}/destinatarios")).EnumerateArray().ToList();
        destinatarios.Where(d => d.GetProperty("recomendado").GetBoolean()).Select(d => T(d, "email")).Should().Equal("anne@londonfood.co.uk");
        (await c.PostAsJsonAsync($"/reclamaciones-venta/{Id(r)}/enviar", new { })).StatusCode.Should().Be(HttpStatusCode.NoContent);
        var mensaje = correo.Mensajes.Single();
        mensaje.Para.Should().Be("anne@londonfood.co.uk");
        mensaje.Asunto.Should().Contain(T(r, "numeroCompleto")).And.Contain("Complaint");
        mensaje.Adjunto.Should().NotBeEmpty();
        Ultimo(await VerAsync(c, r)).Should().Contain("anne@londonfood.co.uk");
        (await RechazoAsync(c, $"/reclamaciones-venta/{Id(r)}/enviar", new { Email = "esto no es" })).Should().Be("correo.destinatario_invalido");
        (await TextoAsync(c, $"/reclamaciones-venta/{Id(r)}/pdf")).Should().Contain("Late again.").And.NotContain("Reclamación");
        (await TextoAsync(c, $"/reclamaciones-venta/{Id(r)}/pdf?idioma=es")).ToUpperInvariant().Should().Contain("RECLAMACIÓN");
    }

    [Fact]
    public async Task La_que_se_pasa_de_plazo_se_marca_y_su_acuse_no_promete_un_dia_que_ya_ha_pasado()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var motivo = await MotivoAsync(c, "RETRASO");
        async Task<JsonElement> Reclamacion(object datos) => await CrearAsync(c, "/reclamaciones-venta", datos);
        var pasada = await Reclamacion(new { ClienteId = cliente, MotivoId = motivo, Descripcion = "Nadie contesta.", Fecha = Ayudas.Hoy.AddDays(-5), ContestarAntesDe = Ayudas.Hoy.AddDays(-1) });
        var enPlazo = await Reclamacion(new { ClienteId = cliente, MotivoId = motivo, Descripcion = "Llegó tarde.", Fecha = Ayudas.Hoy.AddDays(-5), ContestarAntesDe = Ayudas.Hoy });
        var sinPlazo = await Reclamacion(new { ClienteId = cliente, MotivoId = motivo, Descripcion = "Sin prisa.", SinPlazo = true });

        (pasada.GetProperty("vencida").GetBoolean(), enPlazo.GetProperty("vencida").GetBoolean(), sinPlazo.GetProperty("vencida").GetBoolean()).Should().Be((true, false, false));
        L(await LeerAsync(c, "/reclamaciones-venta?vencidas=true"), "reclamaciones").Select(x => T(x, "numeroCompleto")).Should().Equal(T(pasada, "numeroCompleto"));
        (await TextoAsync(c, $"/reclamaciones-venta/{Id(enPlazo)}/pdf")).Should().Contain("Le contestaremos antes del");
        (await TextoAsync(c, $"/reclamaciones-venta/{Id(pasada)}/pdf")).Should().Contain("la estamos estudiando").And.NotContain("Le contestaremos antes del");
        (await TextoAsync(c, $"/reclamaciones-venta/{Id(sinPlazo)}/pdf")).Should().Contain("la estamos estudiando").And.NotContain("Le contestaremos antes del");

        // Contestada, ya no está fuera de plazo.
        await CrearAsync(c, $"/reclamaciones-venta/{Id(pasada)}/resolver", new { Acepta = false, Respuesta = "Se entregó el día acordado." });
        L(await LeerAsync(c, "/reclamaciones-venta?vencidas=true"), "reclamaciones").Should().BeEmpty();
    }

    private sealed class CorreoCapturado : IServicioCorreo
    {
        public List<MensajeCorreo> Mensajes { get; } = [];

        public Task EnviarAsync(MensajeCorreo mensaje, CancellationToken ct = default)
        {
            Mensajes.Add(mensaje);
            return Task.CompletedTask;
        }
    }
}
