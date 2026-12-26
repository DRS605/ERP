using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Los pagarés, los cheques y las letras, recibidos y emitidos: registro, cobro, devolución, renovación y anulación, con sus asientos y su efecto en la cartera.</summary>
public sealed class PagaresYChequesEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private const string Efectos = "/tesoreria/efectos";
    private const string Operaciones = "/tesoreria/operaciones";
    private readonly FabricaApiPruebas _fabrica;

    public PagaresYChequesEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    // ------------------------------------------------------------------ Ayudas

    private static async Task<JsonElement> LeerAsync(HttpClient c, string ruta) => await c.GetFromJsonAsync<JsonElement>(ruta);

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage resp)
    {
        resp.IsSuccessStatusCode.Should().BeTrue("{0}", await resp.Content.ReadAsStringAsync());
        return resp.StatusCode == HttpStatusCode.NoContent ? default : await resp.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<JsonElement> CrearAsync(HttpClient c, string ruta, object cuerpo) => await JsonAsync(await c.PostAsJsonAsync(ruta, cuerpo));

    private static async Task<JsonElement> PonerAsync(HttpClient c, string ruta, object cuerpo) => await JsonAsync(await c.PutAsJsonAsync(ruta, cuerpo));

    private static async Task<string> RechazoAsync(HttpResponseMessage resp, HttpStatusCode estado = HttpStatusCode.Conflict)
    {
        resp.StatusCode.Should().Be(estado, await resp.Content.ReadAsStringAsync());
        return (await resp.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("codigo").GetString()!;
    }

    private static async Task<string> RechazoAsync(HttpClient c, string ruta, object cuerpo, HttpStatusCode estado = HttpStatusCode.Conflict) => await RechazoAsync(await c.PostAsJsonAsync(ruta, cuerpo), estado);

    private static Guid Id(JsonElement e, string nombre = "id") => e.GetProperty(nombre).GetGuid();

    private static decimal N(JsonElement e, string nombre) => e.GetProperty(nombre).GetDecimal();

    private static string? T(JsonElement e, string nombre) => e.GetProperty(nombre).GetString();

    private static bool Nulo(JsonElement e, string nombre) => e.GetProperty(nombre).ValueKind == JsonValueKind.Null;

    private static JsonElement[] L(JsonElement e, string? nombre = null) => (nombre is null ? e : e.GetProperty(nombre)).EnumerateArray().ToArray();

    private static string Dia(int dias) => Ayudas.Hoy.AddDays(dias).ToString("yyyy-MM-dd");

    private sealed record Escena(HttpClient C, Guid Empresa, Guid Cuenta, Guid Cliente);

    /// <summary>Empresa con toda la contabilidad, una cuenta bancaria y un cliente.</summary>
    private async Task<Escena> PrepararAsync()
    {
        var (c, empresa) = await Ayudas.ConEmpresaAsync(_fabrica);
        await PonerAsync(c, "/contabilidad/modo", new { Modo = "Completo" });
        await PonerAsync(c, "/contabilidad/contabilizacion-automatica", new { Automatica = true });
        var cuenta = Id(await CrearAsync(c, "/tesoreria/cuentas-bancarias", new { Alias = "CaixaBank", Iban = "ES9121000418450200051332", SaldoInicial = 1000m, FechaSaldoInicial = "2020-01-01" }));
        var cliente = Id(await CrearAsync(c, "/clientes", new { Nombre = "Almacenes Turia SL", NifFiscal = "B12345674" }));
        return new Escena(c, empresa, cuenta, cliente);
    }

    private static async Task<Guid> FacturaAsync(Escena e, decimal baseImponible, Guid? cliente = null) =>
        Id(await CrearAsync(e.C, "/facturas", new { ClienteId = cliente ?? e.Cliente, Lineas = new[] { new { Cantidad = 1m, Descripcion = "Servicio", PrecioUnitario = baseImponible, CodigoIva = "IVA21" } } }));

    private static async Task<(Guid Proveedor, Guid Factura)> CompraAsync(Escena e, decimal baseImponible = 100m, string numero = "V-1")
    {
        var proveedor = Id(await CrearAsync(e.C, "/proveedores", new { Nombre = "Envases Levante SL", NifFiscal = "A28123453" }));
        return (proveedor, Id(await CrearAsync(e.C, "/gastos", new { Concepto = "Film", ProveedorId = proveedor, NumeroFacturaProveedor = numero, BaseImponible = baseImponible, CodigoIva = "IVA21", Fecha = Ayudas.Hoy })));
    }

    private static object De(Guid documento, decimal? importe = null, string tipo = "Factura") => new { Tipo = tipo, DocumentoId = documento, Importe = importe };

    private static object Alta(object[] vencimientos, object[] efectos, string sentido = "Cobro", Guid? cuenta = null) =>
        new { Sentido = sentido, Vencimientos = vencimientos, Efectos = efectos, CuentaBancariaId = cuenta };

    private static async Task<JsonElement> RecibirAsync(Escena e, Guid factura, string numero = "8200123", int dias = 60, string clase = "Pagare", decimal? importe = null) =>
        L(await CrearAsync(e.C, Efectos, Alta([De(factura, importe)], [new { Clase = clase, Numero = numero, Vencimiento = Dia(dias), Entidad = "Cajamar" }]))).Single();

    private static async Task<(string Cuenta, decimal Debe, decimal Haber)[]> AsientoAsync(HttpClient c, string ruta, int cifras = 4)
    {
        var asiento = await LeerAsync(c, $"{ruta}/asiento");
        // Las del banco son la subcuenta de cada una: 57200001.
        string Corta(string cuenta) => cuenta.StartsWith("572", StringComparison.Ordinal) ? "572" : cuenta.Length > cifras ? cuenta[..cifras] : cuenta;
        return L(asiento, "apuntes").Select(a => (Corta(T(a, "cuenta")!), N(a, "debe"), N(a, "haber"))).ToArray();
    }

    private static async Task<(string, decimal, decimal)[][]> DiarioAsync(HttpClient c) => L(await LeerAsync(c, $"/contabilidad/diario?ejercicio={Ayudas.Hoy.Year}"))
        .Select(a => L(a, "apuntes").Select(p => (T(p, "cuentaCodigo")!, N(p, "debe"), N(p, "haber"))).ToArray()).ToArray();

    private static async Task<decimal> PendienteAsync(HttpClient c, Guid factura) => N(await LeerAsync(c, $"/facturas/{factura}/saldo"), "pendiente");

    private static async Task<JsonElement[]> CarteraAsync(HttpClient c, string sentido = "Cobro") => L(await LeerAsync(c, $"/tesoreria/cartera?sentido={sentido}"), "lineas");

    private async Task<HttpClient> EntraAsync(Escena e, params string[] permisos)
    {
        var rol = T(await CrearAsync(e.C, "/roles", new { nombre = string.Join('-', permisos), permisos }), "codigo");
        var email = Ayudas.EmailUnico();
        var invitado = await CrearAsync(e.C, "/usuarios/invitar", new { Email = email, Nombre = "Marta", Rol = rol });
        var suyo = _fabrica.CreateClient();
        await JsonAsync(await suyo.PostAsJsonAsync("/auth/restablecer", new { Token = T(invitado, "enlaceContrasena"), NuevaContrasena = "contrasena123" }));
        suyo.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", T(await CrearAsync(suyo, "/auth/login", new { Email = email, Contrasena = "contrasena123" }), "token"));
        suyo.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", T(await JsonAsync(await suyo.PostAsync(new Uri($"/empresas/{e.Empresa}/seleccionar", UriKind.Relative), null)), "token"));
        return suyo;
    }

    // ------------------------------------------------------------------ Recibidos

    [Fact]
    public async Task Un_pagare_recibido_documenta_la_factura_sin_saldarla_hasta_que_se_cobra()
    {
        var e = await PrepararAsync();
        var c = e.C;
        var (una, otra) = (await FacturaAsync(e, 100m), await FacturaAsync(e, 200m));
        var pagare = L(await CrearAsync(c, Efectos, new
        {
            Sentido = "Cobro", Vencimientos = new[] { De(una), De(otra) }, CuentaBancariaId = e.Cuenta, Notas = "Recibido por correo",
            Efectos = new[] { new { Clase = "Pagare", Numero = "8200123", Vencimiento = Dia(60), Iban = "ES1720852066623456789011" } },
        })).Single();
        (T(pagare, "nombre"), N(pagare, "importe"), T(pagare, "tercero"), T(pagare, "situacion"), N(pagare, "registro"), T(pagare, "cuenta")).Should().Be(("Pagaré nº 8200123", 363m, "Almacenes Turia SL", "En cartera", 1m, "CaixaBank"));
        T(pagare, "entidad").Should().NotBeNullOrEmpty("sale de su IBAN");
        L(pagare, "partidas").Should().HaveCount(2);

        // La deuda pasa a efectos comerciales en cartera, pero las facturas siguen sin cobrar y vencen cuando el pagaré.
        var id = Id(pagare);
        (await AsientoAsync(c, $"{Efectos}/{id}")).Should().BeEquivalentTo([("4310", 363m, 0m), ("430", 0m, 121m), ("430", 0m, 242m)]);
        (await PendienteAsync(c, una)).Should().Be(121m);
        var cartera = await CarteraAsync(c);
        cartera.Should().HaveCount(2).And.OnlyContain(l => T(l, "vence") == Dia(60) && !l.GetProperty("libre").GetBoolean());
        T(cartera[0].GetProperty("efecto"), "nombre").Should().Be("Pagaré nº 8200123");

        // Mientras, no se cobra por otro lado, ni se remesa, ni se anula la factura, ni se documenta dos veces.
        (await RechazoAsync(c, "/cobros", new { FacturaId = una, Importe = 121m, Metodo = "Transferencia" })).Should().Be("movimiento.en_remesa");
        (await RechazoAsync(c, Operaciones, new { Tipo = "Cobro", CuentaBancariaId = e.Cuenta, Partidas = new[] { new { Tipo = "Factura", DocumentoId = una, Importe = 121m, Vencimiento = 1 } } })).Should().Be("movimiento.en_remesa");
        (await RechazoAsync(c, $"/facturas/{una}/anular", new { Motivo = "Error" })).Should().Be("factura.en_remesa");
        (await RechazoAsync(c, Efectos, Alta([De(una)], [new { Numero = "77" }]))).Should().Be("efecto.sin_pendiente");
        var plazo = L(await LeerAsync(c, $"/facturas/{una}/cobro"), "vencimientos").Single();
        (T(L(plazo, "efectos").Single(), "numero"), N(plazo, "pendiente")).Should().Be(("8200123", 121m));

        // El banco lo abona con su comisión.
        var cobrado = L(await CrearAsync(c, $"{Efectos}/liquidar", new { Efectos = new[] { id }, Gastos = new { Comisiones = 3m } })).Single();
        (T(cobrado, "estado"), T(cobrado, "situacion"), T(cobrado, "fechaLiquidacion")).Should().Be(("Liquidado", "Cobrado", Dia(0)));
        var cobro = Id(cobrado.GetProperty("operacion"));
        (await AsientoAsync(c, $"{Operaciones}/{cobro}")).Should().BeEquivalentTo([("572", 360m, 0m), ("626", 3m, 0m), ("4310", 0m, 121m), ("4310", 0m, 242m)]);
        T(await LeerAsync(c, $"{Operaciones}/{cobro}"), "origen").Should().Be("Efecto");
        (await PendienteAsync(c, una)).Should().Be(0m);
        (await CarteraAsync(c)).Should().BeEmpty();

        // Su cobro se deshace anulando la operación, y vuelve a la cartera.
        await CrearAsync(c, $"{Operaciones}/{cobro}/anular", new { Motivo = "Todavía no lo han abonado" });
        (T(await LeerAsync(c, $"{Efectos}/{id}"), "estado"), await PendienteAsync(c, una)).Should().Be(("EnCartera", 121m));
        (await CarteraAsync(c)).Should().HaveCount(2);
    }

    [Fact]
    public async Task El_que_devuelve_el_banco_despues_de_cobrado_deja_la_factura_pendiente_con_sus_gastos()
    {
        var e = await PrepararAsync();
        var c = e.C;
        var factura = await FacturaAsync(e, 100m);
        var id = Id(await RecibirAsync(e, factura));
        await CrearAsync(c, $"{Efectos}/liquidar", new { Efectos = new[] { id } });
        var devuelto = L(await CrearAsync(c, $"{Efectos}/devolver", new { Efectos = new[] { new { Id = id, Motivo = "Falta de fondos", Gastos = 6m } }, Repercutir = true })).Single();
        (T(devuelto, "estado"), T(devuelto, "motivoDevolucion"), N(devuelto, "gastosDevolucion"), devuelto.GetProperty("gastosRepercutidos").GetBoolean()).Should().Be(("Devuelto", "Falta de fondos", 6m, true));
        var devolucion = Id(devuelto.GetProperty("operacionDevolucion"));
        (await AsientoAsync(c, $"{Operaciones}/{devolucion}")).Should().BeEquivalentTo([("572", 0m, 127m), ("430", 121m, 0m), ("626", 6m, 0m)], "vuelve a la cuenta del cliente");

        // En la cartera, la factura devuelta una vez y los gastos que se reclaman.
        var cartera = await CarteraAsync(c);
        var suya = cartera.Single(l => T(l, "tipo") == "Factura");
        (N(suya, "pendiente"), N(suya, "devoluciones"), T(suya, "motivoDevolucion"), suya.GetProperty("libre").GetBoolean()).Should().Be((121m, 1m, "Pagaré nº 8200123 · Falta de fondos", true));
        N(cartera.Single(l => T(l, "tipo") == "CarteraInicial"), "pendiente").Should().Be(6m);

        // Cobrada por otro medio, la devolución ya no se anula.
        await CrearAsync(c, "/cobros", new { FacturaId = factura, Importe = 121m, Metodo = "Transferencia" });
        (await RechazoAsync(c, $"{Operaciones}/{devolucion}/anular", new { Motivo = "Error" })).Should().Be("efecto.vencimiento_ocupado");
    }

    [Fact]
    public async Task Devuelto_sin_haberse_cobrado_no_mueve_dinero_y_puede_volver_a_la_cartera()
    {
        var e = await PrepararAsync();
        var c = e.C;
        var factura = await FacturaAsync(e, 100m);
        var id = Id(await RecibirAsync(e, factura));
        var devuelto = L(await CrearAsync(c, $"{Efectos}/devolver", new { Efectos = new[] { new { Id = id, Motivo = "Firma no conforme" } } })).Single();
        (T(devuelto, "situacion"), Nulo(devuelto, "operacionDevolucion")).Should().Be(("Devuelto", true));
        (await AsientoAsync(c, $"{Efectos}/{id}")).Should().BeEmpty("se ha revertido");
        (await DiarioAsync(c)).Count(a => a.Any(p => p.Item1 == "4310")).Should().Be(2, "el de registro y su contrario");
        (await CarteraAsync(c)).Single().GetProperty("libre").GetBoolean().Should().BeTrue();

        var otraVez = await CrearAsync(c, $"{Efectos}/{id}/restituir", new { });
        (T(otraVez, "situacion"), Nulo(otraVez, "motivoDevolucion")).Should().Be(("En cartera", true));
        (await AsientoAsync(c, $"{Efectos}/{id}")).Should().BeEquivalentTo([("4310", 121m, 0m), ("430", 0m, 121m)]);
        (await RechazoAsync(c, $"{Efectos}/{id}/restituir", new { })).Should().Be("efecto.estado_no_valido");
    }

    [Fact]
    public async Task Varios_pagares_se_reparten_la_factura_y_lo_que_no_documentan_se_puede_cobrar()
    {
        var e = await PrepararAsync();
        var c = e.C;
        var factura = await FacturaAsync(e, 100m);
        (await RechazoAsync(c, Efectos, Alta([De(factura)], [new { Numero = "1", Importe = 60m }, new { Numero = "2", Importe = 60m }]), HttpStatusCode.BadRequest)).Should().Be("efecto.importe_distinto");
        (await RechazoAsync(c, Efectos, Alta([De(factura, 500m)], [new { Numero = "1" }]))).Should().Be("efecto.importe_excesivo");
        (await RechazoAsync(c, Efectos, Alta([De(factura, 100m)], [new { Numero = "1", Importe = 60m }, new { Numero = "1", Importe = 40m }]))).Should().Be("efecto.repetido");
        var dos = L(await CrearAsync(c, Efectos, Alta([De(factura, 100m)], [new { Numero = "1", Importe = 60m, Vencimiento = Dia(30) }, new { Numero = "2", Importe = 40m, Vencimiento = Dia(60) }])));
        dos.Select(x => (N(x, "registro"), N(x, "importe"))).Should().Equal((1m, 60m), (2m, 40m));

        var cartera = await CarteraAsync(c);
        cartera.Select(l => (T(l, "vence"), N(l, "pendiente"), l.GetProperty("libre").GetBoolean())).Should().BeEquivalentTo([(Dia(30), 60m, false), (Dia(60), 40m, false), (T(cartera.Single(l => l.GetProperty("libre").GetBoolean()), "vence"), 21m, true)]);
        (await RechazoAsync(c, Operaciones, new { Tipo = "Cobro", CuentaBancariaId = e.Cuenta, Partidas = new[] { new { Tipo = "Factura", DocumentoId = factura, Importe = 50m, Vencimiento = 1 } } })).Should().Be("movimiento.en_remesa");
        await CrearAsync(c, Operaciones, new { Tipo = "Cobro", CuentaBancariaId = e.Cuenta, Partidas = new[] { new { Tipo = "Factura", DocumentoId = factura, Importe = 21m, Vencimiento = 1 } } });
        (await CarteraAsync(c)).Select(l => N(l, "pendiente")).Should().BeEquivalentTo([60m, 40m]);

        // El mismo número del mismo cliente no se registra dos veces mientras esté en vigor.
        var otra = await FacturaAsync(e, 10m);
        (await RechazoAsync(c, Efectos, Alta([De(otra)], [new { Numero = "1" }]))).Should().Be("efecto.repetido");
        await CrearAsync(c, $"{Efectos}/{Id(dos[0])}/anular", new { Motivo = "Extraviado" });
        await CrearAsync(c, Efectos, Alta([De(otra)], [new { Numero = "1" }]));
        var lista = await LeerAsync(c, $"{Efectos}?sentido=Cobro&vivos=true");
        (N(lista, "enCartera"), L(lista, "efectos").Length).Should().Be((52.1m, 2));
        L(await LeerAsync(c, $"{Efectos}?sentido=Cobro&estado=Anulado"), "efectos").Should().ContainSingle();
        L(await LeerAsync(c, $"{Efectos}?sentido=Cobro&texto=turia"), "efectos").Should().HaveCount(3);
        L(await LeerAsync(c, $"{Efectos}?sentido=Pago"), "efectos").Should().BeEmpty();
    }

    [Fact]
    public async Task Se_renueva_con_intereses_que_se_suman_a_la_deuda()
    {
        var e = await PrepararAsync();
        var c = e.C;
        var factura = await FacturaAsync(e, 100m);
        var viejo = Id(await RecibirAsync(e, factura));
        var cuerpo = new { Efectos = new[] { viejo }, Intereses = 4m, Nuevos = new[] { new { Numero = "9001", Importe = 65m, Vencimiento = Dia(90) }, new { Numero = "9002", Importe = 60m, Vencimiento = Dia(120) } } };
        (await RechazoAsync(c, $"{Efectos}/renovar", cuerpo with { Intereses = 1m }, HttpStatusCode.BadRequest)).Should().Be("efecto.importe_distinto");
        var nuevos = L(await CrearAsync(c, $"{Efectos}/renovar", cuerpo));
        nuevos.Should().HaveCount(2).And.OnlyContain(n => T(L(n, "renueva").Single(), "nombre") == "Pagaré nº 8200123");
        var anterior = await LeerAsync(c, $"{Efectos}/{viejo}");
        (T(anterior, "situacion"), L(anterior, "renovadoPor").Length).Should().Be(("Renovado", 2));
        (await PendienteAsync(c, factura)).Should().Be(121m);
        (await CarteraAsync(c)).Sum(l => N(l, "pendiente")).Should().Be(125m);
        var diario = await DiarioAsync(c);
        diario.Any(a => a.SequenceEqual([("430", 4m, 0m), ("769", 0m, 4m)])).Should().BeTrue("los intereses del aplazamiento son un ingreso financiero");

        // Los intereses los lleva el segundo. Anulado, se siguen debiendo los 121 € y no los intereses.
        (await RechazoAsync(c, $"{Efectos}/{viejo}/anular", new { Motivo = "Error" })).Should().Be("efecto.estado_no_valido");
        await CrearAsync(c, $"{Efectos}/{Id(nuevos[1])}/anular", new { Motivo = "No lo aceptan" });
        (await CarteraAsync(c)).Sum(l => N(l, "pendiente")).Should().Be(121m);
    }

    [Fact]
    public async Task Un_cheque_se_contabiliza_al_ingresarlo()
    {
        var e = await PrepararAsync();
        var factura = await FacturaAsync(e, 100m);
        var cheque = await RecibirAsync(e, factura, "555", 0, "Cheque");
        (await AsientoAsync(e.C, $"{Efectos}/{Id(cheque)}")).Should().BeEmpty();
        var cobrado = L(await CrearAsync(e.C, $"{Efectos}/liquidar", new { Efectos = new[] { Id(cheque) }, CuentaBancariaId = e.Cuenta })).Single();
        (await AsientoAsync(e.C, $"{Operaciones}/{Id(cobrado.GetProperty("operacion"))}")).Should().BeEquivalentTo([("572", 121m, 0m), ("430", 0m, 121m)]);
    }

    [Fact]
    public async Task Los_vencimientos_de_un_efecto_son_del_mismo_cliente_y_en_euros()
    {
        var e = await PrepararAsync();
        var otro = Id(await CrearAsync(e.C, "/clientes", new { Nombre = "Frutas Vega SL", NifFiscal = "B98765431" }));
        var (una, ajena) = (await FacturaAsync(e, 100m), await FacturaAsync(e, 50m, otro));
        (await RechazoAsync(e.C, Efectos, Alta([De(una), De(ajena)], [new { Numero = "1" }]), HttpStatusCode.BadRequest)).Should().Be("efecto.varios_terceros");
        (await RechazoAsync(e.C, Efectos, Alta([De(una)], [new { Numero = "1" }], "Pago"), HttpStatusCode.BadRequest)).Should().Be("efecto.sentido_no_valido");
        (await RechazoAsync(e.C, Efectos, Alta([], [new { Numero = "1" }]), HttpStatusCode.BadRequest)).Should().Be("efecto.sin_vencimientos");
        (await RechazoAsync(e.C, Efectos, Alta([De(una)], []), HttpStatusCode.BadRequest)).Should().Be("efecto.sin_efectos");
        (await RechazoAsync(e.C, Efectos, Alta([De(una), De(una)], [new { Numero = "1" }]), HttpStatusCode.BadRequest)).Should().Be("efecto.vencimiento_repetido");
    }

    [Fact]
    public async Task Dos_que_documentan_la_misma_factura_a_la_vez_la_documentan_una_vez()
    {
        var e = await PrepararAsync();
        var factura = await FacturaAsync(e, 100m);
        var respuestas = await Task.WhenAll(Enumerable.Range(1, 4).Select(i => e.C.PostAsJsonAsync(Efectos, Alta([De(factura)], [new { Numero = $"{i}" }]))));
        respuestas.Count(r => r.IsSuccessStatusCode).Should().Be(1);
        (await CarteraAsync(e.C)).Should().ContainSingle();
    }

    // ------------------------------------------------------------------ Emitidos

    [Fact]
    public async Task Un_pagare_emitido_se_entrega_y_se_carga_a_su_vencimiento()
    {
        var e = await PrepararAsync();
        var c = e.C;
        var (proveedor, factura) = await CompraAsync(e);
        var emitido = L(await CrearAsync(c, Efectos, Alta([De(factura, tipo: "Gasto")], [new { Numero = "4400001", Vencimiento = Dia(45) }], "Pago", e.Cuenta))).Single();
        var id = Id(emitido);
        (T(emitido, "sentido"), Id(emitido, "terceroId"), N(emitido, "importe")).Should().Be(("Pago", proveedor, 121m));
        (await AsientoAsync(c, $"{Efectos}/{id}", 3)).Should().BeEquivalentTo([("400", 121m, 0m), ("401", 0m, 121m)]);
        T(await CrearAsync(c, $"{Efectos}/{id}/entregar", new { }), "fechaEntrega").Should().Be(Dia(0));

        // No se paga por otro lado, ni en una remesa, ni se anula la factura.
        (await RechazoAsync(c, "/pagos", new { GastoId = factura, Importe = 121m })).Should().Be("movimiento.en_remesa");
        (await RechazoAsync(c, $"/compras/facturas/{factura}/anular", new { Motivo = "Error" })).Should().Be("gasto.en_remesa");
        T(L(L(await LeerAsync(c, $"/compras/facturas/{factura}/pagos"), "vencimientos").Single(), "efectos").Single(), "nombre").Should().Be("Pagaré nº 4400001");

        // Se corrige el vencimiento que se escribió mal; el asiento es el mismo.
        var cambiado = await PonerAsync(c, $"{Efectos}/{id}", new { Numero = "4400001", Fecha = Ayudas.Hoy, Vencimiento = Dia(50), CuentaBancariaId = e.Cuenta, Notas = "Renegociado" });
        (T(cambiado, "vencimiento"), T(cambiado, "notas")).Should().Be((Dia(50), "Renegociado"));

        var cargado = L(await CrearAsync(c, $"{Efectos}/liquidar", new { Efectos = new[] { id } })).Single();
        T(cargado, "situacion").Should().Be("Pagado");
        (await AsientoAsync(c, $"{Operaciones}/{Id(cargado.GetProperty("operacion"))}", 3)).Should().BeEquivalentTo([("401", 121m, 0m), ("572", 0m, 121m)]);
        (await CarteraAsync(c, "Pago")).Should().BeEmpty();
        N(await LeerAsync(c, $"/tesoreria/cuentas-bancarias/{e.Cuenta}"), "saldoCalculado").Should().Be(879m);
    }

    [Fact]
    public async Task Cada_uno_gestiona_los_suyos_y_con_informes_se_consultan()
    {
        var e = await PrepararAsync();
        var factura = await FacturaAsync(e, 100m);
        var recibido = Id(await RecibirAsync(e, factura));
        var (_, compra) = await CompraAsync(e);
        var emitido = Id(L(await CrearAsync(e.C, Efectos, Alta([De(compra, tipo: "Gasto")], [new { Numero = "1" }], "Pago"))).Single());

        var cobros = await EntraAsync(e, "cobro.registrar");
        N((await LeerAsync(cobros, $"{Efectos}?sentido=Cobro")), "enCartera").Should().Be(121m);
        (await RechazoAsync(await cobros.GetAsync(new Uri($"{Efectos}?sentido=Pago", UriKind.Relative)), HttpStatusCode.Forbidden)).Should().Be("tesoreria.sin_permiso");
        (await RechazoAsync(await cobros.GetAsync(new Uri($"{Efectos}/{emitido}", UriKind.Relative)), HttpStatusCode.Forbidden)).Should().Be("tesoreria.sin_permiso");
        (await RechazoAsync(cobros, $"{Efectos}/liquidar", new { Efectos = new[] { emitido } }, HttpStatusCode.Forbidden)).Should().Be("tesoreria.sin_permiso");
        (await RechazoAsync(cobros, $"{Efectos}/{emitido}/anular", new { Motivo = "Error" }, HttpStatusCode.Forbidden)).Should().Be("tesoreria.sin_permiso");

        var informes = await EntraAsync(e, "informe.leer");
        T(await LeerAsync(informes, $"{Efectos}/{recibido}"), "numero").Should().Be("8200123");
        (await RechazoAsync(informes, $"{Efectos}/devolver", new { Efectos = new[] { new { Id = recibido } } }, HttpStatusCode.Forbidden)).Should().Be("tesoreria.sin_permiso");

        // Los de otra empresa no existen.
        var ajena = await PrepararAsync();
        (await RechazoAsync(await ajena.C.GetAsync(new Uri($"{Efectos}/{recibido}", UriKind.Relative)), HttpStatusCode.NotFound)).Should().Be("efecto.no_encontrado");
        (await RechazoAsync(ajena.C, $"{Efectos}/liquidar", new { Efectos = new[] { recibido } }, HttpStatusCode.NotFound)).Should().Be("efecto.no_encontrado");
    }
}
