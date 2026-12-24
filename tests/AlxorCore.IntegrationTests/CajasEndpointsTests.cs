using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using UglyToad.PdfPig;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Las cajas del mostrador: su ficha, abrirlas, cobrar en ellas, lo que entra y sale, cerrarlas contando y sus cierres.</summary>
public sealed class CajasEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public CajasEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private static async Task<JsonElement> LeerAsync(HttpClient c, string ruta) => await c.GetFromJsonAsync<JsonElement>(ruta);

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage resp)
    {
        resp.IsSuccessStatusCode.Should().BeTrue("{0}", await resp.Content.ReadAsStringAsync());
        return resp.StatusCode == HttpStatusCode.NoContent ? default : await resp.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<JsonElement> CrearAsync(HttpClient c, string ruta, object cuerpo) => await JsonAsync(await c.PostAsJsonAsync(ruta, cuerpo));

    private static async Task<string> RechazoAsync(HttpResponseMessage resp, HttpStatusCode estado = HttpStatusCode.BadRequest)
    {
        resp.StatusCode.Should().Be(estado, await resp.Content.ReadAsStringAsync());
        return (await resp.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("codigo").GetString()!;
    }

    private static Guid Id(JsonElement e, string nombre = "id") => e.GetProperty(nombre).GetGuid();

    private static decimal N(JsonElement e, string nombre) => e.GetProperty(nombre).GetDecimal();

    private static decimal? Quizas(JsonElement e, string nombre) => e.GetProperty(nombre) is { ValueKind: JsonValueKind.Number } n ? n.GetDecimal() : null;

    private static string? T(JsonElement e, string nombre) => e.GetProperty(nombre).GetString();

    private static bool S(JsonElement e, string nombre) => e.GetProperty(nombre).GetBoolean();

    private static JsonElement[] L(JsonElement e, string? nombre = null) => (nombre is null ? e : e.GetProperty(nombre)).EnumerateArray().ToArray();

    private static Uri Ruta(string ruta) => new(ruta, UriKind.Relative);

    private static async Task<Guid> CajaAsync(HttpClient c, object? mas = null, string codigo = "01", string nombre = "Tienda")
    {
        var datos = new Dictionary<string, object?> { ["Codigo"] = codigo, ["Nombre"] = nombre, ["FondoHabitual"] = 100m };
        foreach (var p in mas?.GetType().GetProperties() ?? [])
        {
            datos[p.Name] = p.GetValue(mas);
        }

        return Id(await CrearAsync(c, "/cajas", datos));
    }

    private static async Task<Guid> AbiertaAsync(HttpClient c, decimal fondo = 100m, object? mas = null)
    {
        var caja = await CajaAsync(c, mas);
        await CrearAsync(c, $"/cajas/{caja}/abrir", new { Fondo = fondo });
        return caja;
    }

    private static object Venta(Guid? caja, decimal precio, string metodo = "Efectivo", Guid? cliente = null, bool completa = false) => new
    {
        CajaId = caja, ClienteId = cliente, Completa = completa,
        Lineas = new[] { new { Descripcion = "Encargo", Cantidad = 1m, PrecioConIva = precio, CodigoIva = "IVA21" } },
        Cobros = new[] { new { Metodo = metodo, Importe = precio } },
    };

    private static Task<JsonElement> VenderAsync(HttpClient c, Guid? caja, decimal precio, string metodo = "Efectivo") => CrearAsync(c, "/tickets", Venta(caja, precio, metodo));

    private static object Contado(decimal efectivo, decimal fondoFinal = 100m, params (string Metodo, decimal Importe)[] otros) => new
    {
        Contado = otros.Select(o => new { o.Metodo, o.Importe }).Prepend(new { Metodo = "Efectivo", Importe = efectivo }), FondoFinal = fondoFinal,
    };

    private static async Task<Guid> ClienteAsync(HttpClient c, string nombre = "Bar La Plaza SL", string nif = "B12345674") => Id(await CrearAsync(c, "/clientes",
        new { Nombre = nombre, NifFiscal = nif, Calle = "Mayor 1", CodigoPostal = "30001", Poblacion = "Murcia", Provincia = "Murcia" }));

    private async Task<HttpClient> EntraAsync(HttpClient jefe, Guid empresa, string nombre, string rol)
    {
        var email = Ayudas.EmailUnico();
        var invitado = await CrearAsync(jefe, "/usuarios/invitar", new { Email = email, Nombre = nombre, Rol = rol });
        var suyo = _fabrica.CreateClient();
        await JsonAsync(await suyo.PostAsJsonAsync("/auth/restablecer", new { Token = T(invitado, "enlaceContrasena"), NuevaContrasena = "contrasena123" }));
        suyo.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", T(await CrearAsync(suyo, "/auth/login", new { Email = email, Contrasena = "contrasena123" }), "token"));
        suyo.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", T(await JsonAsync(await suyo.PostAsync(Ruta($"/empresas/{empresa}/seleccionar"), null)), "token"));
        return suyo;
    }

    [Fact]
    public async Task Un_dia_entero_de_caja()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var tienda = Id(await CrearAsync(c, "/inventario/almacenes", new { Codigo = "T1", Nombre = "Tienda" }));
        var nave = Id(await CrearAsync(c, "/inventario/almacenes", new { Codigo = "N1", Nombre = "Nave" }));
        var centro = await Ayudas.CrearCentroAsync(c, "TDA", "Tienda");
        var aceite = Id(await CrearAsync(c, "/productos", new { Nombre = "Aceite 1 L", PrecioUnitario = 10m, CodigoIva = "IVA21", Tipo = "Bien", ControlarStock = true }));
        foreach (var almacen in new[] { tienda, nave })
        {
            await CrearAsync(c, "/inventario/entrada", new { ProductoId = aceite, AlmacenId = almacen, Cantidad = 10m });
        }

        var caja = await CajaAsync(c, new { AlmacenId = tienda, CentroCosteId = centro, SerieTickets = "tn", SerieFacturas = "FN", EfectivoMaximo = 150m });
        N((await LeerAsync(c, $"/cajas/{caja}")), "fondoPropuesto").Should().Be(100m, "la primera vez, el cambio habitual");
        var abierta = await CrearAsync(c, $"/cajas/{caja}/abrir", new { Fondo = 100m, Nota = "Fiesta local" });
        (N(abierta.GetProperty("turno"), "numero"), T(abierta, "almacen")).Should().Be((1m, "Tienda"));
        (await RechazoAsync(await c.PostAsJsonAsync($"/cajas/{caja}/abrir", new { Fondo = 100m }), HttpStatusCode.Conflict)).Should().Be("caja.ya_abierta");

        // Un ticket en efectivo y con tarjeta: sale de su almacén, con su serie y para su centro.
        object[] lineas = [new { ProductoId = aceite, Cantidad = 3m }];
        T(await CrearAsync(c, "/tickets/prever", new { Lineas = lineas, CajaId = caja }), "serie").Should().Be("TN");
        var ticket = await CrearAsync(c, "/tickets", new
        {
            CajaId = caja, Lineas = lineas, Cobros = new object[] { new { Metodo = "Tarjeta", Importe = 16.30m }, new { Metodo = "Efectivo", Importe = 20m, Entregado = 50m } },
        });
        T(ticket, "numeroCompleto").Should().StartWith("TN");
        (Id(ticket, "centroCosteId"), T(ticket.GetProperty("mostrador"), "caja")).Should().Be((centro, "Tienda"));
        L(await LeerAsync(c, $"/inventario/disponibilidad/{aceite}"), "porAlmacen").Select(a => (Id(a, "almacenId"), N(a, "fisico"))).Should().BeEquivalentTo([(tienda, 7m), (nave, 10m)]);
        using (var papel = PdfDocument.Open(await c.GetByteArrayAsync($"/facturas/{Id(ticket)}/pdf")))
        {
            papel.GetPages().Single().Text.Should().Contain("Tienda · Le atendió");
        }

        // Una factura, que se queda a deber en parte.
        var cliente = await ClienteAsync(c);
        var factura = await CrearAsync(c, "/tickets", new
        {
            CajaId = caja, ClienteId = cliente, Completa = true, Lineas = new[] { new { Descripcion = "Encargo", Cantidad = 1m, PrecioConIva = 121m, CodigoIva = "IVA21" } }, Cobros = new[] { new { Metodo = "Efectivo", Importe = 100m } },
        });
        T(factura, "numeroCompleto").Should().StartWith("FN");
        S((await LeerAsync(c, $"/cajas/{caja}")).GetProperty("turno"), "convieneRetirar").Should().BeTrue("hay 220 € y se quieren tener 150 como mucho");

        // Lo que entra y sale sin ser de una venta.
        await CrearAsync(c, $"/cajas/{caja}/turno/apuntes", new { Tipo = "Salida", Motivo = "Banco", Importe = 150m });
        await CrearAsync(c, $"/cajas/{caja}/turno/apuntes", new { Tipo = "Entrada", Motivo = "Cambio", Importe = 10m });
        var turno = await CrearAsync(c, $"/cajas/{caja}/turno/apuntes", new { Tipo = "Salida", Motivo = "Compra", Importe = 5m, Concepto = "Bolsas" });
        (await RechazoAsync(await c.PostAsJsonAsync($"/cajas/{caja}/turno/apuntes", new { Tipo = "Salida", Motivo = "Banco", Importe = 75.01m }), HttpStatusCode.Conflict)).Should().Be("caja.no_hay_tanto");
        var bolsas = L(turno, "apuntes").Single(a => T(a, "concepto") == "Bolsas");
        turno = await JsonAsync(await c.DeleteAsync(Ruta($"/cajas/{caja}/turno/apuntes/{Id(bolsas)}")));
        L(turno, "formas").Select(f => (T(f, "metodo"), N(f, "operaciones"), N(f, "cobrado"), N(f, "esperado"))).Should().Equal(("Efectivo", 2m, 120m, 80m), ("Tarjeta", 1m, 16.30m, 16.30m));
        turno = await JsonAsync(await c.PutAsJsonAsync($"/cajas/{caja}/turno/fondo", new { Fondo = 101m }));
        L(turno, "anotaciones").Should().HaveCount(2, "se recuerda lo que se quita y lo que se corrige");

        // Se cierra: falta un euro.
        (await RechazoAsync(await c.PostAsJsonAsync($"/cajas/{caja}/cerrar", Contado(80m, 60m)))).Should().Be("caja.falta_contar", "también hay que mirar los pagos con tarjeta");
        var cierre = await CrearAsync(c, $"/cajas/{caja}/cerrar", new
        {
            Contado = new[] { new { Metodo = "Efectivo", Importe = 80m }, new { Metodo = "Tarjeta", Importe = 16.30m } }, FondoFinal = 60m, Nota = "Falta un euro",
            Desglose = new[] { new { Valor = 20m, Cuantas = 4 } },
        });
        (N(cierre, "cobrado"), N(cierre, "diferencia"), N(cierre, "fondoFinal"), N(cierre, "retirado")).Should().Be((136.30m, -1m, 60m, 20m));
        var ventas = cierre.GetProperty("ventas");
        (N(ventas.GetProperty("tickets"), "total"), N(ventas.GetProperty("facturas"), "total"), N(ventas, "pendiente")).Should().Be((36.30m, 121m, 21m));
        L(ventas, "impuestos").Select(i => (N(i, "porcentajeIva"), N(i, "base"), N(i, "cuotaIva"))).Should().Equal((21m, 130m, 27.30m));
        L(cierre, "cobros").Select(x => (T(x, "documento"), T(x, "tercero"), N(x, "importe"))).Should().BeEquivalentTo(
            [(T(ticket, "numeroCompleto"), null, 16.30m), (T(ticket, "numeroCompleto"), null, 20m), (T(factura, "numeroCompleto"), "Bar La Plaza SL", 100m)]);

        // En papel y en la lista.
        using (var hoja = PdfDocument.Open(await c.GetByteArrayAsync($"/cajas/cierres/{Id(cierre)}/pdf")))
        {
            var texto = string.Concat(hoja.GetPages().Select(p => p.Text));
            texto.Should().Contain("Cierre de caja").And.Contain("Falta un euro").And.Contain("Ingreso en el banco").And.Contain("Bar La Plaza SL").And.Contain("Se deja en el cajón");
        }

        using (var rollo = PdfDocument.Open(await c.GetByteArrayAsync($"/cajas/cierres/{Id(cierre)}/pdf?rollo=true")))
        {
            rollo.NumberOfPages.Should().Be(1);
            rollo.GetPage(1).Width.Should().BeApproximately(204, 25, "va en el papel de 80 mm");
            rollo.GetPage(1).Text.Should().NotContain("Bar La Plaza SL", "los cobros uno a uno solo salen en la hoja");
        }

        (await c.GetStringAsync(Ruta($"/cajas/cierres/{Id(cierre)}/rollo.svg"))).Should().Contain("viewBox=\"0 0 ");
        var lista = L(await LeerAsync(c, $"/cajas/cierres?cajaId={caja}&desde={Ayudas.Hoy.AddDays(-1):yyyy-MM-dd}&conDiferencia=true")).Single();
        (N(lista, "efectivo"), N(lista, "diferencia"), T(lista, "nota")).Should().Be((80m, -1m, "Falta un euro"));
        L(await LeerAsync(c, $"/cajas/cierres?hasta={Ayudas.Hoy.AddDays(-2):yyyy-MM-dd}")).Should().BeEmpty();
        (await c.GetStringAsync(Ruta("/cajas/cierres/lista.csv"))).Should().Contain("Falta un euro").And.Contain("136,3");
        (await c.GetByteArrayAsync($"/cajas/cierres/lista.pdf?cajaId={caja}")).Should().NotBeEmpty();

        // La próxima vez se propone lo que se dejó, y si no está se dice.
        N(await LeerAsync(c, $"/cajas/{caja}"), "fondoPropuesto").Should().Be(60m);
        await CrearAsync(c, $"/cajas/{caja}/abrir", new { Fondo = 55m });
        var segundo = await LeerAsync(c, $"/cajas/{caja}/turno");
        (N(segundo, "numero"), N(segundo, "fondoAnterior"), N(segundo, "diferenciaAlAbrir")).Should().Be((2m, 60m, -5m));
        (await RechazoAsync(await c.PostAsJsonAsync($"/cajas/cierres/{Id(cierre)}/reabrir", new { Motivo = "Era otro" }), HttpStatusCode.Conflict)).Should().Be("caja.no_es_el_ultimo");
    }

    [Fact]
    public async Task Si_hay_cajas_se_cobra_en_una_que_este_abierta()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await VenderAsync(c, null, 10m);

        var caja = await CajaAsync(c, new { Metodos = new[] { "Efectivo", "Tarjeta" } });
        (await RechazoAsync(await c.PostAsJsonAsync("/tickets", Venta(null, 10m)))).Should().Be("caja.sin_elegir");
        (await RechazoAsync(await c.PostAsJsonAsync("/tickets", Venta(caja, 10m)), HttpStatusCode.Conflict)).Should().Be("caja.cerrada");
        (await RechazoAsync(await c.PostAsJsonAsync("/tickets", Venta(Guid.NewGuid(), 10m)), HttpStatusCode.NotFound)).Should().Be("caja.no_encontrada");
        await CrearAsync(c, "/tickets", new { Lineas = new[] { new { Descripcion = "Encargo", Cantidad = 1m, PrecioConIva = 5m, CodigoIva = "IVA21" } } });

        await CrearAsync(c, $"/cajas/{caja}/abrir", new { Fondo = 0m });
        (await RechazoAsync(await c.PostAsJsonAsync("/tickets", Venta(caja, 10m, "Bizum")))).Should().Be("ticket.metodo_no_admitido");
        await VenderAsync(c, caja, 10m, "Tarjeta");
        (await RechazoAsync(await c.PostAsync(Ruta($"/cajas/{caja}/baja"), null), HttpStatusCode.Conflict)).Should().Be("caja.abierta");
        await CrearAsync(c, $"/cajas/{caja}/cerrar", Contado(0m, 0m, ("Tarjeta", 10m)));
        S(await JsonAsync(await c.PostAsync(Ruta($"/cajas/{caja}/baja"), null)), "activa").Should().BeFalse();
        (await RechazoAsync(await c.PostAsJsonAsync($"/cajas/{caja}/abrir", new { Fondo = 0m }), HttpStatusCode.Conflict)).Should().Be("caja.de_baja");
        await VenderAsync(c, null, 10m);
    }

    [Fact]
    public async Task Desde_mil_euros_no_se_cobra_en_efectivo_en_el_mostrador_y_en_cobros_se_avisa()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await RechazoAsync(await c.PostAsJsonAsync("/tickets", Venta(null, 1000m)))).Should().Be("ticket.efectivo_no_permitido");
        (await RechazoAsync(await c.PostAsJsonAsync("/tickets", new
        {
            Lineas = new[] { new { Descripcion = "Encargo", Cantidad = 1m, PrecioConIva = 1500m, CodigoIva = "IVA21" } }, Cobros = new[] { new { Metodo = "Tarjeta", Importe = 1400m }, new { Metodo = "Efectivo", Importe = 100m } },
        }))).Should().Be("ticket.efectivo_no_permitido", "cuenta lo que suma toda la venta");
        T(await CrearAsync(c, "/tickets/prever", Venta(null, 1000m)), "sinEfectivo").Should().Contain("Ley 7/2012", "se dice antes de cobrar");
        T(await CrearAsync(c, "/tickets/prever", Venta(null, 999.99m)), "sinEfectivo").Should().BeNull();
        await VenderAsync(c, null, 999.99m);
        await VenderAsync(c, null, 1000m, "Tarjeta");

        // A un particular que vive fuera, hasta diez mil.
        var turista = Id(await CrearAsync(c, "/clientes", new { Nombre = "Greta Olsen", NifFiscal = "12345678Z", EsParticular = true, Pais = "NO", Calle = "Storgata 1", Poblacion = "Oslo" }));
        T(await CrearAsync(c, "/tickets/prever", Venta(null, 1500m, cliente: turista)), "sinEfectivo").Should().BeNull();
        await CrearAsync(c, "/tickets", Venta(null, 1500m, cliente: turista));

        var cliente = await ClienteAsync(c);
        var factura = await CrearAsync(c, "/facturas", new { ClienteId = cliente, Lineas = new[] { new { Descripcion = "Encargo", Cantidad = 1m, PrecioUnitario = 1000m, CodigoIva = "IVA21" } } });
        var enEfectivo = await c.PostAsJsonAsync("/cobros", new { FacturaId = Id(factura), Importe = 200m, Metodo = "Efectivo" });
        await JsonAsync(enEfectivo);
        JsonSerializer.Deserialize<List<string>>(Uri.UnescapeDataString(enEfectivo.Headers.GetValues("X-Avisos").Single()))!.Should().ContainSingle().Which.Should().Contain("Ley 7/2012");
        (await c.PostAsJsonAsync("/cobros", new { FacturaId = Id(factura), Importe = 200m, Metodo = "Transferencia" })).Headers.Contains("X-Avisos").Should().BeFalse();
    }

    [Fact]
    public async Task Tambien_se_cobran_facturas_y_se_pagan_gastos_en_la_caja_y_lo_contado_no_se_deshace()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var caja = await AbiertaAsync(c, 50m);
        var cliente = await ClienteAsync(c);
        var factura = Id(await CrearAsync(c, "/facturas", new { ClienteId = cliente, Lineas = new[] { new { Descripcion = "Encargo", Cantidad = 1m, PrecioUnitario = 100m, CodigoIva = "IVA21" } } }));
        var gasto = Id(await CrearAsync(c, "/gastos", new { Concepto = "Hielo", BaseImponible = 10m, CodigoIva = "IVA21" }));

        await CrearAsync(c, "/cobros", new { FacturaId = factura, Importe = 100m, CajaId = caja });
        var cobro = L(await LeerAsync(c, $"/facturas/{factura}/saldo"), "movimientos").Single();
        T(cobro, "metodo").Should().Be("Efectivo", "en una caja, si no se dice con qué, es en efectivo");
        await CrearAsync(c, "/cobros", new { FacturaId = factura, Importe = 21m, Metodo = "Transferencia" });
        await CrearAsync(c, "/pagos", new { GastoId = gasto, Importe = 12.10m, Metodo = "Efectivo", CajaId = caja });
        await JsonAsync(await c.PutAsJsonAsync($"/cajas/{caja}", new { Metodos = new[] { "Efectivo" } }));
        (await RechazoAsync(await c.PostAsJsonAsync("/cobros", new { FacturaId = factura, Importe = 1m, Metodo = "Tarjeta", CajaId = caja }))).Should().Be("caja.metodo_no_admitido");

        var turno = await LeerAsync(c, $"/cajas/{caja}/turno");
        N(L(turno, "formas").Single(), "esperado").Should().Be(137.90m, "la transferencia no pasa por la caja");
        L(turno, "cobros").Select(x => (T(x, "documento"), N(x, "importe"), S(x, "esGasto"))).Last().Should().Be(("Hielo", -12.10m, true));

        var cierre = await CrearAsync(c, $"/cajas/{caja}/cerrar", Contado(137.90m, 50m));
        N(cierre, "diferencia").Should().Be(0m);
        (await RechazoAsync(await c.DeleteAsync(Ruta($"/tesoreria/movimientos/{Id(cobro)}")), HttpStatusCode.Conflict)).Should().Be("movimiento.caja_cerrada");
        (await RechazoAsync(await c.PostAsJsonAsync("/cobros", new { FacturaId = factura, Importe = 1m, CajaId = caja }), HttpStatusCode.Conflict)).Should().Be("caja.cerrada");

        // Con el cierre otra vez abierto, sí; y se vuelve a contar.
        (await RechazoAsync(await c.PostAsJsonAsync($"/cajas/cierres/{Id(cierre)}/reabrir", new { Motivo = " " }))).Should().Be("caja.sin_motivo");
        S(await LeerAsync(c, $"/cajas/cierres/{Id(cierre)}"), "sePuedeReabrir").Should().BeTrue();
        await CrearAsync(c, $"/cajas/cierres/{Id(cierre)}/reabrir", new { Motivo = "El cobro era de otra factura" });
        (await c.DeleteAsync(Ruta($"/tesoreria/movimientos/{Id(cobro)}"))).IsSuccessStatusCode.Should().BeTrue();
        cierre = await CrearAsync(c, $"/cajas/{caja}/cerrar", Contado(37.90m, 37.90m));
        (N(cierre, "diferencia"), N(cierre, "numero"), N(cierre, "cobrado")).Should().Be((0m, 1m, -12.10m));
        L(cierre, "anotaciones").Single().GetProperty("texto").GetString().Should().Contain("El cobro era de otra factura");
        T(await JsonAsync(await c.PutAsJsonAsync($"/cajas/cierres/{Id(cierre)}/nota", new { Nota = "Revisado" })), "nota").Should().Be("Revisado");

        // Lo que se le devuelve a un cliente también sale de la caja.
        await CrearAsync(c, $"/cajas/{caja}/abrir", new { Fondo = 50m });
        var linea = Id(L(L(await LeerAsync(c, $"/facturas/rectificar/propuesta?ids={factura}"), "facturas").Single(), "lineas").Single());
        var abono = Id(await CrearAsync(c, "/facturas/rectificar", new { FacturaIds = new[] { factura }, Causa = "DescuentoPosterior", Metodo = "Diferencias", Lineas = new[] { new { LineaId = linea, Cantidad = 0m } } }));
        await JsonAsync(await c.PostAsJsonAsync($"/facturas/{abono}/devolver", new { Importe = 21m, CajaId = caja }));
        N(L(await LeerAsync(c, $"/cajas/{caja}/turno"), "formas").Single(), "esperado").Should().Be(29m);
    }

    [Fact]
    public async Task A_ciegas_quien_la_cierra_no_sabe_lo_que_deberia_haber_hasta_que_cuenta()
    {
        var (jefe, empresa) = await Ayudas.ConEmpresaAsync(_fabrica);
        var caja = await AbiertaAsync(jefe, 100m, new { ArqueoCiego = true });
        var cajero = await EntraAsync(jefe, empresa, "Luis", "usuario");
        await VenderAsync(cajero, caja, 40m);

        var suyo = await LeerAsync(cajero, $"/cajas/{caja}/turno");
        S(suyo, "aCiegas").Should().BeTrue();
        var forma = L(suyo, "formas").Single();
        (Quizas(forma, "esperado"), Quizas(forma, "cobrado"), Quizas(suyo, "cobrado"), N(forma, "operaciones")).Should().Be((null, null, null, 1m));
        suyo.GetProperty("ventas").ValueKind.Should().Be(JsonValueKind.Null);
        L(suyo, "cobros").Should().BeEmpty();
        var noHay = await cajero.PostAsJsonAsync($"/cajas/{caja}/turno/apuntes", new { Tipo = "Salida", Motivo = "Banco", Importe = 500m });
        (await noHay.Content.ReadAsStringAsync()).Should().Contain("caja.no_hay_tanto").And.NotContain("140");
        using (var papel = PdfDocument.Open(await cajero.GetByteArrayAsync($"/cajas/cierres/{Id(suyo)}/pdf")))
        {
            papel.GetPage(1).Text.Should().NotContain("140,00").And.NotContain("40,00");
        }

        N(L(await LeerAsync(jefe, $"/cajas/{caja}/turno"), "formas").Single(), "esperado").Should().Be(140m, "quien lleva las cajas sí lo ve");
        N(await CrearAsync(cajero, $"/cajas/{caja}/cerrar", Contado(139m, 100m)), "diferencia").Should().Be(-1m, "una vez contado, se dice");

        // Llevar las cajas es otro permiso.
        (await cajero.PostAsJsonAsync("/cajas", new { Codigo = "02", Nombre = "Otra" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await cajero.PostAsJsonAsync($"/cajas/cierres/{Id(suyo)}/reabrir", new { Motivo = "Me he equivocado" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var lee = await EntraAsync(jefe, empresa, "Eva", "solo_lectura");
        (await lee.PostAsJsonAsync($"/cajas/{caja}/abrir", new { Fondo = 1m })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var (ajeno, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        L(await LeerAsync(ajeno, "/cajas")).Should().BeEmpty("son de otra empresa");
        (await ajeno.GetAsync(Ruta($"/cajas/cierres/{Id(suyo)}"))).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task La_ficha_se_cambia_por_partes_y_solo_se_borra_si_no_se_ha_abierto()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var almacen = Id(await CrearAsync(c, "/inventario/almacenes", new { Codigo = "T1", Nombre = "Tienda" }));
        var caja = await CajaAsync(c, new { AlmacenId = almacen, SerieTickets = "TN", Metodos = new[] { "Efectivo" } });

        (await RechazoAsync(await c.PostAsJsonAsync("/cajas", new { Codigo = "01", Nombre = "Otra" }), HttpStatusCode.Conflict)).Should().Be("caja.codigo_repetido");
        var cambiada = await JsonAsync(await c.PutAsJsonAsync($"/cajas/{caja}", new { Nombre = "Tienda centro", EfectivoMaximo = 500m }));
        (T(cambiada, "nombre"), T(cambiada, "serieTickets"), Id(cambiada, "almacenId"), N(cambiada, "efectivoMaximo"), L(cambiada, "metodos").Length).Should().Be(("Tienda centro", "TN", almacen, 500m, 1));
        (await RechazoAsync(await c.PutAsJsonAsync($"/cajas/{caja}", new { SerieFacturas = "TN" }))).Should().Be("caja.serie_mezclada");
        (await RechazoAsync(await c.DeleteAsync(Ruta($"/inventario/almacenes/{almacen}")), HttpStatusCode.Conflict)).Should().Be("almacen.en_uso", "hay una caja que vende de él");

        var otra = await CajaAsync(c, codigo: "02", nombre: "Feria");
        S(await JsonAsync(await c.DeleteAsync(Ruta($"/cajas/{otra}"))), "eliminado").Should().BeTrue();
        await CrearAsync(c, $"/cajas/{caja}/abrir", new { Fondo = 0m });
        (await RechazoAsync(await c.DeleteAsync(Ruta($"/cajas/{caja}")), HttpStatusCode.Conflict)).Should().Be("caja.en_uso");
        L(await LeerAsync(c, "/cajas")).Should().ContainSingle();
    }

    [Fact]
    public async Task Lo_que_se_cobra_mientras_otro_la_cierra_o_entra_en_la_cuenta_o_no_se_cobra()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var caja = await CajaAsync(c);
        var aperturas = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => c.PostAsJsonAsync($"/cajas/{caja}/abrir", new { Fondo = 0m })));
        aperturas.Count(r => r.IsSuccessStatusCode).Should().Be(1, "solo la abre una persona");

        var ventas = Enumerable.Range(0, 8).Select(_ => c.PostAsJsonAsync("/tickets", Venta(caja, 10m))).ToList();
        var cierre = c.PostAsJsonAsync($"/cajas/{caja}/cerrar", Contado(0m, 0m));
        var hechas = await Task.WhenAll(ventas);
        var cerrada = await JsonAsync(await cierre);

        foreach (var fallida in hechas.Where(v => !v.IsSuccessStatusCode))
        {
            (await RechazoAsync(fallida, HttpStatusCode.Conflict)).Should().Be("caja.cerrada");
        }

        var cobradas = hechas.Count(v => v.IsSuccessStatusCode) * 10m;
        (N(cerrada, "cobrado"), N(cerrada, "diferencia")).Should().Be((cobradas, -cobradas), "nada se cobra después de contar");
        L(await LeerAsync(c, $"/cajas/cierres/{Id(cerrada)}"), "cobros").Should().HaveCount((int)(cobradas / 10m));
    }
}
