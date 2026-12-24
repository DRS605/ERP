using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using UglyToad.PdfPig;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Devolver algo en el mostrador: entra en el almacén, se abona en su ticket y sale el dinero de la caja, de una vez.</summary>
public sealed class DevolucionEnMostradorEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public DevolucionEnMostradorEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private static async Task<JsonElement> LeerAsync(HttpClient c, string ruta) => await c.GetFromJsonAsync<JsonElement>(ruta);

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage resp)
    {
        resp.IsSuccessStatusCode.Should().BeTrue("{0}", await resp.Content.ReadAsStringAsync());
        return resp.StatusCode == HttpStatusCode.NoContent ? default : await resp.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<JsonElement> CrearAsync(HttpClient c, string ruta, object cuerpo) => await JsonAsync(await c.PostAsJsonAsync(ruta, cuerpo));

    private static async Task<string> RechazoAsync(HttpClient c, string ruta, object cuerpo, HttpStatusCode estado = HttpStatusCode.BadRequest)
    {
        var resp = await c.PostAsJsonAsync(ruta, cuerpo);
        resp.StatusCode.Should().Be(estado, await resp.Content.ReadAsStringAsync());
        return (await resp.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("codigo").GetString()!;
    }

    private static Guid Id(JsonElement e, string nombre = "id") => e.GetProperty(nombre).GetGuid();

    private static decimal N(JsonElement e, string nombre) => e.GetProperty(nombre).GetDecimal();

    private static string? T(JsonElement e, string nombre) => e.GetProperty(nombre).GetString();

    private static JsonElement[] L(JsonElement e, string? nombre = null) => (nombre is null ? e : e.GetProperty(nombre)).EnumerateArray().ToArray();

    private static async Task<Guid> ClienteAsync(HttpClient c) => Id(await CrearAsync(c, "/clientes",
        new { Nombre = "Bar La Plaza SL", NifFiscal = "B12345674", Calle = "Mayor 1", CodigoPostal = "30001", Poblacion = "Murcia", Provincia = "Murcia" }));

    /// <summary>Un artículo de 12,10 € con diez en la tienda.</summary>
    private static async Task<Guid> ArticuloAsync(HttpClient c)
    {
        var articulo = Id(await CrearAsync(c, "/productos", new { Nombre = "Aceite 1 L", PrecioUnitario = 10m, CodigoIva = "IVA21", Tipo = "Bien", ControlarStock = true }));
        var almacen = Id(await CrearAsync(c, "/inventario/almacenes", new { Codigo = "T1", Nombre = "Tienda" }));
        await CrearAsync(c, "/inventario/entrada", new { ProductoId = articulo, AlmacenId = almacen, Cantidad = 10m });
        return articulo;
    }

    private static Task<JsonElement> VenderAsync(HttpClient c, Guid articulo, decimal cantidad, decimal? pagado = null, Guid? cliente = null, Guid? caja = null, string metodo = "Efectivo") => CrearAsync(c, "/tickets", new
    {
        ClienteId = cliente, CajaId = caja, Lineas = new[] { new { ProductoId = articulo, Cantidad = cantidad } },
        Cobros = pagado == 0m ? [] : new[] { new { Metodo = metodo, Importe = pagado ?? cantidad * 12.10m } },
    });

    private static async Task<Guid> MotivoAsync(HttpClient c) => Id(L(await LeerAsync(c, "/motivos-incidencia")).First(m => m.GetProperty("paraDevoluciones").GetBoolean() && T(m, "destino") == "Almacen"));

    private static async Task<object> TraeAsync(HttpClient c, JsonElement ticket, decimal cantidad, string? metodo = "Efectivo", Guid? caja = null)
    {
        var linea = L(await LeerAsync(c, $"/devoluciones-venta/devolvible?facturaId={Id(ticket)}"), "lineas").Single();
        return new { Lineas = new[] { new { Cantidad = cantidad, FacturaId = Id(linea, "facturaId"), LineaFacturaId = Id(linea, "lineaFacturaId") } }, MotivoId = await MotivoAsync(c), Metodo = metodo, CajaId = caja };
    }

    private static async Task<decimal> HayAsync(HttpClient c, Guid articulo) => N(await LeerAsync(c, $"/inventario/disponibilidad/{articulo}"), "fisicoTotal");

    [Fact]
    public async Task Lo_que_no_es_mercancia_se_dice_y_no_se_devuelve()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var aceite = await ArticuloAsync(c);
        var corte = Id(await CrearAsync(c, "/productos", new { Nombre = "Corte a medida", PrecioUnitario = 5m, CodigoIva = "IVA21" }));
        var ticket = await CrearAsync(c, "/tickets", new
        {
            Lineas = new object[] { new { ProductoId = aceite, Cantidad = 1m }, new { Descripcion = "Papel de regalo", Cantidad = 1m, PrecioConIva = 1.21m, CodigoIva = "IVA21" }, new { ProductoId = corte, Cantidad = 1m } },
            Cobros = new[] { new { Metodo = "Efectivo", Importe = 19.36m } },
        });
        var devolvible = await LeerAsync(c, $"/devoluciones-venta/devolvible?facturaId={Id(ticket)}");
        T(L(devolvible, "lineas").Single(), "descripcion").Should().Be("Aceite 1 L");
        L(devolvible, "sinMercancia").Select(x => x.GetString()).Should().Equal("Papel de regalo", "Corte a medida");
    }

    [Fact]
    public async Task Trae_una_de_tres_y_se_lleva_su_dinero_de_la_caja()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var aceite = await ArticuloAsync(c);
        var caja = Id(await CrearAsync(c, "/cajas", new { Codigo = "01", Nombre = "Tienda", FondoHabitual = 100m, Metodos = new[] { "Efectivo", "Tarjeta" } }));
        await CrearAsync(c, $"/cajas/{caja}/abrir", new { Fondo = 100m });
        var ticket = await VenderAsync(c, aceite, 3m, caja: caja);
        T(L(await LeerAsync(c, $"/tickets/ultimos?texto={Uri.EscapeDataString(T(ticket, "numeroCompleto")!)}")).Single(), "metodos").Should().Be("Efectivo");
        L(await LeerAsync(c, "/tickets/ultimos?texto=nada")).Should().BeEmpty();

        var prevista = await CrearAsync(c, "/tickets/devolucion/prever", await TraeAsync(c, ticket, 1m));
        (N(prevista, "abono"), N(prevista, "descontado"), N(prevista, "aDevolver"), prevista.GetProperty("puedeQuedarAFavor").GetBoolean()).Should().Be((12.10m, 0m, 12.10m, false));

        // Todo lo que puede fallar se mira antes de tocar nada.
        (await RechazoAsync(c, "/tickets/devolucion", await TraeAsync(c, ticket, 1m, metodo: null, caja))).Should().Be("devolucion.sin_devolver");
        (await RechazoAsync(c, "/tickets/devolucion", await TraeAsync(c, ticket, 1m))).Should().Be("caja.sin_elegir");
        (await RechazoAsync(c, "/tickets/devolucion", await TraeAsync(c, ticket, 1m, "Bizum", caja))).Should().Be("caja.metodo_no_admitido");
        (await c.PostAsJsonAsync("/tickets/devolucion", await TraeAsync(c, ticket, 4m, "Efectivo", caja))).IsSuccessStatusCode.Should().BeFalse("solo se llevó tres");
        (await HayAsync(c, aceite)).Should().Be(7m);
        L(await LeerAsync(c, "/devoluciones-venta"), "devoluciones").Should().BeEmpty();

        var hecha = await CrearAsync(c, "/tickets/devolucion", await TraeAsync(c, ticket, 1m, "Efectivo", caja));
        (N(hecha, "abono"), N(hecha, "devuelto"), N(hecha, "aFavor"), hecha.GetProperty("error").ValueKind).Should().Be((12.10m, 12.10m, 0m, JsonValueKind.Null));
        L(hecha, "facturas").Should().BeEmpty();
        (await HayAsync(c, aceite)).Should().Be(8m);
        var abono = await LeerAsync(c, $"/facturas/{Id(L(hecha, "abonos").Single())}");
        (T(abono, "codigoTipo"), N(abono, "total")).Should().Be(("R5", -12.10m));
        N(await LeerAsync(c, $"/facturas/{Id(abono)}/saldo"), "pendiente").Should().Be(0m);
        T(await LeerAsync(c, $"/devoluciones-venta/{Id(hecha, "devolucionId")}"), "estado").Should().Be("Abonada");
        var turno = await LeerAsync(c, $"/cajas/{caja}/turno");
        N(L(turno, "formas").Single(f => T(f, "metodo") == "Efectivo"), "esperado").Should().Be(124.20m, "100 de cambio, 36,30 que entraron y 12,10 que han salido");

        using var papel = PdfDocument.Open(await c.GetByteArrayAsync($"/facturas/{Id(abono)}/pdf?rollo=true"));
        var texto = papel.GetPages().Single().Text;
        texto.Should().Contain(T(ticket, "numeroCompleto")).And.Contain("diferencias").And.Contain("-12,10");
        papel.GetPage(1).Width.Should().BeApproximately(204, 25);

        // Lo que ya se ha devuelto no se devuelve otra vez.
        N(L(await LeerAsync(c, $"/devoluciones-venta/devolvible?facturaId={Id(ticket)}"), "lineas").Single(), "devolvible").Should().Be(2m);
    }

    [Fact]
    public async Task Antes_se_quita_lo_que_debe_y_a_un_cliente_conocido_se_le_puede_dejar_a_favor()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (aceite, bar) = (await ArticuloAsync(c), await ClienteAsync(c));
        var ticket = await VenderAsync(c, aceite, 3m, pagado: 20m, cliente: bar);
        var pide = await TraeAsync(c, ticket, 2m, metodo: null);
        var prevista = await CrearAsync(c, "/tickets/devolucion/prever", pide);
        (N(prevista, "abono"), N(prevista, "descontado"), N(prevista, "aDevolver"), prevista.GetProperty("puedeQuedarAFavor").GetBoolean()).Should().Be((24.20m, 16.30m, 7.90m, true));

        var hecha = await CrearAsync(c, "/tickets/devolucion", pide);
        (N(hecha, "devuelto"), N(hecha, "aFavor")).Should().Be((0m, 7.90m));
        N(await LeerAsync(c, $"/facturas/{Id(ticket)}/saldo"), "pendiente").Should().Be(0m);

        var otra = await CrearAsync(c, "/tickets/devolucion", await TraeAsync(c, ticket, 1m, "Tarjeta"));
        (N(otra, "devuelto"), N(otra, "aFavor")).Should().Be((12.10m, 0m));
        (await HayAsync(c, aceite)).Should().Be(10m);
    }

    [Fact]
    public async Task Si_el_ticket_se_cambio_por_una_factura_sale_tambien_la_que_dice_lo_que_cambia()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (aceite, bar) = (await ArticuloAsync(c), await ClienteAsync(c));
        var ticket = await VenderAsync(c, aceite, 2m);
        var factura = await CrearAsync(c, "/tickets/canje", new { ClienteId = bar, TicketIds = new[] { Id(ticket) } });
        T(L(await LeerAsync(c, $"/tickets/ultimos?texto={Uri.EscapeDataString(T(factura, "numeroCompleto")!)}")).Single(), "numero").Should().Be(T(ticket, "numeroCompleto"), "se busca con el papel que trae");

        var hecha = await CrearAsync(c, "/tickets/devolucion", await TraeAsync(c, ticket, 1m));
        var (abono, segunda) = (L(hecha, "abonos").Single(), L(hecha, "facturas").Single());
        (N(abono, "importe"), N(segunda, "importe"), N(hecha, "devuelto")).Should().Be((-12.10m, -12.10m, 12.10m));
        T(await LeerAsync(c, $"/facturas/{Id(segunda)}"), "clienteNombre").Should().Be("Bar La Plaza SL");
    }

    [Fact]
    public async Task Sin_permiso_de_cobro_no_se_saca_dinero()
    {
        var (jefe, empresa) = await Ayudas.ConEmpresaAsync(_fabrica);
        var aceite = await ArticuloAsync(jefe);
        var ticket = await VenderAsync(jefe, aceite, 1m);
        var email = Ayudas.EmailUnico();
        var invitado = await CrearAsync(jefe, "/usuarios/invitar", new { Email = email, Nombre = "Lee", Rol = "solo_lectura" });
        var lee = _fabrica.CreateClient();
        await JsonAsync(await lee.PostAsJsonAsync("/auth/restablecer", new { Token = T(invitado, "enlaceContrasena"), NuevaContrasena = "contrasena123" }));
        lee.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", T(await CrearAsync(lee, "/auth/login", new { Email = email, Contrasena = "contrasena123" }), "token"));
        lee.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", T(await JsonAsync(await lee.PostAsync(new Uri($"/empresas/{empresa}/seleccionar", UriKind.Relative), null)), "token"));
        var pide = await TraeAsync(jefe, ticket, 1m);
        (await lee.PostAsJsonAsync("/tickets/devolucion", pide)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await lee.PostAsJsonAsync("/tickets/canje", new { TicketIds = new[] { Id(ticket) } })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}
