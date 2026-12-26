using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using AlxorCore.Documentos.Aplicacion;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using UglyToad.PdfPig;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Las remesas de pagos: generación con agrupación y abonos, aprobación, pago con comisiones, rechazos, asientos, fichero de rechazos y avisos a los proveedores.</summary>
public sealed class RemesasDePagoEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private const string Operaciones = "/tesoreria/operaciones";
    private const string Remesas = "/tesoreria/remesas-pago";
    private const string IbanEmpresa = "ES9121000418450200051332";
    private readonly FabricaApiPruebas _fabrica;

    public RemesasDePagoEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed class CorreoCapturado : IServicioCorreo
    {
        public List<MensajeCorreo> Mensajes { get; } = [];

        public Task EnviarAsync(MensajeCorreo mensaje, CancellationToken ct = default)
        {
            Mensajes.Add(mensaje);
            return Task.CompletedTask;
        }
    }

    // ------------------------------------------------------------------ Ayudas

    private static async Task<JsonElement> LeerAsync(HttpClient c, string ruta)
    {
        var r = await c.GetAsync(new Uri(ruta, UriKind.Relative));
        return await JsonAsync(r);
    }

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

    private static string Texto(byte[] pdf)
    {
        using var documento = PdfDocument.Open(pdf);
        return string.Join(" ", documento.GetPages().SelectMany(p => p.GetWords()).Select(w => w.Text));
    }

    private sealed record Escena(HttpClient C, Guid Empresa, Guid Cuenta, Guid Envases, Guid Vega, Guid Una, Guid Otra, Guid DeVega);

    private static readonly object Condiciones = new { Transferencia = 0.5m, IvaComisiones = 21m };

    /// <summary>Empresa con toda la contabilidad, dos facturas de Envases (121 € y 242 €) y una de Vega (60,50 €).</summary>
    private static async Task<Escena> PrepararAsync(WebApplicationFactory<Program> fabrica)
    {
        var (c, empresa) = await Ayudas.ConEmpresaAsync(fabrica);
        await PonerAsync(c, "/contabilidad/modo", new { Modo = "Completo" });
        await PonerAsync(c, "/contabilidad/contabilizacion-automatica", new { Automatica = true });
        await PonerAsync(c, "/empresas/actual/cobro", new { Iban = IbanEmpresa, IdentificadorAcreedor = "ES97000B12345678" });
        var cuenta = Id(await CrearAsync(c, "/tesoreria/cuentas-bancarias", new { Alias = "CaixaBank", Iban = IbanEmpresa, SaldoInicial = 1000m, FechaSaldoInicial = "2020-01-01", Condiciones }));
        var envases = Id(await CrearAsync(c, "/proveedores", new { Nombre = "Envases del Segura SL", NifFiscal = "B12345674", Iban = "ES7620770024003102575766", Email = "cobros@envases.es", Idioma = "en" }));
        var vega = Id(await CrearAsync(c, "/proveedores", new { Nombre = "Plásticos Vega SL", NifFiscal = "A28123453", Iban = "ES2000810200280001234567" }));
        return new Escena(c, empresa, cuenta, envases, vega, await FacturaAsync(c, envases, "E-10", 100m), await FacturaAsync(c, envases, "E-11", 200m), await FacturaAsync(c, vega, "V-3", 50m));
    }

    private Task<Escena> PrepararAsync() => PrepararAsync(_fabrica);

    private static async Task<Guid> FacturaAsync(HttpClient c, Guid proveedor, string numero, decimal importe) =>
        Id(await CrearAsync(c, "/gastos", new { Concepto = "Envases", ProveedorId = proveedor, NumeroFacturaProveedor = numero, BaseImponible = importe, CodigoIva = "IVA21" }));

    private static object Entero(Guid factura) => new { Tipo = "Gasto", DocumentoId = factura };

    private static async Task<JsonElement> GenerarAsync(Escena e, bool agrupar, params Guid[] facturas) =>
        (await CrearAsync(e.C, Remesas, new { Vencimientos = facturas.Select(Entero), Fecha = Ayudas.Hoy, CuentaBancariaId = e.Cuenta, Agrupar = agrupar })).GetProperty("remesa");

    /// <summary>El asiento de una operación: cuenta (las tres primeras cifras), debe y haber.</summary>
    private static async Task<(string Cuenta, decimal Debe, decimal Haber)[]> AsientoAsync(HttpClient c, Guid operacion)
    {
        var asiento = await LeerAsync(c, $"{Operaciones}/{operacion}/asiento");
        asiento.GetProperty("motivo").ValueKind.Should().Be(JsonValueKind.Null, "{0}", asiento);
        return L(asiento, "apuntes").Select(a => (T(a, "cuenta")![..3], N(a, "debe"), N(a, "haber"))).ToArray();
    }

    private static async Task<decimal> PendienteAsync(HttpClient c, Guid factura) => N(await LeerAsync(c, $"/gastos/{factura}/saldo"), "pendiente");

    private async Task<HttpClient> EntraAsync(HttpClient jefe, Guid empresa, string rol)
    {
        var email = Ayudas.EmailUnico();
        var invitado = await CrearAsync(jefe, "/usuarios/invitar", new { Email = email, Nombre = "Marta", Rol = rol });
        var suyo = _fabrica.CreateClient();
        await JsonAsync(await suyo.PostAsJsonAsync("/auth/restablecer", new { Token = T(invitado, "enlaceContrasena"), NuevaContrasena = "contrasena123" }));
        suyo.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", T(await CrearAsync(suyo, "/auth/login", new { Email = email, Contrasena = "contrasena123" }), "token"));
        suyo.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", T(await JsonAsync(await suyo.PostAsync(new Uri($"/empresas/{empresa}/seleccionar", UriKind.Relative), null)), "token"));
        return suyo;
    }

    private static async Task<string> RolAsync(HttpClient jefe, params string[] permisos) => T(await CrearAsync(jefe, "/roles", new { nombre = string.Join(" y ", permisos), permisos }), "codigo")!;

    // ------------------------------------------------------------------ Confirming

    [Fact]
    public async Task El_confirming_sale_en_el_formato_de_la_entidad_con_los_datos_del_proveedor()
    {
        var e = await PrepararAsync();
        var vega = await LeerAsync(e.C, $"/proveedores/{e.Vega}");
        await PonerAsync(e.C, $"/proveedores/{e.Vega}", new { Nombre = T(vega, "nombre"), NifFiscal = "A28123453", Calle = "Calle del Molino 7", CodigoPostal = "46980", Poblacion = "Paterna", Provincia = "Valencia", Pais = "ES", Email = "administracion@vega.example" });
        (await LeerAsync(e.C, $"/tesoreria/cuentas-bancarias/{e.Cuenta}")).GetProperty("formatoConfirming").GetString().Should().Be("Aef");

        // Lo que falta en la ficha del proveedor y el banco exige se avisa al generarla.
        var hecha = await e.C.PostAsJsonAsync(Remesas, new { Formato = "Confirming", Vencimientos = new[] { Entero(e.Una), Entero(e.DeVega) }, CuentaBancariaId = e.Cuenta, Agrupar = true });
        JsonSerializer.Deserialize<string[]>(Uri.UnescapeDataString(hecha.Headers.GetValues("X-Avisos").Single()))
            .Should().Equal("Datos obligatorios del confirming sin completar en la ficha del proveedor: Envases del Segura SL (domicilio, código postal, población).");
        var remesa = Id((await JsonAsync(hecha)).GetProperty("remesa"));
        var fichero = await LeerAsync(e.C, $"{Remesas}/{remesa}/fichero");
        T(fichero, "nombreArchivo").Should().StartWith("confirming-00001-").And.EndWith(".txt");
        var lineas = T(fichero, "contenido")!.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        lineas.Should().OnlyContain(l => l.Length == 250);
        string.Concat(lineas.Select(l => l[0])).Should().Be("12" + "3456" + "3456" + "7");
        lineas.Single(l => l.StartsWith("3PLASTICOS", StringComparison.Ordinal)).Should().Contain("CALLE DEL MOLINO 7").And.Contain("PATERNA").And.Contain("46980");
        lineas.Should().Contain(l => l.StartsWith("4administracion@vega.example")).And.Contain(l => l.StartsWith("4cobros@envases.es"));

        // Con otra entidad: su contrato y el Cuaderno 68. El fichero se rehace con lo que tenga la cuenta.
        await PonerAsync(e.C, $"/tesoreria/cuentas-bancarias/{e.Cuenta}", new { FormatoConfirming = "Cuaderno68", ContratoConfirming = " conf-77 ", SufijoOrdenante = "002" });
        T(await LeerAsync(e.C, $"/tesoreria/cuentas-bancarias/{e.Cuenta}"), "contratoConfirming").Should().Be("CONF-77");
        await CrearAsync(e.C, $"{Remesas}/{remesa}/quitar", new { Lineas = new[] { Id(L(await LeerAsync(e.C, $"{Remesas}/{remesa}"), "lineas").Single(l => T(l, "referencia") == "E-10")) } });
        lineas = T(await LeerAsync(e.C, $"{Remesas}/{remesa}/fichero"), "contenido")!.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        lineas.Should().OnlyContain(l => l.Length == 100 && l.Substring(2, 2) == "59" && l.Substring(13, 3) == "002");
        lineas.Select(l => l[..2]).Should().Equal("03", "06", "06", "06", "06", "06", "06", "06", "06", "08");
        (await RechazoAsync(await e.C.PutAsJsonAsync($"/tesoreria/cuentas-bancarias/{e.Cuenta}", new { ContratoConfirming = new string('9', 21) }), HttpStatusCode.BadRequest)).Should().Be("cuenta.contrato_largo");
    }

    // ------------------------------------------------------------------ Pago

    [Fact]
    public async Task Se_paga_con_su_comision_y_lo_que_devuelve_el_banco_vuelve_a_deberse()
    {
        var e = await PrepararAsync();
        var remesa = await GenerarAsync(e, agrupar: true, e.Una, e.Otra, e.DeVega);
        (T(remesa, "situacion"), N(remesa, "vencimientos"), N(remesa, "transferencias"), N(remesa, "nominal"), T(remesa, "cuenta")).Should().Be(("Preparada", 3m, 2m, 423.5m, "CaixaBank"));
        var ruta = $"{Remesas}/{Id(remesa)}";
        var fichero = T(await LeerAsync(e.C, $"{ruta}/fichero"), "contenido")!;
        fichero.Should().Contain("<CtrlSum>423.50</CtrlSum>").And.Contain("Facturas E-10, E-11").And.Contain(">363.00<").And.Contain(">60.50<");

        var propuesta = await LeerAsync(e.C, $"{ruta}/propuesta");
        (N(propuesta, "transferencias"), N(propuesta, "nominal"), N(propuesta, "comisiones"), N(propuesta, "iva")).Should().Be((2m, 423.5m, 1m, 0.21m));
        var pagada = await CrearAsync(e.C, $"{ruta}/pagar", new { Fecha = Ayudas.Hoy, Gastos = new { Comisiones = 1m } });
        (T(pagada, "situacion"), N(pagada, "porPagar"), T(pagada, "fechaPresentacion")).Should().Be(("Pagada", 0m, Ayudas.Hoy.ToString("yyyy-MM-dd")));
        var pago = L(pagada, "liquidaciones").Single();
        (T(pago, "tipo"), N(pago, "nominal"), N(pago, "comisiones"), N(pago, "liquido")).Should().Be(("Pago", 423.5m, 1m, 424.5m));
        var operacion = Id(pago, "operacionId");
        (await AsientoAsync(e.C, operacion)).Should().BeEquivalentTo([("572", 0m, 424.5m), ("400", 121m, 0m), ("400", 242m, 0m), ("400", 60.5m, 0m), ("626", 1m, 0m)]);
        (await PendienteAsync(e.C, e.Una)).Should().Be(0m);
        N(await LeerAsync(e.C, $"/tesoreria/cuentas-bancarias/{e.Cuenta}"), "saldoCalculado").Should().Be(575.5m);

        // El banco devuelve la transferencia de Envases, con sus dos facturas y sus gastos.
        var linea = Id(L(pagada, "lineas").First(l => T(l, "referencia") == "E-11"));
        var tras = L(await CrearAsync(e.C, $"{Remesas}/rechazos", new { Pagos = new[] { new { LineaId = linea, Codigo = "AC04", Gastos = 3m } } })).Single();
        (T(tras, "situacion"), N(tras, "rechazado"), N(tras, "total")).Should().Be(("Pagada", 363m, 60.5m));
        var rechazadas = L(tras, "lineas").Where(l => T(l, "estado") == "Rechazada").ToArray();
        rechazadas.Should().HaveCount(2).And.OnlyContain(l => l.GetProperty("motivoRechazo").GetString() == "Cuenta cancelada" && l.GetProperty("revisarCuenta").GetBoolean());
        var rechazo = Id(rechazadas[0], "operacionRechazoId");
        N(L(tras, "liquidaciones")[1], "liquido").Should().Be(-360m, "es un abono en la cuenta");
        L(await LeerAsync(e.C, $"/compras/facturas/{e.Otra}/pagos"), "pagos").Should().HaveCount(2).And.OnlyContain(p => p.GetProperty("remesaNumero").GetInt32() == 1, "el pago y su devolución son de la remesa");
        (await AsientoAsync(e.C, rechazo)).Should().BeEquivalentTo([("572", 360m, 0m), ("400", 0m, 121m), ("400", 0m, 242m), ("626", 3m, 0m)]);
        ((await PendienteAsync(e.C, e.Una)), (await PendienteAsync(e.C, e.Otra)), (await PendienteAsync(e.C, e.DeVega))).Should().Be((121m, 242m, 0m));
        var enCartera = L(await LeerAsync(e.C, "/tesoreria/cartera?sentido=Pago"), "lineas");
        enCartera.Should().HaveCount(2).And.OnlyContain(l => l.GetProperty("devoluciones").GetInt32() == 1 && l.GetProperty("motivoDevolucion").GetString() == "AC04 · Cuenta cancelada");

        // El pago no se anula mientras haya un rechazo. Anulado el rechazo y el pago, todo queda como estaba.
        (await RechazoAsync(await e.C.PostAsJsonAsync($"{Operaciones}/{operacion}/anular", new { Motivo = "Error" }), HttpStatusCode.Conflict)).Should().Be("remesa.pago_rechazado");
        await CrearAsync(e.C, $"{Operaciones}/{rechazo}/anular", new { Motivo = "Error" });
        (await PendienteAsync(e.C, e.Una)).Should().Be(0m);
        await CrearAsync(e.C, $"{Operaciones}/{operacion}/anular", new { Motivo = "Error" });
        var final = await LeerAsync(e.C, ruta);
        (T(final, "situacion"), N(final, "porPagar"), L(final, "liquidaciones").Length).Should().Be(("Presentada", 423.5m, 0));
        (await PendienteAsync(e.C, e.Una)).Should().Be(121m);
        N(await LeerAsync(e.C, $"/tesoreria/cuentas-bancarias/{e.Cuenta}"), "saldoCalculado").Should().Be(1000m);
        T(await CrearAsync(e.C, $"{ruta}/anular", new { Motivo = "Error" }), "situacion").Should().Be("Anulada");
        T((await GenerarAsync(e, false, e.Una)), "situacion").Should().Be("Preparada");
    }

    [Fact]
    public async Task Sin_cargo_unico_cada_transferencia_es_un_movimiento_en_la_cuenta()
    {
        var e = await PrepararAsync();
        var remesa = (await CrearAsync(e.C, Remesas, new { Vencimientos = new[] { Entero(e.Una), Entero(e.DeVega) }, Fecha = Ayudas.Hoy, CuentaBancariaId = e.Cuenta, CargoUnico = false })).GetProperty("remesa");

        var pagada = await CrearAsync(e.C, $"{Remesas}/{Id(remesa)}/pagar", new { });

        L(pagada, "liquidaciones").Select(l => N(l, "liquido")).Should().BeEquivalentTo([121m, 60.5m]);
        L(await LeerAsync(e.C, $"/tesoreria/cuentas-bancarias/{e.Cuenta}/movimientos"), "movimientos").Should().HaveCount(2);
    }

    // ------------------------------------------------------------------ Generación

    [Fact]
    public async Task Los_abonos_se_descuentan_de_lo_que_se_paga_al_proveedor()
    {
        var e = await PrepararAsync();
        var abono = Id(await CrearAsync(e.C, "/compras/facturas", new
        {
            ProveedorId = e.Envases, NumeroFacturaProveedor = "AB-1", Concepto = "Abono", Lineas = new[] { new { Descripcion = "Descuento", Cantidad = -1m, PrecioUnitario = 50m, CodigoIva = "IVA21" } },
            Rectifica = new { Metodo = "Diferencias", Causa = "DescuentoPosterior", Facturas = new[] { new { Numero = "E-5", Fecha = "2026-10-01" } } },
        }));
        (await PendienteAsync(e.C, abono)).Should().Be(-60.5m);
        var porPagar = L(await LeerAsync(e.C, $"{Remesas}/vencimientos?cuenta={e.Cuenta}"));
        porPagar.Select(v => (T(v, "referencia"), N(v, "pendiente"), v.GetProperty("admitido").GetBoolean())).Should().BeEquivalentTo([("E-10", 121m, true), ("E-11", 242m, true), ("AB-1", -60.5m, true), ("V-3", 60.5m, true)]);

        // El abono solo, sin facturas de las que descontarlo, no es un pago.
        (await RechazoAsync(await e.C.PostAsJsonAsync(Remesas, new { Vencimientos = new[] { Entero(abono) }, CuentaBancariaId = e.Cuenta }))).Should().Be("pagos.sin_pagos");

        var remesa = await GenerarAsync(e, agrupar: true, e.Una, e.Otra, abono, e.DeVega);
        (N(remesa, "transferencias"), N(remesa, "nominal")).Should().Be((2m, 363m));
        T(await LeerAsync(e.C, $"{Remesas}/{Id(remesa)}/fichero"), "contenido").Should().Contain(">302.50<").And.Contain("Facturas E-10, E-11 - Abono AB-1");

        // Mientras está en la remesa no se compensa por otro lado, no se paga aparte ni se anula.
        L(await LeerAsync(e.C, $"/compras/facturas/{abono}/compensables"), "facturas").Should().BeEmpty();
        (await RechazoAsync(await e.C.PostAsJsonAsync("/pagos", new { GastoId = e.Una, Importe = 121m }), HttpStatusCode.Conflict)).Should().Be("movimiento.en_remesa");
        (await RechazoAsync(await e.C.PostAsJsonAsync($"/compras/facturas/{e.Una}/anular", new { Motivo = "Error" }), HttpStatusCode.Conflict)).Should().Be("gasto.en_remesa");
        var pagada = await CrearAsync(e.C, $"{Remesas}/{Id(remesa)}/pagar", new { Fecha = Ayudas.Hoy });
        (await AsientoAsync(e.C, Id(L(pagada, "liquidaciones").Single(), "operacionId"))).Should().BeEquivalentTo([("572", 0m, 363m), ("400", 121m, 0m), ("400", 242m, 0m), ("400", 0m, 60.5m), ("400", 60.5m, 0m)]);
        (await PendienteAsync(e.C, abono)).Should().Be(0m);
    }

    [Fact]
    public async Task Antes_de_presentarla_se_cambia_y_se_quitan_pagos()
    {
        var e = await PrepararAsync();
        var remesa = await GenerarAsync(e, false, e.Una, e.Otra, e.DeVega);
        var ruta = $"{Remesas}/{Id(remesa)}";
        N(remesa, "transferencias").Should().Be(3m);
        (await RechazoAsync(await e.C.PostAsJsonAsync(Remesas, new { Vencimientos = new[] { Entero(e.Una) }, Fecha = Ayudas.Hoy.AddDays(-1) }))).Should().Be("remesa.fecha_pasada");

        var otroDia = Ayudas.Hoy.AddDays(4);
        var cambiada = await PonerAsync(e.C, ruta, new { FechaEjecucion = otroDia, Inmediata = true, Notas = "Pagos de fin de mes" });
        (T(cambiada, "fechaEjecucion"), T(cambiada, "notas"), cambiada.GetProperty("inmediata").GetBoolean()).Should().Be((otroDia.ToString("yyyy-MM-dd"), "Pagos de fin de mes", true));
        var vega = L(cambiada, "lineas").Single(l => T(l, "referencia") == "V-3");
        N(await CrearAsync(e.C, $"{ruta}/quitar", new { Lineas = new[] { Id(vega) } }), "nominal").Should().Be(363m);
        T(await LeerAsync(e.C, $"{ruta}/fichero"), "contenido").Should().Contain($"<ReqdExctnDt>{otroDia:yyyy-MM-dd}</ReqdExctnDt>").And.Contain("<Cd>INST</Cd>").And.Contain("<NbOfTxs>2</NbOfTxs>").And.NotContain("V-3");

        // Las que aún no se han cargado no se pagan sin decir la fecha.
        (await RechazoAsync(await e.C.PostAsJsonAsync($"{ruta}/pagar", new { }), HttpStatusCode.Conflict)).Should().Be("remesa.sin_pagos_vivos");
        T(await CrearAsync(e.C, $"{ruta}/presentar", new { Fecha = Ayudas.Hoy }), "situacion").Should().Be("Presentada");
        (await RechazoAsync(await e.C.PutAsJsonAsync(ruta, new { FechaEjecucion = Ayudas.Hoy }), HttpStatusCode.Conflict)).Should().Be("remesa.presentada");
        T(await PonerAsync(e.C, ruta, new { Notas = "Entregada" }), "notas").Should().Be("Entregada");

        L(await LeerAsync(e.C, $"{Remesas}?texto=segura&cuenta={e.Cuenta}")).Should().ContainSingle();
        L(await LeerAsync(e.C, $"{Remesas}?texto=vega")).Should().BeEmpty("ya no está en ella");
        Texto(await e.C.GetByteArrayAsync($"{ruta}/pdf")).Should().Contain("Remesa de pagos").And.Contain("Envases del Segura").And.Contain("Autorizado por").And.Contain("363,00");
    }

    // ------------------------------------------------------------------ Aprobación

    [Fact]
    public async Task Las_reglas_de_aprobacion_se_aplican_antes_de_entregarla_al_banco()
    {
        var e = await PrepararAsync();
        await PonerAsync(e.C, "/aprobaciones/reglas", new { TipoDocumento = "RemesaPago", UmbralImporte = 300m, Activa = true });
        T(await GenerarAsync(e, false, e.DeVega), "situacion").Should().Be("Preparada", "no llega al importe de la regla");

        var remesa = await GenerarAsync(e, true, e.Una, e.Otra);
        var ruta = $"{Remesas}/{Id(remesa)}";
        T(remesa, "situacion").Should().Be("PendienteAprobacion");
        (await RechazoAsync(await e.C.GetAsync(new Uri($"{ruta}/fichero", UriKind.Relative)), HttpStatusCode.Conflict)).Should().Be("remesa.pendiente_aprobacion");
        (await RechazoAsync(await e.C.PostAsJsonAsync($"{ruta}/pagar", new { Fecha = Ayudas.Hoy }), HttpStatusCode.Conflict)).Should().Be("remesa.pendiente_aprobacion");
        var solicitud = L(await LeerAsync(e.C, $"/aprobaciones/documento?tipo=RemesaPago&id={Id(remesa)}")).Single();
        (await e.C.PostAsync(new Uri($"/aprobaciones/solicitudes/{Id(solicitud)}/aprobar", UriKind.Relative), null)).IsSuccessStatusCode.Should().BeFalse("quien la pide no la aprueba");
        var jefa = await EntraAsync(e.C, e.Empresa, "propietario");
        (await jefa.PostAsync(new Uri($"/aprobaciones/solicitudes/{Id(solicitud)}/aprobar", UriKind.Relative), null)).IsSuccessStatusCode.Should().BeTrue();
        T(await LeerAsync(e.C, ruta), "situacion").Should().Be("Preparada");
        T(await LeerAsync(e.C, $"{ruta}/fichero"), "contenido").Should().Contain("363.00");

        // Rechazada, queda anulada y sus facturas, libres. Desde la pantalla de facturas se avisa de que espera aprobación.
        await CrearAsync(e.C, $"{ruta}/anular", new { });
        (await RechazoAsync(await e.C.PostAsJsonAsync("/tesoreria/transferencias", new { GastoIds = new[] { e.Una, e.Otra } }), HttpStatusCode.Conflict)).Should().Be("remesa_pago.pendiente_aprobacion");
        var nueva = L(await LeerAsync(e.C, Remesas)).First(r => T(r, "situacion") == "PendienteAprobacion");
        var otra = L(await LeerAsync(e.C, $"/aprobaciones/documento?tipo=RemesaPago&id={Id(nueva)}")).Single();
        (await jefa.PostAsJsonAsync($"/aprobaciones/solicitudes/{Id(otra)}/rechazar", new { Motivo = "Falta el visto bueno del almacén" })).IsSuccessStatusCode.Should().BeTrue();
        T(await LeerAsync(e.C, $"{Remesas}/{Id(nueva)}"), "situacion").Should().Be("Anulada");
        L(await LeerAsync(e.C, $"{Remesas}/vencimientos?cuenta={e.Cuenta}")).Where(v => v.GetProperty("admitido").GetBoolean()).Select(v => T(v, "referencia")).Should().BeEquivalentTo("E-10", "E-11");
    }

    // ------------------------------------------------------------------ Fichero de rechazos

    [Fact]
    public async Task Del_fichero_del_banco_salen_los_rechazos()
    {
        var e = await PrepararAsync();
        var remesa = await GenerarAsync(e, true, e.Una, e.Otra, e.DeVega);
        var ruta = $"{Remesas}/{Id(remesa)}";
        var mensaje = Regex.Match(T(await LeerAsync(e.C, $"{ruta}/fichero"), "contenido")!, "<MsgId>([^<]+)").Groups[1].Value;
        var transferencia = T(L(remesa, "lineas").First(l => T(l, "referencia") == "E-10"), "transferencia");
        var fichero = $"""
            <?xml version="1.0" encoding="UTF-8"?><Document xmlns="urn:iso:std:iso:20022:tech:xsd:pain.002.001.03"><CstmrPmtStsRpt><GrpHdr><MsgId>B1</MsgId><CreDtTm>{Ayudas.Hoy:yyyy-MM-dd}T08:00:00</CreDtTm></GrpHdr>
            <OrgnlGrpInfAndSts><OrgnlMsgId>{mensaje}</OrgnlMsgId></OrgnlGrpInfAndSts><OrgnlPmtInfAndSts><OrgnlPmtInfId>{mensaje}</OrgnlPmtInfId>
            <TxInfAndSts><OrgnlEndToEndId>{transferencia}</OrgnlEndToEndId><TxSts>RJCT</TxSts><StsRsnInf><Rsn><Cd>AC01</Cd></Rsn></StsRsnInf></TxInfAndSts></OrgnlPmtInfAndSts></CstmrPmtStsRpt></Document>
            """;

        var leido = L(await CrearAsync(e.C, $"{Remesas}/rechazos/leer", new { Contenido = fichero }), "rechazos").Single();
        (T(leido, "proveedor"), N(leido, "importe"), T(leido, "motivo"), leido.GetProperty("revisarCuenta").GetBoolean(), T(leido, "problema")).Should().Be(("Envases del Segura SL", 363m, "Número de cuenta incorrecto", true, null));

        // No había salido de la cuenta: no mueve dinero y se puede deshacer.
        var tras = L(await CrearAsync(e.C, $"{Remesas}/rechazos", new { Pagos = new[] { new { LineaId = Id(leido, "lineaId"), Codigo = "AC01" } } })).Single();
        (N(tras, "porPagar"), L(tras, "liquidaciones").Length).Should().Be((60.5m, 0));
        T(L(await CrearAsync(e.C, $"{Remesas}/rechazos/leer", new { Contenido = fichero }), "rechazos").Single(), "problema").Should().Be("Ya está rechazado");
        N(await CrearAsync(e.C, $"{ruta}/lineas/{Id(leido, "lineaId")}/restituir", new { }), "porPagar").Should().Be(423.5m);
        L(await LeerAsync(e.C, $"{Remesas}/motivos-rechazo")).Should().Contain(m => T(m, "codigo") == "AC04" && m.GetProperty("revisarCuenta").GetBoolean());
        (await RechazoAsync(await e.C.PostAsJsonAsync($"{Remesas}/rechazos", new { Pagos = Array.Empty<object>() }))).Should().Be("remesa.sin_rechazos");
    }

    // ------------------------------------------------------------------ Avisos

    [Fact]
    public async Task Al_proveedor_se_le_avisa_en_su_idioma_cuando_la_remesa_esta_en_el_banco()
    {
        var correo = new CorreoCapturado();
        using var fabrica = _fabrica.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddScoped<IServicioCorreo>(_ => correo)));
        var e = await PrepararAsync(fabrica);
        var remesa = await GenerarAsync(e, true, e.Una, e.Otra, e.DeVega);
        var ruta = $"{Remesas}/{Id(remesa)}";
        string Transferencia(string referencia) => T(L(remesa, "lineas").First(l => T(l, "referencia") == referencia), "transferencia")!;
        var todos = new { Avisos = new[] { new { Transferencia = Transferencia("E-10") }, new { Transferencia = Transferencia("V-3") } } };

        var antes = await CrearAsync(e.C, $"{ruta}/avisos", todos);
        (N(antes, "enviados"), L(antes, "problemas").Length).Should().Be((0m, 2), "no se ha presentado");
        await CrearAsync(e.C, $"{ruta}/presentar", new { Fecha = Ayudas.Hoy });
        var avisos = L(await LeerAsync(e.C, $"{ruta}/avisos"));
        avisos.Select(a => (T(a, "proveedor"), N(a, "importe"), L(a, "correos").Length, T(a, "motivo"))).Should().BeEquivalentTo([("Envases del Segura SL", 363m, 1, (string?)null), ("Plásticos Vega SL", 60.5m, 0, null)]);

        var enviados = await CrearAsync(e.C, $"{ruta}/avisos", todos);
        N(enviados, "enviados").Should().Be(1m);
        L(enviados, "problemas").Single().GetString().Should().Be("Plásticos Vega SL: no tiene email para los avisos de pago.");
        var mensaje = correo.Mensajes.Should().ContainSingle().Which;
        (mensaje.Para, mensaje.Asunto).Should().Be(("cobros@envases.es", "Payment advice: 363.00 €"));
        mensaje.Cuerpo.Should().Contain("payment advice");
        Texto(mensaje.Adjunto!).Should().Contain("Payment advice").And.Contain("E-10").And.Contain("E-11").And.Contain("Credited account").And.NotContain("Generado").And.NotContain("Página");
        L(enviados.GetProperty("remesa"), "lineas").Where(l => T(l, "referencia") == "E-10").Should().OnlyContain(l => l.GetProperty("avisadoEn").ValueKind == JsonValueKind.String);

        N(await CrearAsync(e.C, $"{ruta}/avisos", new { Avisos = new[] { new { Transferencia = Transferencia("V-3"), Email = "admin@vega.es" } } }), "enviados").Should().Be(1m);
        Texto(await e.C.GetByteArrayAsync($"{ruta}/avisos/pdf?transferencia={Transferencia("V-3")}")).Should().Contain("Aviso de pago").And.Contain("V-3");
        (await RechazoAsync(await e.C.PostAsJsonAsync($"{ruta}/avisos", new { Avisos = Array.Empty<object>() }))).Should().Be("aviso_pago.sin_seleccion");
    }

    // ------------------------------------------------------------------ A la vez y permisos

    [Fact]
    public async Task La_misma_factura_no_entra_en_dos_remesas_ni_se_paga_dos_veces()
    {
        var e = await PrepararAsync();
        var generadas = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => e.C.PostAsJsonAsync(Remesas, new { Vencimientos = new[] { Entero(e.Una) }, Fecha = Ayudas.Hoy, CuentaBancariaId = e.Cuenta })));
        generadas.Count(r => r.IsSuccessStatusCode).Should().Be(1);
        var ruta = $"{Remesas}/{Id(L(await LeerAsync(e.C, Remesas)).Single())}";

        var pagos = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => e.C.PostAsJsonAsync($"{ruta}/pagar", new { Fecha = Ayudas.Hoy })));
        pagos.Count(r => r.IsSuccessStatusCode).Should().Be(1);
        (await PendienteAsync(e.C, e.Una)).Should().Be(0m);
    }

    [Fact]
    public async Task Los_saldos_iniciales_de_proveedores_se_pagan_por_remesa_y_solo_los_gestiona_quien_paga()
    {
        var e = await PrepararAsync();
        var partida = Id(await CrearAsync(e.C, "/cartera-inicial", new { Sentido = "Pago", TerceroId = e.Vega, TerceroNombre = "Plásticos Vega SL", Referencia = "V-2025-88", Importe = 300m, Vencimiento = Ayudas.Hoy }));
        var remesa = (await CrearAsync(e.C, Remesas, new { Vencimientos = new[] { new { Tipo = "CarteraInicial", DocumentoId = partida } }, Fecha = Ayudas.Hoy, CuentaBancariaId = e.Cuenta })).GetProperty("remesa");
        N(remesa, "total").Should().Be(300m);
        (await RechazoAsync(await e.C.DeleteAsync($"/cartera-inicial/{partida}"), HttpStatusCode.Conflict)).Should().Be("cartera.en_remesa");
        (await RechazoAsync(await e.C.PostAsJsonAsync($"/cartera-inicial/{partida}/movimiento", new { Importe = 300m }), HttpStatusCode.Conflict)).Should().Be("movimiento.en_remesa");
        await CrearAsync(e.C, $"{Remesas}/{Id(remesa)}/anular", new { Motivo = "Error" });

        // Quien solo gestiona cobros no crea, paga ni elimina lo que se debe a un proveedor; lo de los clientes, sí.
        var cobros = await EntraAsync(e.C, e.Empresa, await RolAsync(e.C, "cobro.registrar"));
        (await RechazoAsync(await cobros.PostAsJsonAsync("/cartera-inicial", new { Sentido = "Pago", TerceroNombre = "Otro", Importe = 10m, Vencimiento = Ayudas.Hoy }), HttpStatusCode.Forbidden)).Should().Be("tesoreria.sin_permiso");
        (await RechazoAsync(await cobros.PostAsJsonAsync($"/cartera-inicial/{partida}/movimiento", new { Importe = 300m }), HttpStatusCode.Forbidden)).Should().Be("tesoreria.sin_permiso");
        (await RechazoAsync(await cobros.DeleteAsync($"/cartera-inicial/{partida}"), HttpStatusCode.Forbidden)).Should().Be("tesoreria.sin_permiso");
        await CrearAsync(cobros, "/cartera-inicial", new { Sentido = "Cobro", TerceroNombre = "Cliente anterior", Importe = 10m, Vencimiento = Ayudas.Hoy });
        var pagos = await EntraAsync(e.C, e.Empresa, await RolAsync(e.C, "pago.registrar"));
        await CrearAsync(pagos, $"/cartera-inicial/{partida}/movimiento", new { Importe = 100m });
        (await e.C.DeleteAsync($"/cartera-inicial/{partida}")).StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Con_el_permiso_de_informes_se_consultan_y_con_el_de_cobros_no()
    {
        var e = await PrepararAsync();
        var remesa = Id(await GenerarAsync(e, false, e.Una));
        var consulta = await EntraAsync(e.C, e.Empresa, await RolAsync(e.C, "informe.leer"));
        L(await LeerAsync(consulta, Remesas)).Should().ContainSingle();
        T(await LeerAsync(consulta, $"{Remesas}/{remesa}"), "situacion").Should().Be("Preparada");
        (await consulta.PostAsJsonAsync($"{Remesas}/{remesa}/pagar", new { })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await consulta.GetAsync(new Uri($"{Remesas}/{remesa}/fichero", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var cobros = await EntraAsync(e.C, e.Empresa, await RolAsync(e.C, "cobro.registrar"));
        (await cobros.GetAsync(new Uri(Remesas, UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Con_el_periodo_cerrado_no_se_registra_el_pago()
    {
        var e = await PrepararAsync();
        var remesa = Id(await GenerarAsync(e, false, e.Una));
        await PonerAsync(e.C, "/parametros/bloqueos", new[] { new { Tipo = "Pago", Fecha = Ayudas.Hoy } });

        (await RechazoAsync(await e.C.PostAsJsonAsync($"{Remesas}/{remesa}/pagar", new { Fecha = Ayudas.Hoy }))).Should().EndWith("periodo_bloqueado");
        (await PendienteAsync(e.C, e.Una)).Should().Be(121m);
    }
}
