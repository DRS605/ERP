using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Npgsql;
using UglyToad.PdfPig;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Los cobros, los pagos, los traspasos y los movimientos directos: su número, lo que saldan, su asiento, su anulación y la cartera de la que salen.</summary>
public sealed class OperacionesTesoreriaEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private const string Operaciones = "/tesoreria/operaciones";
    private readonly FabricaApiPruebas _fabrica;

    public OperacionesTesoreriaEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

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

    /// <summary>Empresa con toda la contabilidad y dos cuentas bancarias.</summary>
    private async Task<(HttpClient C, Guid Empresa, Guid Caixa, Guid Ibercaja)> EmpresaAsync()
    {
        var (c, empresa) = await Ayudas.ConEmpresaAsync(_fabrica);
        await PonerAsync(c, "/contabilidad/modo", new { Modo = "Completo" });
        await PonerAsync(c, "/contabilidad/contabilizacion-automatica", new { Automatica = true });
        var caixa = Id(await CrearAsync(c, "/tesoreria/cuentas-bancarias", new { Alias = "CaixaBank", Iban = "ES9121000418450200051332", SaldoInicial = 1000m, FechaSaldoInicial = "2020-01-01" }));
        var ibercaja = Id(await CrearAsync(c, "/tesoreria/cuentas-bancarias", new { Alias = "Ibercaja", Iban = "ES1720852066623456789011" }));
        return (c, empresa, caixa, ibercaja);
    }

    private static async Task<Guid> ClienteAsync(HttpClient c, string nombre = "Bar La Plaza SL", string nif = "B12345674") => Id(await CrearAsync(c, "/clientes",
        new { Nombre = nombre, NifFiscal = nif, Calle = "Mayor 1", CodigoPostal = "30001", Poblacion = "Murcia", Provincia = "Murcia" }));

    private static async Task<Guid> ProveedorAsync(HttpClient c, string nombre = "Riegos Mula SL", string nif = "B98765431") => Id(await CrearAsync(c, "/proveedores", new { Nombre = nombre, NifFiscal = nif }));

    private static async Task<Guid> TresPlazosAsync(HttpClient c) => Id(await CrearAsync(c, "/formas-pago", new
    {
        Nombre = "30/60/90", GeneraVencimiento = true, DiasVencimiento = 30, RegistrarPagoAutomatico = false, NumeroPlazos = 3, DiasEntrePlazos = 30,
    }));

    private static Task<JsonElement> FacturaAsync(HttpClient c, Guid cliente, decimal baseImponible, Guid? forma = null) =>
        CrearAsync(c, "/facturas", new { ClienteId = cliente, FormaPagoId = forma, Lineas = new[] { new { Cantidad = 1m, Descripcion = "Servicio", PrecioUnitario = baseImponible, CodigoIva = "IVA21" } } });

    private static async Task<Guid> CompraAsync(HttpClient c, Guid proveedor, decimal baseImponible, string numero) => Id(await CrearAsync(c, "/compras/facturas", new
    {
        ProveedorId = proveedor, NumeroFacturaProveedor = numero, Concepto = "Material", Fecha = Ayudas.Hoy, FechaFactura = Ayudas.Hoy,
        Lineas = new[] { new { Descripcion = "Material", Cantidad = 1m, PrecioUnitario = baseImponible, CodigoIva = "IVA21" } },
    }));

    private static object Salda(Guid documento, decimal importe, int? vencimiento = null, string tipo = "Factura") => new { Tipo = tipo, DocumentoId = documento, Importe = importe, Vencimiento = vencimiento };

    private static Task<JsonElement> CobrarAsync(HttpClient c, Guid? cuenta, params object[] partidas) =>
        CrearAsync(c, Operaciones, new { Tipo = "Cobro", CuentaBancariaId = cuenta, Medio = "Transferencia", Partidas = partidas });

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

    // ------------------------------------------------------------------ Cobros

    [Fact]
    public async Task Un_cobro_salda_varios_vencimientos_con_su_comision_y_su_asiento()
    {
        var (c, _, caixa, _) = await EmpresaAsync();
        var cliente = await ClienteAsync(c);
        var aPlazos = Id(await FacturaAsync(c, cliente, 300m, await TresPlazosAsync(c)));
        var suelta = await FacturaAsync(c, cliente, 100m);

        // El segundo plazo de una, no el primero, y la otra entera; el banco se queda con su comisión.
        var cobro = await CrearAsync(c, Operaciones, new
        {
            Tipo = "Cobro", CuentaBancariaId = caixa, Medio = "Transferencia", Referencia = "TRF 8841", Partidas = new[] { Salda(aPlazos, 121m, 2), Salda(Id(suelta), 121m) },
            Conceptos = new[] { new { Concepto = "ComisionBancaria", Importe = 2.5m } },
        });

        (T(cobro, "numero"), N(cobro, "importe"), T(cobro, "tercero"), T(cobro, "estado")).Should().Be(($"CB{Ayudas.Hoy.Year}/000001", 239.5m, "Bar La Plaza SL", "Registrada"));
        T(cobro.GetProperty("cuenta"), "nombre").Should().Be("CaixaBank");
        (await AsientoAsync(c, Id(cobro))).Should().Equal(("572", 239.5m, 0m), ("430", 0m, 121m), ("430", 0m, 121m), ("626", 2.5m, 0m));
        T(L(await LeerAsync(c, $"{Operaciones}/{Id(cobro)}/asiento"), "apuntes")[0], "cuenta").Should().Be("57200001", "la subcuenta de CaixaBank");
        (await PendienteAsync(c, Id(suelta))).Should().Be(0m);
        (await PendienteAsync(c, aPlazos)).Should().Be(242m);

        // Queda por cobrar el primero y el tercero, en la cartera y en el informe.
        var cartera = await LeerAsync(c, "/tesoreria/cartera?sentido=Cobro");
        L(cartera, "lineas").Select(l => (Id(l, "documentoId"), N(l, "vencimiento"), N(l, "pendiente"))).Should().Equal((aPlazos, 1m, 121m), (aPlazos, 3m, 121m));
        L(await LeerAsync(c, "/informes/cartera-vencimientos"), "vencimientos").Select(v => (N(v, "numero"), N(v, "pendiente"))).Should().Equal((1m, 121m), (3m, 121m));

        // En la cuenta, lo que ha entrado de verdad sobre su saldo inicial.
        N(await LeerAsync(c, $"/tesoreria/cuentas-bancarias/{caixa}"), "saldoCalculado").Should().Be(1239.5m);
        var extracto = await LeerAsync(c, $"/tesoreria/cuentas-bancarias/{caixa}/movimientos");
        (N(extracto, "saldoAnterior"), N(extracto, "entradas"), N(extracto, "saldoFinal")).Should().Be((1000m, 239.5m, 1239.5m));

        // El segundo plazo ya no se cobra otra vez.
        (await RechazoAsync(await c.PostAsJsonAsync(Operaciones, new { Tipo = "Cobro", Partidas = new[] { Salda(aPlazos, 121m, 2) } }), HttpStatusCode.Conflict)).Should().Be("movimiento.sobrepago");
        (await RechazoAsync(await c.PostAsJsonAsync(Operaciones, new { Tipo = "Cobro", Partidas = new[] { Salda(aPlazos, 121m, 7) } }))).Should().Be("operacion.vencimiento_no_valido");
        (await RechazoAsync(await c.PostAsJsonAsync(Operaciones, new { Tipo = "Cobro", Partidas = Array.Empty<object>() }))).Should().Be("operacion.sin_partidas");
        (await RechazoAsync(await c.PostAsJsonAsync(Operaciones, new { Tipo = "Pago", Partidas = new[] { Salda(aPlazos, 121m, 1) } }))).Should().Be("operacion.sentido_no_valido");
    }

    [Fact]
    public async Task Al_anularlo_vuelve_a_deberse_y_su_asiento_se_revierte()
    {
        var (c, _, caixa, _) = await EmpresaAsync();
        var cliente = await ClienteAsync(c);
        var (una, otra) = (Id(await FacturaAsync(c, cliente, 100m)), Id(await FacturaAsync(c, cliente, 200m)));
        var cobro = Id(await CobrarAsync(c, caixa, Salda(una, 121m), Salda(otra, 242m)));

        // Deshacer solo uno de los dos no se puede: el banco los trajo juntos.
        var movimiento = Id(L(await LeerAsync(c, $"/facturas/{una}/saldo"), "movimientos").Single());
        (await RechazoAsync(await c.DeleteAsync(new Uri($"/tesoreria/movimientos/{movimiento}", UriKind.Relative)), HttpStatusCode.Conflict)).Should().Be("movimiento.de_operacion");

        (await RechazoAsync(await c.PostAsJsonAsync($"{Operaciones}/{cobro}/anular", new { Motivo = " " }))).Should().Be("operacion.sin_motivo");
        var anulado = await CrearAsync(c, $"{Operaciones}/{cobro}/anular", new { Motivo = "Transferencia devuelta" });

        (T(anulado, "estado"), T(anulado, "motivoAnulacion"), T(anulado, "anuladaPor")).Should().Be(("Anulada", "Transferencia devuelta", "Ana"));
        (await PendienteAsync(c, una) + await PendienteAsync(c, otra)).Should().Be(363m);
        var diario = L(await LeerAsync(c, $"/contabilidad/diario?ejercicio={Ayudas.Hoy.Year}"));
        diario.SelectMany(a => L(a, "apuntes")).Where(l => T(l, "cuentaCodigo")!.StartsWith("572", StringComparison.Ordinal)).Sum(l => N(l, "debe") - N(l, "haber")).Should().Be(0m);
        N(await LeerAsync(c, $"/tesoreria/cuentas-bancarias/{caixa}"), "saldoCalculado").Should().Be(1000m);
        (await RechazoAsync(await c.PostAsJsonAsync($"{Operaciones}/{cobro}/anular", new { Motivo = "Otra vez" }), HttpStatusCode.Conflict)).Should().Be("operacion.anulada");

        // El número no se repite, y el anulado sigue en la lista.
        T(await CobrarAsync(c, caixa, Salda(una, 121m)), "numero").Should().Be($"CB{Ayudas.Hoy.Year}/000002");
        L(await LeerAsync(c, $"{Operaciones}?tipo=Cobro"), "operaciones").Select(o => (T(o, "numero"), T(o, "estado"))).Should().Equal(($"CB{Ayudas.Hoy.Year}/000002", "Registrada"), ($"CB{Ayudas.Hoy.Year}/000001", "Anulada"));
        L(await LeerAsync(c, $"{Operaciones}?estado=Anulada"), "operaciones").Should().ContainSingle();
    }

    [Fact]
    public async Task Corregir_la_cuenta_rehace_el_asiento_sin_tocar_lo_que_salda()
    {
        var (c, _, caixa, ibercaja) = await EmpresaAsync();
        var factura = Id(await FacturaAsync(c, await ClienteAsync(c), 100m));
        var cobro = Id(await CobrarAsync(c, caixa, Salda(factura, 121m)));

        var corregido = await PonerAsync(c, $"{Operaciones}/{cobro}", new { CuentaBancariaId = ibercaja, Medio = "Transferencia", Referencia = "Ref. 12", Notas = "Se registró en otro banco" });

        (T(corregido.GetProperty("cuenta"), "nombre"), T(corregido, "referencia"), N(corregido, "importe")).Should().Be(("Ibercaja", "Ref. 12", 121m));
        (await AsientoAsync(c, cobro, 8)).Should().ContainSingle(a => a.Cuenta == "57200002" && a.Debe == 121m);
        (N(await LeerAsync(c, $"/tesoreria/cuentas-bancarias/{caixa}"), "saldoCalculado"), N(await LeerAsync(c, $"/tesoreria/cuentas-bancarias/{ibercaja}"), "saldoCalculado")).Should().Be((1000m, 121m));
        (await PendienteAsync(c, factura)).Should().Be(0m);
    }

    [Fact]
    public async Task Los_cobros_de_siempre_tambien_quedan_numerados_y_contabilizados()
    {
        var (c, _, caixa, ibercaja) = await EmpresaAsync();
        var cliente = await ClienteAsync(c);
        var (una, otra) = (Id(await FacturaAsync(c, cliente, 100m)), Id(await FacturaAsync(c, cliente, 200m)));

        var hecho = Id(L(await CrearAsync(c, "/cobros", new { facturaId = una, importe = 121m, fecha = Ayudas.Hoy, metodo = "Transferencia", cuentaBancariaId = ibercaja }), "movimientos").Single(), "operacionId");
        T(await LeerAsync(c, $"{Operaciones}/{hecho}"), "numero").Should().Be($"CB{Ayudas.Hoy.Year}/000001");
        (await AsientoAsync(c, hecho, 8)).Should().Equal(("57200002", 121m, 0m), ("430", 0m, 121m));

        // Sin decir la cuenta, la predeterminada; en efectivo, la caja de la empresa.
        var enCaixa = Id(L(await CrearAsync(c, "/cobros", new { facturaId = otra, importe = 42m, fecha = Ayudas.Hoy, metodo = "Transferencia" }), "movimientos").Single(), "operacionId");
        T((await LeerAsync(c, $"{Operaciones}/{enCaixa}")).GetProperty("cuenta"), "nombre").Should().Be("CaixaBank");
        var enEfectivo = Id(L(await CrearAsync(c, "/cobros", new { facturaId = otra, importe = 200m, fecha = Ayudas.Hoy, metodo = "Efectivo" }), "movimientos").Single(m => N(m, "importe") == 200m), "operacionId");
        (await AsientoAsync(c, enEfectivo)).Should().Equal(("570", 200m, 0m), ("430", 0m, 200m));

        // Deshecho desde la factura, queda anulado.
        var movimiento = Id(L(await LeerAsync(c, $"/facturas/{una}/saldo"), "movimientos").Single());
        await JsonAsync(await c.DeleteAsync(new Uri($"/tesoreria/movimientos/{movimiento}", UriKind.Relative)));
        T(await LeerAsync(c, $"{Operaciones}/{hecho}"), "estado").Should().Be("Anulada");
        N(await LeerAsync(c, $"/tesoreria/cuentas-bancarias/{caixa}"), "saldoCalculado").Should().Be(1042m);
    }

    // ------------------------------------------------------------------ Pagos, traspasos y movimientos directos

    [Fact]
    public async Task Un_pago_junta_facturas_de_un_proveedor_con_su_descuento()
    {
        var (c, _, caixa, _) = await EmpresaAsync();
        var proveedor = await ProveedorAsync(c);
        var (una, otra) = (await CompraAsync(c, proveedor, 100m, "F-1"), await CompraAsync(c, proveedor, 200m, "F-2"));

        var cartera = await LeerAsync(c, $"/tesoreria/cartera?sentido=Pago&tercero={proveedor}");
        (N(cartera, "pendiente"), L(cartera, "lineas").Length).Should().Be((363m, 2));
        L(await LeerAsync(c, "/tesoreria/cartera?sentido=Pago&texto=F-2"), "lineas").Should().ContainSingle(l => Id(l, "documentoId") == otra);

        var pago = await CrearAsync(c, Operaciones, new
        {
            Tipo = "Pago", CuentaBancariaId = caixa, Medio = "Transferencia", Partidas = new[] { Salda(una, 121m, tipo: "Gasto"), Salda(otra, 242m, tipo: "Gasto") },
            Conceptos = new[] { new { Concepto = "ProntoPagoObtenido", Importe = 3m } },
        });

        (T(pago, "numero"), N(pago, "importe"), T(pago, "tercero")).Should().Be(($"PG{Ayudas.Hoy.Year}/000001", 360m, "Riegos Mula SL"));
        (await AsientoAsync(c, Id(pago))).Should().Equal(("572", 0m, 360m), ("400", 121m, 0m), ("400", 242m, 0m), ("606", 0m, 3m));
        L(await LeerAsync(c, "/tesoreria/cartera?sentido=Pago"), "lineas").Should().BeEmpty();
        N(await LeerAsync(c, $"/tesoreria/cuentas-bancarias/{caixa}"), "saldoCalculado").Should().Be(640m);
    }

    [Fact]
    public async Task Un_abono_se_descuenta_en_el_mismo_cobro()
    {
        var (c, _, caixa, _) = await EmpresaAsync();
        var cliente = await ClienteAsync(c);
        var emitida = await FacturaAsync(c, cliente, 100m);
        var pagada = Id(emitida);
        await CobrarAsync(c, caixa, Salda(pagada, 121m));
        await CrearAsync(c, "/facturas/rectificar", new { FacturaIds = new[] { pagada }, Metodo = "Diferencias", Causa = "DescuentoPosterior", Lineas = new[] { new { LineaId = Id(L(emitida, "lineas").Single()), Cantidad = 1m, PrecioUnitario = 80m } } });
        var nueva = Id(await FacturaAsync(c, cliente, 200m));

        var cartera = await LeerAsync(c, "/tesoreria/cartera?sentido=Cobro");
        (N(cartera, "pendiente"), N(cartera, "aFavor")).Should().Be((242m, 24.2m));
        var abono = L(cartera, "lineas").Single(l => N(l, "pendiente") < 0m);

        var cobro = await CobrarAsync(c, caixa, Salda(nueva, 242m), Salda(Id(abono, "documentoId"), -24.2m));

        N(cobro, "importe").Should().Be(217.8m);
        (await AsientoAsync(c, Id(cobro))).Should().BeEquivalentTo([("572", 217.8m, 0m), ("430", 0m, 242m), ("430", 24.2m, 0m)]);
        L(await LeerAsync(c, "/tesoreria/cartera?sentido=Cobro"), "lineas").Should().BeEmpty();
    }

    [Fact]
    public async Task Un_traspaso_y_un_movimiento_directo()
    {
        var (c, _, caixa, ibercaja) = await EmpresaAsync();

        var traspaso = await CrearAsync(c, Operaciones, new { Tipo = "Traspaso", CuentaBancariaId = caixa, DestinoCuentaId = ibercaja, Importe = 400m, Conceptos = new[] { new { Concepto = "ComisionBancaria", Importe = 1.2m } } });
        (T(traspaso, "numero"), N(traspaso, "importe"), N(traspaso, "importeDestino")).Should().Be(($"MT{Ayudas.Hoy.Year}/00001", 401.2m, 400m));
        (await AsientoAsync(c, Id(traspaso), 8)).Select(a => (a.Cuenta[..3], a.Debe, a.Haber)).Should().Equal(("572", 0m, 401.2m), ("572", 400m, 0m), ("626", 1.2m, 0m));

        var intereses = await CrearAsync(c, Operaciones, new
        {
            Tipo = "Apunte", CuentaBancariaId = ibercaja, Referencia = "Liquidación trimestral",
            Conceptos = new object[] { new { Concepto = "InteresesAcreedores", Importe = 10m }, new { Concepto = "Retencion", Importe = 1.9m } },
        });
        (T(intereses, "numero"), N(intereses, "importe")).Should().Be(($"MT{Ayudas.Hoy.Year}/00002", 8.1m));
        (await AsientoAsync(c, Id(intereses))).Should().Equal(("572", 8.1m, 0m), ("769", 0m, 10m), ("473", 1.9m, 0m));

        (N(await LeerAsync(c, $"/tesoreria/cuentas-bancarias/{caixa}"), "saldoCalculado"), N(await LeerAsync(c, $"/tesoreria/cuentas-bancarias/{ibercaja}"), "saldoCalculado")).Should().Be((598.8m, 408.1m));
        N(await LeerAsync(c, "/tesoreria/posicion"), "calculado").Should().Be(1006.9m);
        L(await LeerAsync(c, $"/tesoreria/cuentas-bancarias/{ibercaja}/movimientos"), "movimientos").Select(m => (N(m, "importe"), N(m, "saldo"))).Should().Equal((400m, 400m), (8.1m, 408.1m));

        (await RechazoAsync(await c.PostAsJsonAsync(Operaciones, new { Tipo = "Traspaso", CuentaBancariaId = caixa, DestinoCuentaId = caixa, Importe = 1m }))).Should().Be("operacion.misma_cuenta");
        (await RechazoAsync(await c.PostAsJsonAsync(Operaciones, new { Tipo = "Apunte", CuentaBancariaId = caixa }))).Should().Be("operacion.sin_conceptos");
        (await RechazoAsync(await c.PostAsJsonAsync(Operaciones, new { Tipo = "Apunte", CuentaBancariaId = caixa, Conceptos = new[] { new { Concepto = "Otro", Importe = 5m } } }))).Should().Be("operacion.concepto_no_valido");
        (await RechazoAsync(await c.DeleteAsync(new Uri($"/tesoreria/cuentas-bancarias/{ibercaja}", UriKind.Relative)), HttpStatusCode.Conflict)).Should().Be("cuenta.en_uso");
    }

    // ------------------------------------------------------------------ Caja

    [Fact]
    public async Task Todo_lo_de_una_caja_va_en_el_asiento_de_su_cierre()
    {
        var (c, _, caixa, _) = await EmpresaAsync();
        var cliente = await ClienteAsync(c);
        var factura = Id(await FacturaAsync(c, cliente, 100m));
        var caja = Id(await CrearAsync(c, "/cajas", new { Codigo = "01", Nombre = "Tienda", FondoHabitual = 100m }));
        await CrearAsync(c, $"/cajas/{caja}/abrir", new { Fondo = 100m });
        foreach (var (metodo, precio) in new[] { ("Efectivo", 60m), ("Efectivo", 40m), ("Tarjeta", 24.2m) })
        {
            await CrearAsync(c, "/tickets", new { CajaId = caja, Lineas = new[] { new { Descripcion = "Encargo", Cantidad = 1m, PrecioConIva = precio, CodigoIva = "IVA21" } }, Cobros = new[] { new { Metodo = metodo, Importe = precio } } });
        }

        var enCaja = await CrearAsync(c, Operaciones, new { Tipo = "Cobro", CajaId = caja, Medio = "Efectivo", Partidas = new[] { Salda(factura, 121m) } });
        T(enCaja.GetProperty("caja"), "nombre").Should().Be("Tienda");
        T(await LeerAsync(c, $"{Operaciones}/{Id(enCaja)}/asiento"), "estado").Should().BeNull("se contabiliza al cerrar la caja");

        // Se ingresa parte en el banco: es un traspaso, y sale de la caja.
        var ingreso = await CrearAsync(c, Operaciones, new { Tipo = "Traspaso", CajaId = caja, DestinoCuentaId = caixa, Importe = 150m });
        (await RechazoAsync(await c.PostAsJsonAsync(Operaciones, new { Tipo = "Cobro", CajaId = caja, Medio = "Efectivo", Partidas = new[] { Salda(factura, 1m) }, Conceptos = new[] { new { Concepto = "Perdida", Importe = 1m } } })))
            .Should().Be("operacion.gastos_en_caja");
        (await RechazoAsync(await c.PostAsJsonAsync(Operaciones, new { Tipo = "Traspaso", CajaId = caja, DestinoCuentaId = caixa, Importe = 900m }), HttpStatusCode.Conflict)).Should().Be("caja.no_hay_tanto");

        // Hay 100 + 60 + 40 + 121 − 150 = 171; se cuentan 170 y se dejan 100 para mañana.
        var cierre = await CrearAsync(c, $"/cajas/{caja}/cerrar", new { Contado = new[] { new { Metodo = "Efectivo", Importe = 170m }, new { Metodo = "Tarjeta", Importe = 24.2m } }, FondoFinal = 100m, Nota = "Falta un euro" });
        var asiento = await LeerAsync(c, $"{Operaciones}/{Id(enCaja)}/asiento");
        T(asiento, "estado").Should().Be("Contabilizado", "{0}", asiento);
        var apuntes = L(asiento, "apuntes").Select(a => (Cuenta: T(a, "cuenta")!, Debe: N(a, "debe"), Haber: N(a, "haber"))).ToArray();
        apuntes.Sum(a => a.Debe).Should().Be(apuntes.Sum(a => a.Haber));
        decimal Saldo(string cuenta) => apuntes.Where(a => a.Cuenta.StartsWith(cuenta, StringComparison.Ordinal)).Sum(a => a.Debe - a.Haber);

        // En la caja queda el fondo; lo retirado pasa al efectivo de la empresa y la tarjeta va al banco predeterminado.
        (Saldo("57000001"), Saldo("57200001"), Saldo("430"), Saldo("659")).Should().Be((100m, 174.2m, -245.2m, 1m));
        T(await LeerAsync(c, $"{Operaciones}/{Id(ingreso)}/asiento"), "asientoId").Should().Be(T(asiento, "asientoId"));
        N(await LeerAsync(c, $"/tesoreria/cuentas-bancarias/{caixa}"), "saldoCalculado").Should().Be(1174.2m);
        (await RechazoAsync(await c.PostAsJsonAsync($"{Operaciones}/{Id(enCaja)}/anular", new { Motivo = "Error" }), HttpStatusCode.Conflict)).Should().Be("movimiento.caja_cerrada");

        // Al volver a abrirlo no queda asentado, y al cerrarlo sale otro asiento con lo que se cuente.
        await CrearAsync(c, $"/cajas/cierres/{Id(cierre)}/reabrir", new { Motivo = "Billete encontrado" });
        T(await LeerAsync(c, $"{Operaciones}/{Id(enCaja)}/asiento"), "estado").Should().BeNull();
        await CrearAsync(c, $"/cajas/{caja}/cerrar", new { Contado = new[] { new { Metodo = "Efectivo", Importe = 171m }, new { Metodo = "Tarjeta", Importe = 24.2m } }, FondoFinal = 100m });
        var otro = await LeerAsync(c, $"{Operaciones}/{Id(enCaja)}/asiento");
        L(otro, "apuntes").Should().NotContain(a => T(a, "cuenta")!.StartsWith("659", StringComparison.Ordinal));
        T(otro, "asientoId").Should().NotBe(T(asiento, "asientoId"));
    }

    // ------------------------------------------------------------------ Quién y cuándo

    [Fact]
    public async Task Quien_solo_cobra_no_ve_ni_deshace_los_pagos()
    {
        var (c, empresa, caixa, _) = await EmpresaAsync();
        var factura = Id(await FacturaAsync(c, await ClienteAsync(c), 100m));
        var compra = await CompraAsync(c, await ProveedorAsync(c), 100m, "F-1");
        var pago = Id(await CrearAsync(c, Operaciones, new { Tipo = "Pago", CuentaBancariaId = caixa, Partidas = new[] { Salda(compra, 121m, tipo: "Gasto") } }));
        var marta = await EntraAsync(c, empresa, "cobro.registrar", "factura.leer");

        await CobrarAsync(marta, caixa, Salda(factura, 121m));
        L(await LeerAsync(marta, Operaciones), "operaciones").Should().ContainSingle(o => T(o, "tipo") == "Cobro");
        foreach (var ruta in new[] { $"{Operaciones}/{pago}", $"{Operaciones}?tipo=Pago", "/tesoreria/cartera?sentido=Pago" })
        {
            (await RechazoAsync(await marta.GetAsync(new Uri(ruta, UriKind.Relative)), HttpStatusCode.Forbidden)).Should().Be("tesoreria.sin_permiso");
        }

        (await RechazoAsync(await marta.PostAsJsonAsync($"{Operaciones}/{pago}/anular", new { Motivo = "Error" }), HttpStatusCode.Forbidden)).Should().Be("tesoreria.sin_permiso");
        (await RechazoAsync(await marta.PostAsJsonAsync(Operaciones, new { Tipo = "Traspaso" }), HttpStatusCode.Forbidden)).Should().Be("tesoreria.sin_permiso");
        var delPago = Id(L(await LeerAsync(c, $"/gastos/{compra}/saldo"), "movimientos").Single());
        (await marta.DeleteAsync(new Uri($"/tesoreria/movimientos/{delPago}", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Quien_solo_consulta_los_ve_pero_no_los_toca()
    {
        var (c, empresa, caixa, _) = await EmpresaAsync();
        var compra = await CompraAsync(c, await ProveedorAsync(c), 100m, "F-1");
        var pago = Id(await CrearAsync(c, Operaciones, new { Tipo = "Pago", CuentaBancariaId = caixa, Partidas = new[] { Salda(compra, 21m, tipo: "Gasto") } }));
        var marta = await EntraAsync(c, empresa, "informe.leer");

        L(await LeerAsync(marta, "/tesoreria/cartera?sentido=Pago"), "lineas").Should().ContainSingle(l => N(l, "pendiente") == 100m);
        L(await LeerAsync(marta, Operaciones), "operaciones").Should().ContainSingle(o => T(o, "tipo") == "Pago");
        Id(await LeerAsync(marta, $"{Operaciones}/{pago}")).Should().Be(pago);
        (await marta.GetAsync(new Uri($"{Operaciones}/{pago}/pdf", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.OK);
        (await RechazoAsync(await marta.PutAsJsonAsync($"{Operaciones}/{pago}", new { Notas = "Mía" }), HttpStatusCode.Forbidden)).Should().Be("tesoreria.sin_permiso");
        (await RechazoAsync(await marta.PostAsJsonAsync($"{Operaciones}/{pago}/anular", new { Motivo = "Error" }), HttpStatusCode.Forbidden)).Should().Be("tesoreria.sin_permiso");
        (await RechazoAsync(await marta.PostAsJsonAsync(Operaciones, new { Tipo = "Traspaso" }), HttpStatusCode.Forbidden)).Should().Be("tesoreria.sin_permiso");
    }

    [Fact]
    public async Task El_justificante_dice_lo_que_salda_y_lo_que_pasa_por_el_banco()
    {
        var (c, _, caixa, ibercaja) = await EmpresaAsync();
        var factura = await FacturaAsync(c, await ClienteAsync(c), 100m);
        var cobro = await CrearAsync(c, Operaciones, new
        {
            Tipo = "Cobro", CuentaBancariaId = caixa, Medio = "Transferencia", Referencia = "TRF 8841", Partidas = new[] { Salda(Id(factura), 121m) }, Conceptos = new[] { new { Concepto = "ComisionBancaria", Importe = 2.5m } },
        });
        var traspaso = await CrearAsync(c, Operaciones, new { Tipo = "Traspaso", CuentaBancariaId = caixa, DestinoCuentaId = ibercaja, Importe = 50m });

        var texto = await JustificanteAsync(c, Id(cobro));
        texto.Should().ContainAll("Justificante de cobro", T(cobro, "numero"), T(factura, "numeroCompleto"), "Bar La Plaza SL", "CaixaBank", "TRF 8841", "121,00", "2,50", "118,50").And.NotContain("ANULADO");
        (await JustificanteAsync(c, Id(traspaso))).Should().ContainAll("Traspaso entre cuentas", "CaixaBank", "Ibercaja", "50,00");

        await CrearAsync(c, $"{Operaciones}/{Id(cobro)}/anular", new { Motivo = "Importe equivocado" });
        (await JustificanteAsync(c, Id(cobro))).Should().ContainAll("ANULADO", "Importe equivocado");
    }

    private static async Task<string> JustificanteAsync(HttpClient c, Guid operacion)
    {
        var r = await c.GetAsync(new Uri($"{Operaciones}/{operacion}/pdf", UriKind.Relative));
        r.StatusCode.Should().Be(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());
        using var pdf = PdfDocument.Open(await r.Content.ReadAsByteArrayAsync());
        return string.Join('\n', pdf.GetPages().Select(p => string.Join(' ', p.GetWords().Select(w => w.Text))));
    }

    [Fact]
    public async Task Con_el_periodo_cerrado_no_se_registra_ni_se_anula()
    {
        var (c, _, caixa, _) = await EmpresaAsync();
        var factura = Id(await FacturaAsync(c, await ClienteAsync(c), 100m));
        var cobro = Id(await CobrarAsync(c, caixa, Salda(factura, 21m)));
        await PonerAsync(c, "/parametros/bloqueos", new[] { new { Tipo = "Cobro", Fecha = Ayudas.Hoy } });

        (await RechazoAsync(await c.PostAsJsonAsync(Operaciones, new { Tipo = "Cobro", Partidas = new[] { Salda(factura, 10m) } }))).Should().Be("operacion.periodo_bloqueado");
        (await RechazoAsync(await c.PostAsJsonAsync("/cobros", new { facturaId = factura, importe = 10m, fecha = Ayudas.Hoy }))).Should().Be("movimiento.periodo_bloqueado");
        (await RechazoAsync(await c.PostAsJsonAsync($"{Operaciones}/{cobro}/anular", new { Motivo = "Error" }), HttpStatusCode.Conflict)).Should().Be("operacion.periodo_bloqueado");
        await CrearAsync(c, Operaciones, new { Tipo = "Traspaso", CuentaBancariaId = caixa, DestinoCuentaId = Id(L(await LeerAsync(c, "/tesoreria/cuentas-bancarias")).Single(b => Id(b) != caixa)), Importe = 5m });
    }

    [Fact]
    public async Task Dos_que_cobran_lo_mismo_a_la_vez_lo_cobran_una_vez()
    {
        var (c, empresa, caixa, _) = await EmpresaAsync();
        var factura = Id(await FacturaAsync(c, await ClienteAsync(c), 100m));

        var a = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => c.PostAsJsonAsync(Operaciones, new { Tipo = "Cobro", CuentaBancariaId = caixa, Partidas = new[] { Salda(factura, 121m) } })));

        a.Count(r => r.StatusCode == HttpStatusCode.Created).Should().Be(1);
        a.Where(r => r.StatusCode != HttpStatusCode.Created).Should().OnlyContain(r => r.StatusCode == HttpStatusCode.Conflict);
        await using var bd = new NpgsqlConnection(FabricaApiPruebas.Conexion);
        await bd.OpenAsync();
        await using var cuenta = new NpgsqlCommand("SELECT count(*) FROM tesoreria.operacion WHERE empresa_id = @e", bd);
        cuenta.Parameters.AddWithValue("e", empresa);
        (await cuenta.ExecuteScalarAsync()).Should().Be(1L);
    }

    // ------------------------------------------------------------------ Remesas

    [Fact]
    public async Task El_cobro_de_una_remesa_es_uno_y_el_adeudo_devuelto_es_otra_operacion()
    {
        var (c, _, _, _) = await EmpresaAsync();
        await PonerAsync(c, "/empresas/actual/cobro", new { Iban = "ES9121000418450200051332", IdentificadorAcreedor = "ES97000B12345678" });
        var cliente = Id(await CrearAsync(c, "/clientes", new { Nombre = "Almacenes Turia SL", NifFiscal = "B12345674", Iban = "ES7620770024003102575766", MandatoReferencia = "MND-77", MandatoFecha = "2025-01-10" }));
        var (una, otra) = (Id(await FacturaAsync(c, cliente, 100m)), Id(await FacturaAsync(c, cliente, 200m)));
        var remesa = Id(await CrearAsync(c, "/tesoreria/remesa", new { FacturaIds = new[] { una, otra }, FechaCobro = Ayudas.Hoy }), "remesaId");

        (await RechazoAsync(await c.PostAsJsonAsync(Operaciones, new { Tipo = "Cobro", Partidas = new[] { Salda(una, 121m) } }), HttpStatusCode.Conflict)).Should().Be("movimiento.en_remesa");
        await JsonAsync(await c.PostAsync(new Uri($"/tesoreria/remesas/{remesa}/cobrar", UriKind.Relative), null));

        var cobro = L(await LeerAsync(c, $"{Operaciones}?origen=Remesa"), "operaciones").Single();
        (N(cobro, "importe"), N(cobro, "cuantosDocumentos"), T(cobro, "cuenta")).Should().Be((363m, 2m, "CaixaBank"));
        (await AsientoAsync(c, Id(cobro))).Should().BeEquivalentTo([("572", 363m, 0m), ("430", 0m, 121m), ("430", 0m, 242m)]);

        // Devuelto uno, el cobro sigue entero: la devolución es otro movimiento de la cuenta, con su asiento.
        var linea = L(await LeerAsync(c, $"/tesoreria/remesas/{remesa}"), "lineas").Single(l => N(l, "importe") == 121m);
        await JsonAsync(await c.PostAsJsonAsync($"/tesoreria/remesas/{remesa}/lineas/{Id(linea)}/devolver", new { Motivo = "Sin fondos" }));
        (await AsientoAsync(c, Id(cobro))).Should().HaveCount(3);
        var devolucion = L(await LeerAsync(c, $"{Operaciones}?origen=Remesa"), "operaciones").Single(o => Id(o) != Id(cobro));
        (N(devolucion, "importe"), T(devolucion, "tipo"), T(devolucion, "medio")).Should().Be((-121m, "Cobro", "Devolución de la remesa nº 1"));
        (await AsientoAsync(c, Id(devolucion))).Should().BeEquivalentTo([("572", 0m, 121m), ("430", 121m, 0m)]);
        (await RechazoAsync(await c.PostAsJsonAsync($"{Operaciones}/{Id(cobro)}/anular", new { Motivo = "Error" }), HttpStatusCode.Conflict)).Should().Be("remesa.linea_devuelta");
        (await PendienteAsync(c, una)).Should().Be(121m);
    }
}
