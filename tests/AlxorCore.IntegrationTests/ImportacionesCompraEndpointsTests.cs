using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Las declaraciones aduaneras de importación (DUA): el IVA a la importación, los aranceles en el coste, la liquidación del representante aduanero y su declaración en 303, libro y SII.</summary>
public sealed class ImportacionesCompraEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private const string Mrn = "26ES00461110000012";
    private const string Lista = "/compras/importaciones";

    private readonly FabricaApiPruebas _fabrica;

    public ImportacionesCompraEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private static async Task<JsonElement> LeerAsync(HttpResponseMessage r)
    {
        r.IsSuccessStatusCode.Should().BeTrue("{0}", await r.Content.ReadAsStringAsync());
        return await r.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<JsonElement> VerAsync(HttpClient c, string ruta) => await LeerAsync(await c.GetAsync(ruta));

    private static async Task<JsonElement> RegistrarAsync(HttpClient c, object factura) => await LeerAsync(await c.PostAsJsonAsync("/compras/facturas", factura));

    private static async Task<Guid> CrearAsync(HttpClient c, string ruta, object datos) => Id(await LeerAsync(await c.PostAsJsonAsync(ruta, datos)));

    private static async Task<string> ProblemaAsync(HttpResponseMessage r, HttpStatusCode estado, string codigo)
    {
        r.StatusCode.Should().Be(estado, "{0}", await r.Content.ReadAsStringAsync());
        var p = await r.Content.ReadFromJsonAsync<JsonElement>();
        T(p, "codigo").Should().Be(codigo, "{0}", T(p, "title"));
        return T(p, "title")!;
    }

    private static Guid Id(JsonElement x) => x.GetProperty("id").GetGuid();

    private static string? T(JsonElement x, string campo) => x.GetProperty(campo).GetString();

    private static decimal N(JsonElement x, string campo) => x.GetProperty(campo).GetDecimal();

    private static List<JsonElement> L(JsonElement x, string campo) => [.. x.GetProperty(campo).EnumerateArray()];

    private static Task<Guid> ExtranjeroAsync(HttpClient c) => CrearAsync(c, "/proveedores", new { Nombre = "Pumps Inc", NifFiscal = "36-4218899", Pais = "US", Divisa = "USD", RegimenIva = "Importacion" });

    private static Task<Guid> AgenteAsync(HttpClient c) => CrearAsync(c, "/proveedores", new { Nombre = "Aduanas Levante", NifFiscal = Ayudas.GenerarNif() });

    /// <summary>Una factura en dólares, a dos por euro: 2.000 $ son 1.000 €.</summary>
    private static async Task<JsonElement> FacturaAsync(HttpClient c, Guid proveedor, string numero = "INV-1", DateOnly? fecha = null) => await RegistrarAsync(c, new
    {
        ProveedorId = proveedor, NumeroFacturaProveedor = numero, Concepto = "Bombas", Fecha = fecha, FechaFactura = fecha, Cambio = 2m, Lineas = new[] { new { Descripcion = "Bomba", Cantidad = 10m, PrecioUnitario = 200m } },
    });

    /// <summary>Una declaración con 50 € de aranceles y 220,50 € de IVA sobre 1.050 €.</summary>
    private static object Declaracion(Guid? agente, Guid[] facturas, string numero = Mrn, string pago = "Representante", bool diferido = false, string clase = "Importacion", decimal arancel = 50m, decimal baseIva = 1050m,
        decimal? cuota = null, DateOnly? fecha = null, Guid[]? albaranes = null, decimal? deducible = null, string iva = "IVA21", Guid? anterior = null, DateOnly? admision = null, string? notas = null) => new
        {
            ProveedorId = agente, NumeroFacturaProveedor = numero, Fecha = fecha, FechaFactura = admision ?? fecha, NotasInternas = notas,
            Lineas = arancel == 0m && albaranes is null ? [] : new object[] { new { Descripcion = "Derechos de importación", Cantidad = 1m, PrecioUnitario = arancel, ReferenciaProveedor = "A00", Imputa = albaranes is null ? null : new { Albaranes = albaranes, Reparto = "PorImporte" } } },
            Dua = new
            {
                Clase = clase, Pago = pago, Diferido = diferido, Aduana = "ES004611 Valencia marítima", ValorEnAduana = 1000m, Facturas = facturas, AnteriorId = anterior,
                Impuestos = new[] { new { CodigoIva = iva, Base = baseIva, Cuota = cuota, PorcentajeDeducible = deducible } },
            },
        };

    private static async Task<Dictionary<string, decimal>> AsientoAsync(HttpClient c, Guid factura) =>
        L(await VerAsync(c, $"/compras/facturas/{factura}/asiento"), "apuntes").GroupBy(a => T(a, "cuenta")!.PadRight(4, '0')[..4]).ToDictionary(g => g.Key, g => g.Sum(a => N(a, "debe") - N(a, "haber")));

    private static async Task ConContabilidadAsync(HttpClient c)
    {
        (await c.PutAsJsonAsync("/contabilidad/modo", new { Modo = "Completo" })).IsSuccessStatusCode.Should().BeTrue();
        (await c.PutAsJsonAsync("/contabilidad/contabilizacion-automatica", new { Automatica = true })).IsSuccessStatusCode.Should().BeTrue();
    }

    private static async Task<JsonElement> Modelo303Async(HttpClient c) =>
        (await VerAsync(c, $"/informes/resumen-trimestral?anio={Ayudas.Hoy.Year}&trimestre={(Ayudas.Hoy.Month + 2) / 3}")).GetProperty("modelo303");

    private static async Task<string> SiiAsync(HttpClient c, DateOnly? mes = null) =>
        await (await c.GetAsync($"/informes/sii?tipo=Recibidas&ejercicio={(mes ?? Ayudas.Hoy).Year}&periodo={(mes ?? Ayudas.Hoy).Month:00}")).Content.ReadAsStringAsync();

    private static async Task<List<JsonElement>> LibroAsync(HttpClient c) =>
        L(await VerAsync(c, $"/informes/libro-iva?tipo=Soportado&desde={Ayudas.Hoy.Year}-01-01&hasta={Ayudas.Hoy.Year}-12-31"), "asientos");

    private static Task<HttpResponseMessage> AnularAsync(HttpClient c, Guid factura) => c.PostAsJsonAsync($"/compras/facturas/{factura}/anular", new { Motivo = "Registrada por error" });

    private static async Task<JsonElement> EnListaAsync(HttpClient c, Guid dua) => L(await VerAsync(c, Lista), "declaraciones").Single(d => Id(d) == dua);

    [Fact]
    public async Task Lo_que_paga_el_representante_queda_saldado_con_su_factura()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await ConContabilidadAsync(c);
        (await c.PutAsJsonAsync("/empresas/actual/metodo-valoracion", new { MetodoValoracion = "Pmp" })).IsSuccessStatusCode.Should().BeTrue();
        var (extranjero, agente) = (await ExtranjeroAsync(c), await AgenteAsync(c));
        var bomba = await CrearAsync(c, "/productos", new { Nombre = "Bomba", Tipo = "Bien", ControlarStock = true, PrecioCompra = 1m, PrecioVenta = 2m, CodigoIva = "IVA21" });
        var albaran = Id(await LeerAsync(await c.PostAsJsonAsync("/compras/albaranes", new { ProveedorId = extranjero, Cambio = 2m, Lineas = new[] { new { ProductoId = bomba, Cantidad = 10m, PrecioUnitario = 200m } } })));
        var propuesta = await LeerAsync(await c.PostAsJsonAsync("/compras/facturas/lineas", new { Albaranes = new[] { albaran } }));
        var factura = await RegistrarAsync(c, new { ProveedorId = extranjero, NumeroFacturaProveedor = "INV-1", Cambio = 2m, Lineas = propuesta.GetProperty("lineas") });
        (N(factura, "total"), factura.GetProperty("importacion").GetBoolean()).Should().Be((1000m, true));

        // Se propone con la mercancía de la factura y el IVA de sus artículos.
        L(await VerAsync(c, Lista + "/nueva"), "pendientes").Select(Id).Should().Equal(Id(factura));
        var inicio = await VerAsync(c, $"{Lista}/nueva?factura={Id(factura)}");
        (N(inicio, "valorEnAduana"), T(inicio, "pago"), inicio.GetProperty("diferido").GetBoolean()).Should().Be((1000m, "Representante", false));
        L(inicio, "impuestos").Select(i => (T(i, "codigoIva"), N(i, "base"))).Should().Equal(("IVA21", 1000m));
        L(inicio, "albaranes").Select(Id).Should().Equal(albaran);

        var dua = await RegistrarAsync(c, Declaracion(agente, [Id(factura)], numero: "26es 0046-1110000012", albaranes: [albaran]));
        (T(dua, "numeroFacturaProveedor"), T(dua, "concepto"), N(dua, "baseImponible"), N(dua, "cuotaIva"), N(dua, "total")).Should().Be((Mrn, $"DUA {Mrn}", 50m, 220.50m, 0m));
        (N(dua.GetProperty("dua"), "liquidado"), L(dua.GetProperty("dua"), "facturas").Count).Should().Be((270.50m, 1));
        var asiento = await AsientoAsync(c, Id(dua));
        (asiento["6000"] + asiento.GetValueOrDefault("6001"), asiento["4720"], asiento["5550"]).Should().Be((50m, 220.50m, -270.50m));
        L(await VerAsync(c, $"/compras/albaranes/{albaran}"), "lineas").Select(l => N(l, "costeEntrada")).Should().Equal(105m);
        L(await VerAsync(c, Lista + "/nueva"), "pendientes").Should().BeEmpty();
        L(await VerAsync(c, $"/compras/facturas/{Id(factura)}"), "declaraciones").Select(d => T(d, "mrn")).Should().Equal(Mrn);
        T(await EnListaAsync(c, Id(dua)), "situacion").Should().Be("PorLiquidar");

        // El representante lo repercute en su factura como suplido: nada queda en la cuenta de partidas pendientes.
        var pendiente = L(await VerAsync(c, $"/compras/facturas/nueva?proveedorId={agente}"), "conceptos").Should().ContainSingle().Subject;
        (T(pendiente, "origen"), T(pendiente, "concepto"), T(pendiente, "documento"), N(pendiente, "importe"), T(pendiente, "destino")).Should().Be(("Dua", "Liquidación de aduana", Mrn, 270.50m, "Suplido"));
        var lineas = L(await LeerAsync(await c.PostAsJsonAsync("/compras/facturas/lineas", new { Conceptos = new[] { pendiente }, ProveedorId = agente })), "lineas");
        var servicios = JsonSerializer.SerializeToElement(new { Descripcion = "Despacho de aduana", Cantidad = 1m, PrecioUnitario = 100m, CodigoIva = "IVA21" }, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        var suya = await RegistrarAsync(c, new { ProveedorId = agente, NumeroFacturaProveedor = "AL-88", Lineas = lineas.Append(servicios) });
        (N(suya, "baseImponible"), N(suya, "cuotaIva"), N(suya, "total")).Should().Be((100m, 21m, 391.50m));
        (await AsientoAsync(c, Id(suya)))["5550"].Should().Be(270.50m);
        var saldada = await EnListaAsync(c, Id(dua));
        (T(saldada, "situacion"), T(L(saldada, "liquidaciones").Single(), "numero")).Should().Be(("Liquidado", T(suya, "numeroCompleto")));
        L(await VerAsync(c, $"/compras/facturas/{Id(dua)}"), "liquidaciones").Should().ContainSingle();

        // Con la factura del representante ya registrada, la declaración no cambia de importe ni se anula. Las notas sí.
        (await ProblemaAsync(await AnularAsync(c, Id(dua)), HttpStatusCode.Conflict, "gasto.dua_liquidado")).Should().Contain(T(suya, "numeroCompleto"));
        await ProblemaAsync(await c.PutAsJsonAsync($"/compras/facturas/{Id(dua)}", Declaracion(agente, [Id(factura)], arancel: 60m, albaranes: [albaran])), HttpStatusCode.Conflict, "gasto.dua_liquidado");
        (await c.PutAsJsonAsync($"/compras/facturas/{Id(dua)}", Declaracion(agente, [Id(factura)], albaranes: [albaran], notas: "Contenedor MSKU1234565"))).IsSuccessStatusCode.Should().BeTrue();

        // Al anular la factura del representante vuelve a estar pendiente, y ya se puede anular la declaración: los aranceles salen del coste.
        (await AnularAsync(c, Id(suya))).IsSuccessStatusCode.Should().BeTrue();
        T(await EnListaAsync(c, Id(dua)), "situacion").Should().Be("PorLiquidar");
        (await AnularAsync(c, Id(dua))).IsSuccessStatusCode.Should().BeTrue();
        L(await VerAsync(c, $"/compras/albaranes/{albaran}"), "lineas").Select(l => N(l, "costeEntrada")).Should().Equal(100m);
        L(await VerAsync(c, Lista + "/nueva"), "pendientes").Select(Id).Should().Equal(Id(factura));
    }

    [Fact]
    public async Task El_IVA_a_la_importacion_se_declara_con_el_DUA_y_no_con_la_factura_extranjera()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (extranjero, agente) = (await ExtranjeroAsync(c), await AgenteAsync(c));
        var factura = await FacturaAsync(c, extranjero);

        // Lo que queda a medias se dice antes de cerrar el periodo: primero falta la declaración y después, la factura del representante.
        async Task<IEnumerable<(string?, decimal)>> PendienteAsync() =>
            (await VerAsync(c, $"/parametros/bloqueos/pendiente?hasta={Ayudas.Hoy:yyyy-MM-dd}")).EnumerateArray().Select(p => (T(p, "que"), N(p, "cuantos"))).ToList();
        (await PendienteAsync()).Should().Equal(("Facturas de importación pendientes de DUA", 1m));

        // Sin declaración, la factura extranjera se anota como justificante, sin cuota.
        var sii = await SiiAsync(c);
        sii.Should().Contain("<siiLR:TipoFactura>F6</siiLR:TipoFactura>").And.Contain("<siiLR:ClaveRegimenEspecialOTrascendencia>13</siiLR:ClaveRegimenEspecialOTrascendencia>").And.NotContain("CuotaSoportada");
        (await LibroAsync(c)).Select(a => (T(a, "tipoDocumento"), T(a, "operacion"))).Should().Equal(("Factura", "Importación"));

        await RegistrarAsync(c, Declaracion(agente, [Id(factura)], cuota: 220.55m));
        (await PendienteAsync()).Should().Equal(("Declaraciones de importación pendientes de liquidar", 1m));
        var modelo = await Modelo303Async(c);
        (N(modelo, "importacionBase"), N(modelo, "importacionCuota"), N(modelo, "importacionDiferida"), N(modelo, "ivaDeducibleBase"), N(modelo, "totalADeducir"), N(modelo, "resultado")).Should().Be((1050m, 220.55m, 0m, 0m, 220.55m, -220.55m));
        (await LibroAsync(c)).Select(a => (T(a, "tipoDocumento"), T(a, "documento"), N(a, "base"), N(a, "cuotaDeducible"))).Should().Equal(("DUA", Mrn, 1050m, 220.55m));
        sii = await SiiAsync(c);
        sii.Should().Contain("<siiLR:TipoFactura>F5</siiLR:TipoFactura>").And.Contain($"<siiLR:NumSerieFacturaEmisor>{Mrn}</siiLR:NumSerieFacturaEmisor>").And.Contain("<siiLR:CuotaDeducible>220.55</siiLR:CuotaDeducible>")
            .And.NotContain("<siiLR:TipoFactura>F6</siiLR:TipoFactura>").And.NotContain("Pumps Inc");
        var anual = await VerAsync(c, $"/informes/declaracion-anual?anio={Ayudas.Hoy.Year}");
        anual.GetRawText().Should().Contain("\"importacionCuota\":220.55");
    }

    [Fact]
    public async Task Con_IVA_diferido_y_pago_a_la_aduana_solo_se_deben_los_aranceles()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await ConContabilidadAsync(c);
        var factura = await FacturaAsync(c, await ExtranjeroAsync(c));
        var transferencia = await CrearAsync(c, "/formas-pago", new { Nombre = "Transferencia a 15 días", GeneraVencimiento = true, DiasVencimiento = 15, MedioPago = "Transferencia" });
        var dua = await LeerAsync(await c.PostAsJsonAsync("/compras/facturas", Declaracion(null, [Id(factura)], pago: "Aduana", diferido: true)));
        (T(dua, "proveedorTexto"), N(dua, "total"), N(dua.GetProperty("dua"), "liquidado")).Should().Be(("Aduana · ES004611 Valencia marítima", 50m, 50m));
        var asiento = await AsientoAsync(c, Id(dua));
        (asiento["4720"], asiento["4756"], asiento.Keys.Any(k => k.StartsWith("400", StringComparison.Ordinal))).Should().Be((220.50m, -50m, false));
        asiento.Where(a => a.Key.StartsWith("477", StringComparison.Ordinal)).Sum(a => a.Value).Should().Be(-220.50m);
        var modelo = await Modelo303Async(c);
        (N(modelo, "importacionCuota"), N(modelo, "importacionDiferida"), N(modelo, "resultado")).Should().Be((220.50m, 220.50m, 0m));

        T(await EnListaAsync(c, Id(dua)), "situacion").Should().Be("PorPagar");
        await LeerAsync(await c.PostAsJsonAsync("/pagos", new { GastoId = Id(dua), Importe = 50m, Fecha = Ayudas.Hoy, Metodo = "Transferencia" }));
        T(await EnListaAsync(c, Id(dua)), "situacion").Should().Be("Pagado");

        // Sin aranceles no hay nada que pagar.
        var sinAranceles = await RegistrarAsync(c, Declaracion(null, [], numero: "26ES00461110000099", pago: "Aduana", diferido: true, arancel: 0m));
        T(await EnListaAsync(c, Id(sinAranceles)), "situacion").Should().Be("SinPago");
        L(await VerAsync(c, $"{Lista}?situacion=Pagado"), "declaraciones").Select(Id).Should().Equal(Id(dua));
        L(await VerAsync(c, $"{Lista}?texto=INV-1"), "declaraciones").Select(Id).Should().Equal(Id(dua));
        transferencia.Should().NotBeEmpty();
        var siguiente = await VerAsync(c, Lista + "/nueva");
        (T(siguiente, "aduana"), T(siguiente, "pago"), siguiente.GetProperty("diferido").GetBoolean()).Should().Be(("ES004611 Valencia marítima", "Aduana", true));
    }

    [Fact]
    public async Task Las_rectificaciones_y_las_liquidaciones_complementarias_cuelgan_de_su_declaracion()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (extranjero, agente) = (await ExtranjeroAsync(c), await AgenteAsync(c));
        var factura = await FacturaAsync(c, extranjero);
        var dua = await RegistrarAsync(c, Declaracion(agente, [Id(factura)]));
        await ProblemaAsync(await c.PostAsJsonAsync("/compras/facturas", Declaracion(agente, [Id(factura)])), HttpStatusCode.Conflict, "gasto.factura_duplicada");
        (await ProblemaAsync(await c.PostAsJsonAsync("/compras/facturas", Declaracion(agente, [], clase: "Rectificacion")), HttpStatusCode.Conflict, "gasto.factura_duplicada")).Should().Contain("otra fecha de admisión");

        // La aduana rebaja los aranceles y la base: mismo número, con las diferencias.
        var rectificada = await RegistrarAsync(c, Declaracion(null, [Id(factura)], clase: "Rectificacion", pago: "Aduana", arancel: -20m, baseIva: -20m, admision: Ayudas.Hoy.AddDays(-1)));
        (N(rectificada, "baseImponible"), N(rectificada, "cuotaIva"), N(rectificada, "total")).Should().Be((-20m, -4.20m, -24.20m));
        rectificada.GetProperty("dua").GetProperty("anterior").GetProperty("duaId").GetGuid().Should().Be(Id(dua));
        T(await EnListaAsync(c, Id(rectificada)), "situacion").Should().Be("AFavor");

        await ProblemaAsync(await c.PostAsJsonAsync("/compras/facturas", Declaracion(null, [], numero: Mrn, clase: "Complementaria", pago: "Aduana", anterior: Id(dua))), HttpStatusCode.BadRequest, "gasto.dua_numero");
        var complementaria = await RegistrarAsync(c, Declaracion(null, [], numero: "LC26-00123456", clase: "Complementaria", pago: "Aduana", arancel: 10m, baseIva: 10m, anterior: Id(dua)));
        N(complementaria, "total").Should().Be(12.10m);
        L(await VerAsync(c, $"/compras/facturas/{Id(dua)}"), "declaraciones").Select(d => T(d, "clase")).Should().BeEquivalentTo("Rectificacion", "Complementaria");

        var modelo = await Modelo303Async(c);
        (N(modelo, "importacionBase"), N(modelo, "importacionCuota"), N(modelo, "deduccionesRectificadasBase"), N(modelo, "deduccionesRectificadasCuota")).Should().Be((1060m, 222.60m, -20m, -4.20m));
        (await SiiAsync(c)).Should().Contain("<siiLR:TipoFactura>LC</siiLR:TipoFactura>").And.Contain("LC2600123456");
        (await LibroAsync(c)).Select(a => T(a, "tipoDocumento")).Should().BeEquivalentTo("DUA", "DUA rectificado", "Liquidación complementaria");

        // Lo que ya tiene la declaración no se corrige con una rectificativa de factura.
        (await c.PostAsJsonAsync("/compras/facturas", new
        {
            NumeroFacturaProveedor = "R-1", Lineas = new[] { new { Descripcion = "Arancel", Cantidad = -1m, PrecioUnitario = 5m } },
            Rectifica = new { Metodo = "Diferencias", Causa = "DiferenciaPrecio", Facturas = new[] { new { FacturaId = Id(dua) } } },
        })).StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Lo_que_no_se_deduce_va_al_coste()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await ConContabilidadAsync(c);
        var agente = await AgenteAsync(c);
        var dua = await RegistrarAsync(c, Declaracion(agente, [], arancel: 0m, baseIva: 1000m, deducible: 60m));
        (N(dua, "baseImponible"), N(dua, "noDeducible")).Should().Be((0m, 84m));
        var asiento = await AsientoAsync(c, Id(dua));
        (asiento.Where(a => a.Key.StartsWith('6')).Sum(a => a.Value), asiento["4720"], asiento["5550"]).Should().Be((84m, 126m, -210m));
        var modelo = await Modelo303Async(c);
        (N(modelo, "importacionBase"), N(modelo, "importacionCuota")).Should().Be((600m, 126m));
    }

    [Fact]
    public async Task Se_comprueba_la_declaracion_antes_de_registrarla()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (extranjero, agente) = (await ExtranjeroAsync(c), await AgenteAsync(c));
        var factura = await FacturaAsync(c, extranjero);
        Task<HttpResponseMessage> Post(object x) => c.PostAsJsonAsync("/compras/facturas", x);

        await ProblemaAsync(await Post(Declaracion(agente, [], numero: "INV-1")), HttpStatusCode.BadRequest, "gasto.dua_numero");
        await ProblemaAsync(await Post(Declaracion(null, [])), HttpStatusCode.BadRequest, "gasto.dua_sin_representante");
        await ProblemaAsync(await Post(Declaracion(agente, [Guid.NewGuid()])), HttpStatusCode.NotFound, "gasto.dua_factura_desconocida");
        await ProblemaAsync(await Post(Declaracion(agente, [], iva: "INTRA")), HttpStatusCode.BadRequest, "gasto.dua_impuesto");
        await ProblemaAsync(await Post(Declaracion(agente, [], cuota: 300m)), HttpStatusCode.BadRequest, "gasto.cuota_no_cuadra");
        await ProblemaAsync(await Post(Declaracion(agente, [], baseIva: -5m)), HttpStatusCode.BadRequest, "gasto.base_negativa");
        var nacional = await RegistrarAsync(c, new { ProveedorId = agente, NumeroFacturaProveedor = "AL-1", Lineas = new[] { new { Descripcion = "Despacho", Cantidad = 1m, PrecioUnitario = 10m, CodigoIva = "IVA21" } } });
        await ProblemaAsync(await Post(Declaracion(agente, [Id(nacional)])), HttpStatusCode.Conflict, "gasto.dua_factura_no_vale");
        await ProblemaAsync(await Post(new
        {
            ProveedorId = agente, NumeroFacturaProveedor = Mrn, Lineas = new[] { new { Descripcion = "Portes", Cantidad = 1m, PrecioUnitario = 10m, Suplido = true } }, Dua = new { Impuestos = new[] { new { CodigoIva = "IVA21", Base = 10m } } },
        }), HttpStatusCode.BadRequest, "gasto.dua_linea");
        await ProblemaAsync(await Post(new { ProveedorId = agente, NumeroFacturaProveedor = Mrn, Dua = new { Impuestos = Array.Empty<object>() } }), HttpStatusCode.BadRequest, "gasto.dua_sin_impuestos");

        // Una factura no se convierte en declaración, ni al revés.
        await ProblemaAsync(await c.PutAsJsonAsync($"/compras/facturas/{Id(factura)}", Declaracion(agente, [])), HttpStatusCode.Conflict, "gasto.clase_fija");

        var previsto = await LeerAsync(await c.PostAsJsonAsync("/compras/facturas/calcular", new { Factura = Declaracion(agente, [Id(factura)]) }));
        N(previsto.GetProperty("factura").GetProperty("dua"), "liquidado").Should().Be(270.50m);
        L(await VerAsync(c, "/compras/facturas?sinDua=true"), "facturas").Select(Id).Should().Equal(Id(factura));

        // Se corrige: la cuota de la carta de pago, el representante y la fecha de admisión.
        var dua = await RegistrarAsync(c, Declaracion(agente, [Id(factura)]));
        L(await VerAsync(c, "/compras/facturas?sinDua=true"), "facturas").Should().BeEmpty();
        L(await VerAsync(c, "/compras/facturas"), "facturas").Where(f => f.GetProperty("dua").GetBoolean()).Select(Id).Should().Equal(Id(dua));
        var otro = await CrearAsync(c, "/proveedores", new { Nombre = "Despachos del Turia", NifFiscal = Ayudas.GenerarNif() });
        var corregida = await LeerAsync(await c.PutAsJsonAsync($"/compras/facturas/{Id(dua)}", Declaracion(otro, [Id(factura)], arancel: 30m, baseIva: 1030m, cuota: 216.31m)));
        (N(corregida, "baseImponible"), N(corregida, "cuotaIva"), T(corregida, "proveedorTexto"), N(corregida.GetProperty("dua"), "liquidado")).Should().Be((30m, 216.31m, "Despachos del Turia", 246.31m));
        L(await VerAsync(c, $"{Lista}?proveedorId={otro}"), "declaraciones").Should().ContainSingle();
        L(await VerAsync(c, $"{Lista}?proveedorId={agente}"), "declaraciones").Should().BeEmpty();
    }
}
