using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using UglyToad.PdfPig;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Las remesas de adeudos al cobro y al descuento: sus liquidaciones con comisiones, sus devoluciones con gastos, sus asientos y el fichero de devoluciones del banco.</summary>
public sealed class RemesasDeCobroEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private const string Operaciones = "/tesoreria/operaciones";
    private const string Remesas = "/tesoreria/remesas";
    private readonly FabricaApiPruebas _fabrica;

    public RemesasDeCobroEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    // ------------------------------------------------------------------ Ayudas

    private static async Task<JsonElement> LeerAsync(HttpClient c, string ruta) => await c.GetFromJsonAsync<JsonElement>(ruta);

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage resp)
    {
        resp.IsSuccessStatusCode.Should().BeTrue("{0}", await resp.Content.ReadAsStringAsync());
        return resp.StatusCode == HttpStatusCode.NoContent ? default : await resp.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<JsonElement> CrearAsync(HttpClient c, string ruta, object cuerpo) => await JsonAsync(await c.PostAsJsonAsync(ruta, cuerpo));

    private static async Task<JsonElement> PonerAsync(HttpClient c, string ruta, object cuerpo) => await JsonAsync(await c.PutAsJsonAsync(ruta, cuerpo));

    private static async Task<string> RechazoAsync(HttpResponseMessage resp, HttpStatusCode estado = HttpStatusCode.BadRequest)
    {
        resp.StatusCode.Should().Be(estado, await resp.Content.ReadAsStringAsync());
        return (await resp.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("codigo").GetString()!;
    }

    private static Guid Id(JsonElement e, string nombre = "id") => e.GetProperty(nombre).GetGuid();

    private static decimal N(JsonElement e, string nombre) => e.GetProperty(nombre).GetDecimal();

    private static string? T(JsonElement e, string nombre) => e.GetProperty(nombre).GetString();

    private static JsonElement[] L(JsonElement e, string? nombre = null) => (nombre is null ? e : e.GetProperty(nombre)).EnumerateArray().ToArray();

    private sealed record Escena(HttpClient C, Guid Empresa, Guid Cuenta, Guid Cliente, Guid Una, Guid Otra, Guid Remesa);

    private static readonly object Condiciones = new
    {
        GastoRemesa = 3m, GestionPorcentaje = 0.1m, GestionMinimo = 0.6m, IvaComisiones = 21m, DevolucionPorcentaje = 0.5m, DevolucionMinimo = 4m,
        DescuentoLimite = 300m, DescuentoInteres = 6m, DescuentoPorcentaje = 0.2m, DescuentoMinimo = 1m, DescuentoDiasMinimos = 30,
    };

    /// <summary>Empresa con toda la contabilidad y dos facturas de 121 € y 242 € en una remesa.</summary>
    private async Task<Escena> RemesaAsync(object? condiciones = null)
    {
        var (c, empresa) = await Ayudas.ConEmpresaAsync(_fabrica);
        await PonerAsync(c, "/contabilidad/modo", new { Modo = "Completo" });
        await PonerAsync(c, "/contabilidad/contabilizacion-automatica", new { Automatica = true });
        await PonerAsync(c, "/empresas/actual/cobro", new { Iban = "ES9121000418450200051332", IdentificadorAcreedor = "ES97000B12345678" });
        var cuenta = Id(await CrearAsync(c, "/tesoreria/cuentas-bancarias", new { Alias = "CaixaBank", Iban = "ES9121000418450200051332", SaldoInicial = 1000m, FechaSaldoInicial = "2020-01-01", Condiciones = condiciones }));
        var cliente = Id(await CrearAsync(c, "/clientes", new { Nombre = "Almacenes Turia SL", NifFiscal = "B12345674", Iban = "ES7620770024003102575766", MandatoReferencia = "MND-77", MandatoFecha = "2025-01-10" }));
        var (una, otra) = (await FacturaAsync(c, cliente, 100m), await FacturaAsync(c, cliente, 200m));
        return new Escena(c, empresa, cuenta, cliente, una, otra, await RemesarAsync(c, una, otra));
    }

    private static async Task<Guid> FacturaAsync(HttpClient c, Guid cliente, decimal baseImponible) =>
        Id(await CrearAsync(c, "/facturas", new { ClienteId = cliente, Lineas = new[] { new { Cantidad = 1m, Descripcion = "Servicio", PrecioUnitario = baseImponible, CodigoIva = "IVA21" } } }));

    private static async Task<Guid> RemesarAsync(HttpClient c, params Guid[] facturas) => Id(await CrearAsync(c, "/tesoreria/remesa", new { FacturaIds = facturas, FechaCobro = Ayudas.Hoy }), "remesaId");

    private static async Task<JsonElement> LineaAsync(Escena e, decimal importe) => L(await LeerAsync(e.C, $"{Remesas}/{e.Remesa}"), "lineas").Single(l => N(l, "importe") == importe);

    /// <summary>El asiento de una operación: cuenta (las tres primeras cifras), debe y haber.</summary>
    private static async Task<(string Cuenta, decimal Debe, decimal Haber)[]> AsientoAsync(HttpClient c, Guid operacion, int cifras = 3)
    {
        var asiento = await LeerAsync(c, $"{Operaciones}/{operacion}/asiento");
        asiento.GetProperty("motivo").ValueKind.Should().Be(JsonValueKind.Null, "{0}", asiento);
        return L(asiento, "apuntes").Select(a => (T(a, "cuenta") is { } cuenta && cuenta.Length > cifras ? cuenta[..cifras] : T(a, "cuenta")!, N(a, "debe"), N(a, "haber"))).ToArray();
    }

    private static async Task<decimal> PendienteAsync(HttpClient c, Guid factura) => N(await LeerAsync(c, $"/facturas/{factura}/saldo"), "pendiente");

    private async Task<HttpClient> EntraAsync(HttpClient jefe, Guid empresa, params string[] permisos)
    {
        var rol = T(await CrearAsync(jefe, "/roles", new { nombre = "Cobros", permisos }), "codigo");
        var email = Ayudas.EmailUnico();
        var invitado = await CrearAsync(jefe, "/usuarios/invitar", new { Email = email, Nombre = "Marta", Rol = rol });
        var suyo = _fabrica.CreateClient();
        await JsonAsync(await suyo.PostAsJsonAsync("/auth/restablecer", new { Token = T(invitado, "enlaceContrasena"), NuevaContrasena = "contrasena123" }));
        suyo.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", T(await CrearAsync(suyo, "/auth/login", new { Email = email, Contrasena = "contrasena123" }), "token"));
        suyo.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", T(await JsonAsync(await suyo.PostAsync(new Uri($"/empresas/{empresa}/seleccionar", UriKind.Relative), null)), "token"));
        return suyo;
    }

    // ------------------------------------------------------------------ Al cobro

    [Fact]
    public async Task Al_cobro_con_comisiones_y_un_devuelto_con_sus_gastos_reclamados_al_cliente()
    {
        var e = await RemesaAsync();
        var (c, _, _, _, una, _, remesa) = e;

        var cobrada = await CrearAsync(c, $"{Remesas}/{remesa}/cobrar", new { Fecha = Ayudas.Hoy, Gastos = new { Comisiones = 1.2m } });
        (T(cobrada, "situacion"), N(cobrada, "porCobrar"), T(cobrada, "cuenta")).Should().Be(("Cobrada", 0m, "CaixaBank"));
        var liquidada = L(cobrada, "liquidaciones").Single();
        (T(liquidada, "tipo"), N(liquidada, "nominal"), N(liquidada, "comisiones"), N(liquidada, "liquido"), N(liquidada, "adeudos")).Should().Be(("Cobro", 363m, 1.2m, 361.8m, 2m));
        var cobro = Id(liquidada, "operacionId");
        (await AsientoAsync(c, cobro)).Should().BeEquivalentTo([("572", 361.8m, 0m), ("430", 0m, 121m), ("430", 0m, 242m), ("626", 1.2m, 0m)]);

        // El banco devuelve uno: es otra operación, de su día, y el cobro no se toca.
        var linea = Id(await LineaAsync(e, 121m));
        var tras = L(await CrearAsync(c, $"{Remesas}/devoluciones", new { Adeudos = new[] { new { LineaId = linea, Codigo = "AM04", Gastos = 4m } }, Repercutir = true })).Single();
        (T(tras, "situacion"), N(tras, "devuelto"), N(tras, "total")).Should().Be(("Cobrada", 121m, 242m));
        var devuelta = L(tras, "lineas").Single(l => Id(l) == linea);
        (T(devuelta, "estado"), T(devuelta, "codigoDevolucion"), T(devuelta, "motivoDevolucion"), N(devuelta, "gastosDevolucion"), devuelta.GetProperty("gastosRepercutidos").GetBoolean())
            .Should().Be(("Devuelta", "AM04", "Saldo insuficiente", 4m, true));
        var devolucion = Id(devuelta, "operacionDevolucionId");
        (await AsientoAsync(c, devolucion)).Should().BeEquivalentTo([("572", 0m, 125m), ("430", 121m, 0m), ("626", 4m, 0m)]);
        N(await LeerAsync(c, $"{Operaciones}/{cobro}"), "importe").Should().Be(361.8m);
        (await PendienteAsync(c, una)).Should().Be(121m);

        // En la cartera: la factura, devuelta una vez, y los gastos que se le reclaman, con su asiento.
        var cartera = L(await LeerAsync(c, "/tesoreria/cartera?sentido=Cobro"), "lineas");
        cartera.Should().HaveCount(2);
        var factura = cartera.Single(l => T(l, "tipo") == "Factura");
        (N(factura, "devoluciones"), T(factura, "motivoDevolucion"), T(factura, "devuelto")).Should().Be((1m, "AM04 · Saldo insuficiente", Ayudas.Hoy.ToString("yyyy-MM-dd")));
        var gastos = cartera.Single(l => T(l, "tipo") == "CarteraInicial");
        (N(gastos, "pendiente"), T(gastos, "tercero")).Should().Be((4m, "Almacenes Turia SL"));
        L(await LeerAsync(c, "/cartera-inicial")).Should().BeEmpty("no es del saldo inicial");
        (await RechazoAsync(await c.DeleteAsync($"/cartera-inicial/{Id(gastos, "documentoId")}"), HttpStatusCode.Conflict)).Should().Be("cartera.de_devolucion");
        (await DiarioAsync(c)).Any(a => a.SequenceEqual([("430", 4m, 0m), ("759", 0m, 4m)])).Should().BeTrue("la reclamación tiene su asiento");

        // Vuelve a remesarse: la devolución ya no se anula. Anulada esa remesa, sí, y todo queda como estaba.
        var nueva = await RemesarAsync(c, una);
        (await RechazoAsync(await c.PostAsJsonAsync($"{Operaciones}/{devolucion}/anular", new { Motivo = "Error" }), HttpStatusCode.Conflict)).Should().Be("remesa.vencimiento_remesado");
        await CrearAsync(c, $"{Remesas}/{nueva}/anular", new { Motivo = "Error" });
        (await RechazoAsync(await c.PostAsJsonAsync($"{Operaciones}/{cobro}/anular", new { Motivo = "Error" }), HttpStatusCode.Conflict)).Should().Be("remesa.linea_devuelta");
        await CrearAsync(c, $"{Operaciones}/{devolucion}/anular", new { Motivo = "El banco la ha retrocedido" });
        T(await LineaAsync(e, 121m), "estado").Should().Be("Incluida");
        L(await LeerAsync(c, "/tesoreria/cartera?sentido=Cobro"), "lineas").Should().BeEmpty();

        // Y sin devoluciones, el cobro se puede anular: la remesa vuelve a estar por cobrar.
        await CrearAsync(c, $"{Operaciones}/{cobro}/anular", new { Motivo = "Todavía no la han abonado" });
        var otraVez = await LeerAsync(c, $"{Remesas}/{remesa}");
        (T(otraVez, "situacion"), N(otraVez, "porCobrar"), L(otraVez, "liquidaciones").Length).Should().Be(("Preparada", 363m, 0));
        (await PendienteAsync(c, una)).Should().Be(121m);
    }

    private static async Task<(string, decimal, decimal)[][]> DiarioAsync(HttpClient c) => L(await LeerAsync(c, $"/contabilidad/diario?ejercicio={Ayudas.Hoy.Year}"))
        .Select(a => L(a, "apuntes").Select(x => (T(x, "cuentaCodigo")![..3], N(x, "debe"), N(x, "haber"))).ToArray()).ToArray();

    [Fact]
    public async Task Un_adeudo_devuelto_antes_de_cobrarse_no_mueve_dinero_y_se_puede_restituir()
    {
        var e = await RemesaAsync();
        var linea = Id(await LineaAsync(e, 121m));

        var devuelta = await CrearAsync(e.C, $"{Remesas}/{e.Remesa}/lineas/{linea}/devolver", new { Motivo = "Orden del cliente" });
        (N(devuelta, "porCobrar"), L(devuelta, "liquidaciones").Length).Should().Be((242m, 0));
        L(await LeerAsync(e.C, $"{Operaciones}?origen=Remesa"), "operaciones").Should().BeEmpty();
        (await RechazoAsync(await e.C.PostAsJsonAsync($"{Remesas}/{e.Remesa}/lineas/{linea}/devolver", new { }), HttpStatusCode.Conflict)).Should().Be("remesa.linea_devuelta");

        N(await JsonAsync(await e.C.PostAsync(new Uri($"{Remesas}/{e.Remesa}/lineas/{linea}/restituir", UriKind.Relative), null)), "porCobrar").Should().Be(363m);
    }

    [Fact]
    public async Task Las_comisiones_con_IVA_son_una_factura_de_compra_de_la_entidad_ya_pagada()
    {
        var e = await RemesaAsync(Condiciones);
        var c = e.C;
        var propuesta = await LeerAsync(c, $"{Remesas}/{e.Remesa}/propuesta?tipo=Cobro&fecha={Ayudas.Hoy:yyyy-MM-dd}");
        // 0,60 de cada adeudo (su mínimo) y 3,00 de la remesa.
        (N(propuesta, "adeudos"), N(propuesta, "nominal"), N(propuesta, "comisiones"), N(propuesta, "iva")).Should().Be((2m, 363m, 4.2m, 0.88m));
        object Con(string? numero) => new { Fecha = Ayudas.Hoy, Gastos = new { Comisiones = 4.2m, Iva = 0.88m, NumeroFactura = numero } };
        (await RechazoAsync(await c.PostAsJsonAsync($"{Remesas}/{e.Remesa}/cobrar", Con(null)))).Should().Be("remesa.sin_numero_factura");
        (await RechazoAsync(await c.PostAsJsonAsync($"{Remesas}/{e.Remesa}/cobrar", Con("LQ-1")))).Should().Be("remesa.sin_acreedor");

        var acreedor = Id(await CrearAsync(c, "/proveedores", new { Nombre = "CaixaBank SA", NifFiscal = "A08663619", EsAcreedor = true, TipoAcreedor = "Financiera" }));
        await PonerAsync(c, $"/tesoreria/cuentas-bancarias/{e.Cuenta}", new { AcreedorId = acreedor });
        var cobrada = await CrearAsync(c, $"{Remesas}/{e.Remesa}/cobrar", Con("LQ-1"));

        var liquidada = L(cobrada, "liquidaciones").Single();
        (N(liquidada, "comisiones"), N(liquidada, "liquido")).Should().Be((0m, 363m));
        var factura = L(cobrada, "facturas").Single();
        (T(factura, "numero"), N(factura, "total")).Should().Be(("LQ-1", 5.08m));
        var compra = (await LeerAsync(c, $"/compras/facturas/{Id(factura, "gastoId")}")).GetProperty("factura");
        (T(compra, "proveedorTexto"), N(compra, "baseImponible"), N(compra, "total")).Should().Be(("CaixaBank SA", 4.2m, 5.08m));
        N(await LeerAsync(c, $"/gastos/{Id(factura, "gastoId")}/saldo"), "pendiente").Should().Be(0m);
        N(await LeerAsync(c, $"/tesoreria/cuentas-bancarias/{e.Cuenta}"), "saldoCalculado").Should().Be(1357.92m);

        // Los gastos de una devolución, también: 4 € y su IVA.
        var linea = await LineaAsync(e, 121m);
        N(linea, "gastosPropuestos").Should().Be(4.84m);
        var tras = L(await CrearAsync(c, $"{Remesas}/devoluciones", new { Adeudos = new[] { new { LineaId = Id(linea), Codigo = "MD01", Gastos = 4.84m } }, Iva = 0.84m, NumeroFactura = "LQ-2" })).Single();
        L(tras, "facturas").Select(f => T(f, "numero")).Should().Equal("LQ-1", "LQ-2");
        L(tras, "lineas").Single(l => Id(l) == Id(linea)).GetProperty("revisarMandato").GetBoolean().Should().BeTrue();
        (await AsientoAsync(c, Id(L(tras, "lineas").Single(l => Id(l) == Id(linea)), "operacionDevolucionId"))).Should().BeEquivalentTo([("572", 0m, 121m), ("430", 121m, 0m)]);
        N(await LeerAsync(c, $"/tesoreria/cuentas-bancarias/{e.Cuenta}"), "saldoCalculado").Should().Be(1232.08m);
    }

    // ------------------------------------------------------------------ Al descuento

    [Fact]
    public async Task Al_descuento_el_banco_la_anticipa_y_se_le_debe_hasta_que_cobra_los_adeudos()
    {
        var e = await RemesaAsync(Condiciones);
        var (c, _, cuenta, _, una, otra, remesa) = e;
        (await RechazoAsync(await c.PostAsJsonAsync($"{Remesas}/{remesa}/anticipar", new { }), HttpStatusCode.Conflict)).Should().Be("remesa.no_al_descuento");
        T(await PonerAsync(c, $"{Remesas}/{remesa}", new { Modalidad = "Descuento", Notas = "Línea de descuento de campaña" }), "modalidad").Should().Be("Descuento");
        (await RechazoAsync(await c.PostAsJsonAsync($"{Remesas}/{remesa}/cobrar", new { }), HttpStatusCode.Conflict)).Should().Be("remesa.sin_anticipo");

        // 6 % de 363 € a 30 días, 1 € por adeudo (su mínimo) y 3 € de la remesa; el límite pactado es de 300 €.
        var propuesta = await LeerAsync(c, $"{Remesas}/{remesa}/propuesta?tipo=Anticipo&fecha={Ayudas.Hoy:yyyy-MM-dd}");
        (N(propuesta, "nominal"), N(propuesta, "intereses"), N(propuesta, "comisiones")).Should().Be((363m, 1.82m, 5m));
        T(propuesta, "aviso").Should().Contain("363,00 €").And.Contain("300,00 €");
        var respuesta = await c.PostAsJsonAsync($"{Remesas}/{remesa}/anticipar", new { Fecha = Ayudas.Hoy, Intereses = 1.82m, Comisiones = 5m });
        JsonSerializer.Deserialize<string[]>(Uri.UnescapeDataString(respuesta.Headers.GetValues("X-Avisos").Single()))!.Single().Should().Contain("límite de 300,00 €");
        var anticipada = await JsonAsync(respuesta);
        (T(anticipada, "situacion"), T(anticipada, "fechaPresentacion")).Should().Be(("Anticipada", Ayudas.Hoy.ToString("yyyy-MM-dd")));
        var anticipo = Id(L(anticipada, "liquidaciones").Single(), "operacionId");
        (await AsientoAsync(c, anticipo)).Should().BeEquivalentTo([("572", 356.18m, 0m), ("520", 0m, 363m), ("665", 1.82m, 0m), ("626", 5m, 0m)]);
        L(await LeerAsync(c, $"{Operaciones}/{anticipo}/asiento"), "apuntes").Should().Contain(a => T(a, "cuenta")!.StartsWith("5208"));
        (await PendienteAsync(c, una)).Should().Be(121m, "el cliente aún no ha pagado");
        L(await LeerAsync(c, "/tesoreria/cartera?sentido=Cobro"), "lineas").Should().OnlyContain(l => l.GetProperty("descontado").GetBoolean());
        N(await LeerAsync(c, $"/tesoreria/cuentas-bancarias/{cuenta}"), "riesgoDescuento").Should().Be(363m);
        (await RechazoAsync(await c.PostAsJsonAsync($"{Remesas}/{remesa}/anular", new { }), HttpStatusCode.Conflict)).Should().Be("remesa.no_anulable");

        // Uno se devuelve sin cobrarse: el banco recupera su dinero. El otro se cobra: solo cancela la deuda.
        var tras = L(await CrearAsync(c, $"{Remesas}/devoluciones", new { Adeudos = new[] { new { LineaId = Id(await LineaAsync(e, 121m)), Codigo = "AC04", Gastos = 4m } } })).Single();
        (await AsientoAsync(c, Id(L(tras, "liquidaciones")[1], "operacionId"))).Should().BeEquivalentTo([("572", 0m, 125m), ("520", 121m, 0m), ("626", 4m, 0m)]);
        var cobrada = await CrearAsync(c, $"{Remesas}/{remesa}/cobrar", new { Fecha = Ayudas.Hoy });
        T(cobrada, "situacion").Should().Be("Cobrada");
        var cobro = Id(L(cobrada, "liquidaciones")[2], "operacionId");
        (await AsientoAsync(c, cobro)).Should().BeEquivalentTo([("520", 242m, 0m), ("430", 0m, 242m)]);
        ((await PendienteAsync(c, una)), (await PendienteAsync(c, otra))).Should().Be((121m, 0m));
        var ficha = await LeerAsync(c, $"/tesoreria/cuentas-bancarias/{cuenta}");
        (N(ficha, "riesgoDescuento"), N(ficha, "saldoCalculado")).Should().Be((0m, 1231.18m));

        // El anticipo no se anula mientras haya adeudos liquidados.
        (await RechazoAsync(await c.PostAsJsonAsync($"{Operaciones}/{anticipo}/anular", new { Motivo = "Error" }), HttpStatusCode.Conflict)).Should().Be("remesa.con_cobros");
    }

    // ------------------------------------------------------------------ Preparación

    [Fact]
    public async Task Antes_de_presentarla_se_quitan_adeudos_y_se_rehace_su_fichero()
    {
        var e = await RemesaAsync();
        var antes = T(await LeerAsync(e.C, $"{Remesas}/{e.Remesa}/fichero"), "contenido")!;
        antes.Should().Contain("<NbOfTxs>2</NbOfTxs>").And.Contain("<CtrlSum>363.00</CtrlSum>").And.Contain("RCUR");

        // Se quita el primero, que estrenaba el mandato: lo estrena el que queda.
        var primera = L(await LeerAsync(e.C, $"{Remesas}/{e.Remesa}"), "lineas").Single(l => T(l, "secuencia") == "FRST");
        var quitada = await CrearAsync(e.C, $"{Remesas}/{e.Remesa}/quitar", new { Adeudos = new[] { Id(primera) } });
        T(L(quitada, "lineas").Single(), "secuencia").Should().Be("FRST");
        var ahora = T(await LeerAsync(e.C, $"{Remesas}/{e.Remesa}/fichero"), "contenido")!;
        ahora.Should().Contain("<SeqTp>FRST</SeqTp>").And.NotContain("RCUR").And.NotContain(T(primera, "identificadorAdeudo")).And.Contain("<NbOfTxs>1</NbOfTxs>");
        L(await LeerAsync(e.C, $"{Remesas}/vencimientos")).Single(v => Id(v, "documentoId") == Id(primera, "documentoId")).GetProperty("remesaNumero").ValueKind.Should().Be(JsonValueKind.Null);

        T(await CrearAsync(e.C, $"{Remesas}/{e.Remesa}/presentar", new { Fecha = Ayudas.Hoy }), "situacion").Should().Be("Presentada");
        (await RechazoAsync(await e.C.PostAsJsonAsync($"{Remesas}/{e.Remesa}/quitar", new { Adeudos = new[] { Id(L(quitada, "lineas").Single()) } }), HttpStatusCode.Conflict)).Should().Be("remesa.presentada");
        T(await CrearAsync(e.C, $"{Remesas}/{e.Remesa}/presentar", new { Quitar = true }), "situacion").Should().Be("Preparada");

        // La lista se filtra y la relación se imprime.
        L(await LeerAsync(e.C, $"{Remesas}?desde={Ayudas.Hoy:yyyy-MM-dd}&hasta={Ayudas.Hoy:yyyy-MM-dd}&cuenta={e.Cuenta}&texto=turia")).Should().ContainSingle().Which.GetProperty("nominal").GetDecimal().Should().Be(N(L(quitada, "lineas").Single(), "importe"));
        L(await LeerAsync(e.C, $"{Remesas}?hasta={Ayudas.Hoy.AddDays(-2):yyyy-MM-dd}")).Should().BeEmpty();
        L(await LeerAsync(e.C, $"{Remesas}?texto=otro")).Should().BeEmpty();
        using var pdf = PdfDocument.Open(await e.C.GetByteArrayAsync($"{Remesas}/{e.Remesa}/pdf"));
        string.Join(" ", pdf.GetPages().SelectMany(p => p.GetWords()).Select(w => w.Text)).Should().Contain("Remesa de adeudos").And.Contain("Almacenes Turia").And.Contain("MND-77");
    }

    // ------------------------------------------------------------------ Fichero de devoluciones

    [Fact]
    public async Task Del_fichero_del_banco_salen_las_devoluciones_que_se_registran_de_una_vez()
    {
        var e = await RemesaAsync(Condiciones);
        await CrearAsync(e.C, $"{Remesas}/{e.Remesa}/cobrar", new { Fecha = Ayudas.Hoy });
        var mensaje = System.Text.RegularExpressions.Regex.Match(T(await LeerAsync(e.C, $"{Remesas}/{e.Remesa}/fichero"), "contenido")!, "<MsgId>([^<]+)").Groups[1].Value;
        var adeudo = T(await LineaAsync(e, 121m), "identificadorAdeudo");
        static string Una(string id, string codigo) => $"<TxInfAndSts><OrgnlEndToEndId>{id}</OrgnlEndToEndId><TxSts>RJCT</TxSts><StsRsnInf><Rsn><Cd>{codigo}</Cd></Rsn></StsRsnInf></TxInfAndSts>";
        var fichero = $"""
            <?xml version="1.0" encoding="UTF-8"?><Document xmlns="urn:iso:std:iso:20022:tech:xsd:pain.002.001.03"><CstmrPmtStsRpt><GrpHdr><MsgId>B1</MsgId><CreDtTm>{Ayudas.Hoy:yyyy-MM-dd}T08:00:00</CreDtTm></GrpHdr>
            <OrgnlGrpInfAndSts><OrgnlMsgId>{mensaje}</OrgnlMsgId></OrgnlGrpInfAndSts><OrgnlPmtInfAndSts><OrgnlPmtInfId>{mensaje}-1</OrgnlPmtInfId>{Una(adeudo!, "AM04")}{Una("OTRO-1", "MD07")}</OrgnlPmtInfAndSts></CstmrPmtStsRpt></Document>
            """;

        var leido = await CrearAsync(e.C, $"{Remesas}/devoluciones/leer", new { Contenido = fichero });

        T(leido, "fecha").Should().Be(Ayudas.Hoy.ToString("yyyy-MM-dd"));
        var (suya, ajena) = (L(leido, "devoluciones")[0], L(leido, "devoluciones")[1]);
        (T(suya, "cliente"), N(suya, "importe"), T(suya, "codigo"), T(suya, "motivo"), N(suya, "gastosPropuestos"), T(suya, "problema")).Should().Be(("Almacenes Turia SL", 121m, "AM04", "Saldo insuficiente", 4.84m, null));
        (T(ajena, "documento"), T(ajena, "problema")).Should().Be(("OTRO-1", "El adeudo no está en la remesa"));

        await CrearAsync(e.C, $"{Remesas}/devoluciones", new { Adeudos = new[] { new { LineaId = Id(suya, "lineaId"), Codigo = T(suya, "codigo") } }, Fecha = Ayudas.Hoy });
        T(L(await CrearAsync(e.C, $"{Remesas}/devoluciones/leer", new { Contenido = fichero }), "devoluciones")[0], "problema").Should().Be("Ya está devuelto");
        (await RechazoAsync(await e.C.PostAsJsonAsync($"{Remesas}/devoluciones/leer", new { Contenido = "hola" }))).Should().Be("remesa.fichero_no_valido");
        (await RechazoAsync(await e.C.PostAsJsonAsync($"{Remesas}/devoluciones", new { Adeudos = Array.Empty<object>() }))).Should().Be("remesa.sin_devoluciones");
        L(await LeerAsync(e.C, $"{Remesas}/motivos-devolucion")).Should().Contain(m => T(m, "codigo") == "AM04" && !m.GetProperty("revisarMandato").GetBoolean());
    }

    // ------------------------------------------------------------------ A la vez y permisos

    [Fact]
    public async Task Dos_que_devuelven_el_mismo_adeudo_a_la_vez_lo_devuelven_una_vez()
    {
        var e = await RemesaAsync();
        await CrearAsync(e.C, $"{Remesas}/{e.Remesa}/cobrar", new { Fecha = Ayudas.Hoy });
        var linea = Id(await LineaAsync(e, 121m));

        var a = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => e.C.PostAsJsonAsync($"{Remesas}/devoluciones", new { Adeudos = new[] { new { LineaId = linea, Gastos = 2m } }, Repercutir = true })));

        a.Count(r => r.IsSuccessStatusCode).Should().Be(1);
        (await PendienteAsync(e.C, e.Una)).Should().Be(121m);
        L(await LeerAsync(e.C, "/tesoreria/cartera?sentido=Cobro"), "lineas").Should().HaveCount(2);
    }

    [Fact]
    public async Task Con_el_permiso_de_informes_se_consultan_y_no_se_liquidan()
    {
        var e = await RemesaAsync();
        var consulta = await EntraAsync(e.C, e.Empresa, "informe.leer");

        L(await LeerAsync(consulta, Remesas)).Should().ContainSingle();
        T(await LeerAsync(consulta, $"{Remesas}/{e.Remesa}"), "situacion").Should().Be("Preparada");
        (await consulta.PostAsJsonAsync($"{Remesas}/{e.Remesa}/cobrar", new { })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await consulta.PostAsJsonAsync($"{Remesas}/devoluciones", new { })).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // De otra empresa no se ve nada.
        var (ajena, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await ajena.GetAsync(new Uri($"{Remesas}/{e.Remesa}", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.NotFound);
        L(await LeerAsync(ajena, Remesas)).Should().BeEmpty();
    }
}
