using System.Net;
using System.Net.Http.Json;
using System.Xml.Linq;
using AlxorCore.Documentos.Aplicacion;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using UglyToad.PdfPig;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// La factura después de emitirla: sus vencimientos, cómo y en qué cuenta se cobra, a quién se le ha mandado y las notas de la oficina, y la lista
/// con lo que falta por cobrar de cada una.
/// </summary>
public sealed class GestionFacturaEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private const string Caixa = "ES9121000418450200051332";
    private const string CaixaEnGrupos = "ES91 2100 0418 4502 0005 1332";
    private const string Sabadell = "ES2000810200280001234567";
    private const string DelCliente = "ES7620770024003102575766";

    private readonly FabricaApiPruebas _fabrica;

    public GestionFacturaEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdDto(Guid Id);
    private sealed record ProblemaDto(string? Title, string? Codigo);
    private sealed record PlazoDto(int Numero, DateOnly Fecha, decimal Importe);
    private sealed record CuentaDto(Guid? CuentaId, string Iban, string? Banco, string IbanFormateado);
    private sealed record ImpuestoDto(decimal PorcentajeIva, decimal Base, decimal CuotaIva);
    private sealed record FacturaDto(Guid Id, string NumeroCompleto, string Estado, DateOnly FechaVencimiento, decimal Total, string? Referencia, string? NotasInternas, Guid? FormaPagoId, string? FormaPagoNombre,
        CuentaDto? CuentaCobro, DateTimeOffset? EnviadaEn, string? EnviadaA, List<PlazoDto> Vencimientos, List<ImpuestoDto> Impuestos);
    private sealed record PlazoPropuestoDto(DateOnly Fecha, decimal Importe);
    private sealed record PropuestaDto(List<PlazoPropuestoDto> Vencimientos, CuentaDto? CuentaCobro);
    private sealed record PlazoCobroDto(int Numero, DateOnly Fecha, decimal Importe, decimal Pendiente, bool Vencido, int? RemesaNumero, bool RemesaCobrada);
    private sealed record CobroHechoDto(Guid Id, DateOnly Fecha, decimal Importe, string? Metodo, int? RemesaNumero);
    private sealed record CobroDto(decimal Total, decimal Cobrado, decimal Pendiente, string Situacion, List<PlazoCobroDto> Vencimientos, List<CobroHechoDto> Cobros);
    private sealed record EnListaDto(Guid Id, string NumeroCompleto, string Tipo, string ClienteNombre, string Situacion, decimal Total, decimal Cobrado, decimal Pendiente, DateOnly? ProximoVencimiento,
        string? FormaPagoNombre, string? Referencia, DateTimeOffset? EnviadaEn);
    private sealed record ListaDto(List<EnListaDto> Facturas, bool HayMas);
    private sealed record RemesaDto(Guid RemesaId, int Numero);
    private sealed record InvitadoDto(string EnlaceContrasena);
    private sealed record TokenDto(string Token);

    private static async Task<T> LeerAsync<T>(HttpResponseMessage r)
    {
        r.IsSuccessStatusCode.Should().BeTrue("{0}", await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task<string> ProblemaAsync(HttpResponseMessage r, HttpStatusCode estado, string codigo)
    {
        r.StatusCode.Should().Be(estado, "{0}", await r.Content.ReadAsStringAsync());
        var problema = (await r.Content.ReadFromJsonAsync<ProblemaDto>())!;
        problema.Codigo.Should().Be(codigo);
        return problema.Title!;
    }

    private static async Task<Guid> CrearAsync(HttpClient c, string ruta, object datos) => (await LeerAsync<IdDto>(await c.PostAsJsonAsync(ruta, datos))).Id;

    private static Task<Guid> ClienteAsync(HttpClient c, string nombre = "Frutas del Turia SL", string? nif = null, Guid? formaPagoId = null) =>
        CrearAsync(c, "/clientes", new { Nombre = nombre, NifFiscal = nif ?? Ayudas.GenerarNif(), FormaPagoId = formaPagoId });

    private static Task<Guid> FormaAsync(HttpClient c, string nombre, string medio, int dias = 30, int plazos = 1) => CrearAsync(c, "/formas-pago", new
    {
        Nombre = nombre, Medio = medio, GeneraVencimiento = true, DiasVencimiento = dias, NumeroPlazos = plazos, DiasEntrePlazos = plazos > 1 ? 30 : 0,
    });

    private static Task<Guid> CuentaAsync(HttpClient c, string alias, string iban, bool predeterminada = false) =>
        CrearAsync(c, "/tesoreria/cuentas-bancarias", new { Alias = alias, Iban = iban, Predeterminada = predeterminada });

    /// <summary>Una factura de un servicio: con 300 € son 363 € con su IVA.</summary>
    private static async Task<FacturaDto> FacturaAsync(HttpClient c, Guid cliente, decimal precio = 300m, Guid? formaPagoId = null, DateOnly? fecha = null, string descripcion = "Montaje") =>
        await LeerAsync<FacturaDto>(await c.PostAsJsonAsync("/facturas", new
        {
            ClienteId = cliente, FormaPagoId = formaPagoId, FechaEmision = fecha, Lineas = new[] { new { Cantidad = 1m, Descripcion = descripcion, PrecioUnitario = precio, CodigoIva = "IVA21" } },
        }));

    private static async Task<FacturaDto> VerAsync(HttpClient c, Guid id) => (await c.GetFromJsonAsync<FacturaDto>($"/facturas/{id}"))!;

    private static async Task<CobroDto> CobroAsync(HttpClient c, Guid id) => (await c.GetFromJsonAsync<CobroDto>($"/facturas/{id}/cobro"))!;

    private static Task<HttpResponseMessage> CambiarAsync(HttpClient c, FacturaDto f, object? cuenta = null, Guid? formaPagoId = null, string? referencia = null, string? notas = null, object? vencimientos = null) =>
        c.PutAsJsonAsync($"/facturas/{f.Id}/gestion", new { Referencia = referencia, NotasInternas = notas, FormaPagoId = formaPagoId, CuentaCobro = cuenta, Vencimientos = vencimientos });

    private static async Task<List<string>> ListaAsync(HttpClient c, string consulta = "") => (await c.GetFromJsonAsync<ListaDto>($"/facturas/lista{consulta}"))!.Facturas.Select(f => f.NumeroCompleto).ToList();

    private static async Task<string> TextoPdfAsync(HttpClient c, Guid id)
    {
        using var pdf = PdfDocument.Open(await c.GetByteArrayAsync($"/facturas/{id}/pdf"));
        return string.Join(' ', pdf.GetPages().Select(p => string.Join(' ', p.GetWords().Select(w => w.Text))));
    }

    private static async Task<XElement> FacturaeAsync(HttpClient c, Guid id) => XDocument.Load(await c.GetStreamAsync($"/facturas/{id}/facturae.xml")).Root!;

    [Fact]
    public async Task La_factura_dice_en_que_cuenta_ingresar_a_quien_paga_ingresando()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (transferencia, recibo) = (await FormaAsync(c, "Transferencia 30 días", "Transferencia"), await FormaAsync(c, "Recibo 30 días", "Domiciliacion"));
        var cliente = await ClienteAsync(c, nif: "B12345674");

        // Sin cuentas ni IBAN en los datos de la empresa no hay nada que decir.
        (await FacturaAsync(c, cliente)).CuentaCobro.Should().BeNull();
        (await c.PutAsJsonAsync("/empresas/actual/cobro", new { Iban = Caixa, IdentificadorAcreedor = "ES97000B12345678" })).EnsureSuccessStatusCode();
        (await FacturaAsync(c, cliente)).CuentaCobro.Should().Be(new CuentaDto(null, Caixa, null, CaixaEnGrupos), "la de los datos de la empresa");

        var caixa = await CuentaAsync(c, "Caixa", Caixa, predeterminada: true);
        var sabadell = await CuentaAsync(c, "Sabadell", Sabadell);
        var f = await FacturaAsync(c, cliente, formaPagoId: transferencia);
        (f.CuentaCobro!.CuentaId, f.CuentaCobro.Iban).Should().Be((caixa, Caixa), "la predeterminada");
        (await FacturaAsync(c, cliente, formaPagoId: recibo)).CuentaCobro.Should().BeNull("el recibo se le carga en la suya");

        // La que tiene en sus condiciones manda sobre la predeterminada.
        (await c.PutAsJsonAsync($"/clientes/{cliente}/condiciones", new { CuentaBancariaEmpresaId = sabadell })).EnsureSuccessStatusCode();
        (await FacturaAsync(c, cliente, formaPagoId: transferencia)).CuentaCobro!.CuentaId.Should().Be(sabadell);

        var texto = await TextoPdfAsync(c, f.Id);
        texto.Should().Contain("Ingresar en").And.Contain(CaixaEnGrupos);

        var plazo = (await FacturaeAsync(c, f.Id)).Descendants("PaymentDetails").Single().Elements("Installment").Single();
        plazo.Elements().Select(e => e.Name.LocalName).Should().Equal("InstallmentDueDate", "InstallmentAmount", "PaymentMeans", "AccountToBeCredited");
        (plazo.Element("InstallmentDueDate")!.Value, plazo.Element("InstallmentAmount")!.Value, plazo.Element("PaymentMeans")!.Value, plazo.Descendants("IBAN").Single().Value)
            .Should().Be((f.FechaVencimiento.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), "363.00", "04", Caixa));

        // La rectificativa se cobra en la misma, que es la que tiene el cliente.
        var rectificativa = await LeerAsync<FacturaDto>(await c.PostAsJsonAsync($"/facturas/{f.Id}/rectificar", new
        {
            Motivo = "Precio", Lineas = new[] { new { Cantidad = 1m, Descripcion = "Montaje", PrecioUnitario = 200m, CodigoIva = "IVA21" } },
        }));
        rectificativa.CuentaCobro.Should().Be(f.CuentaCobro);
        rectificativa.Impuestos.Should().Equal(new ImpuestoDto(21m, 200m, 42m));
    }

    [Fact]
    public async Task Los_vencimientos_se_cambian_despues_de_emitirla_y_el_cobro_se_reparte_entre_ellos()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var f = await FacturaAsync(c, await ClienteAsync(c), fecha: Ayudas.Hoy);
        var (pronto, tarde) = (Ayudas.Hoy.AddDays(10), Ayudas.Hoy.AddDays(80));

        var mal = await ProblemaAsync(await CambiarAsync(c, f, vencimientos: new[] { new { Fecha = pronto, Importe = 100m } }), HttpStatusCode.BadRequest, "factura.vencimientos_no_suman");
        mal.Should().Contain("100,00").And.Contain("363,00");

        f = await LeerAsync<FacturaDto>(await CambiarAsync(c, f, referencia: "PO-2207", notas: "Llamar antes de reclamar",
            vencimientos: new[] { new { Fecha = tarde, Importe = 263m }, new { Fecha = pronto, Importe = 100m } }));
        f.Vencimientos.Should().BeEquivalentTo([new PlazoDto(1, pronto, 100m), new PlazoDto(2, tarde, 263m)]);
        (f.FechaVencimiento, f.Referencia, f.NotasInternas).Should().Be((tarde, "PO-2207", "Llamar antes de reclamar"));
        f.Should().BeEquivalentTo(await VerAsync(c, f.Id), "es lo que ha quedado guardado");
        (await TextoPdfAsync(c, f.Id)).Should().Contain($"{pronto:dd/MM/yyyy}: 100,00 €").And.Contain($"{tarde:dd/MM/yyyy}: 263,00 €").And.Contain("PO-2207").And.NotContain("Llamar antes");

        (await c.PostAsJsonAsync("/cobros", new { FacturaId = f.Id, Importe = 150m, Metodo = "Transferencia" })).EnsureSuccessStatusCode();
        var cobro = await CobroAsync(c, f.Id);
        (cobro.Total, cobro.Cobrado, cobro.Pendiente, cobro.Situacion).Should().Be((363m, 150m, 213m, "PorCobrar"));
        cobro.Vencimientos.Select(v => (v.Numero, v.Pendiente, v.Vencido)).Should().Equal((1, 0m, false), (2, 213m, false));
        cobro.Cobros.Should().ContainSingle().Which.Should().Match<CobroHechoDto>(x => x.Importe == 150m && x.Metodo == "Transferencia" && x.Fecha == Ayudas.Hoy && x.RemesaNumero == null);

        // Sin mandar los vencimientos se quedan como están.
        f = await LeerAsync<FacturaDto>(await CambiarAsync(c, f, referencia: "PO-2208"));
        (f.Vencimientos.Count, f.Referencia, f.NotasInternas).Should().Be((2, "PO-2208", null));
        (await c.DeleteAsync(new Uri($"/tesoreria/movimientos/{cobro.Cobros[0].Id}", UriKind.Relative))).EnsureSuccessStatusCode();
        (await CobroAsync(c, f.Id)).Should().Match<CobroDto>(x => x.Cobrado == 0m && x.Pendiente == 363m && x.Cobros.Count == 0);
    }

    [Fact]
    public async Task Otra_forma_de_pago_propone_sus_vencimientos_y_la_cuenta()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var caixa = await CuentaAsync(c, "Caixa", Caixa);
        var (plazos, recibo) = (await FormaAsync(c, "Transferencia 30/60", "Transferencia", 30, 2), await FormaAsync(c, "Recibo 15 días", "Domiciliacion", 15));
        var f = await FacturaAsync(c, await ClienteAsync(c), formaPagoId: recibo, fecha: Ayudas.Hoy);
        f.CuentaCobro.Should().BeNull();

        var propuesta = (await c.GetFromJsonAsync<PropuestaDto>($"/facturas/{f.Id}/vencimientos/propuesta?formaPagoId={plazos}"))!;
        propuesta.Vencimientos.Should().Equal(new PlazoPropuestoDto(Ayudas.Hoy.AddDays(30), 181.5m), new PlazoPropuestoDto(Ayudas.Hoy.AddDays(60), 181.5m));
        propuesta.CuentaCobro!.CuentaId.Should().Be(caixa);
        (await VerAsync(c, f.Id)).FormaPagoId.Should().Be(recibo, "proponer no cambia nada");

        f = await LeerAsync<FacturaDto>(await CambiarAsync(c, f, new { propuesta.CuentaCobro.CuentaId }, plazos, vencimientos: propuesta.Vencimientos));
        (f.FormaPagoNombre, f.CuentaCobro!.Iban, f.Vencimientos.Count).Should().Be(("Transferencia 30/60", Caixa, 2));

        // Con otra cuenta que no es suya, o una forma de pago que no existe, no se guarda nada.
        await ProblemaAsync(await CambiarAsync(c, f, new { CuentaId = Guid.NewGuid() }, plazos), HttpStatusCode.BadRequest, "factura.cuenta_cobro");
        await ProblemaAsync(await CambiarAsync(c, f, formaPagoId: Guid.NewGuid()), HttpStatusCode.BadRequest, "forma_pago.no_encontrada");
        (await LeerAsync<FacturaDto>(await CambiarAsync(c, f, null, plazos))).CuentaCobro.Should().BeNull("se le puede no decir ninguna");
    }

    [Fact]
    public async Task Lo_que_va_en_una_remesa_no_se_cambia_y_lo_demas_si()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await c.PutAsJsonAsync("/empresas/actual/cobro", new { Iban = Caixa, IdentificadorAcreedor = "ES97000B12345678" })).EnsureSuccessStatusCode();
        var recibo = await FormaAsync(c, "Recibo 30/60/90", "Domiciliacion", 30, 3);
        var cliente = await CrearAsync(c, "/clientes", new { Nombre = "Almacenes Turia SL", NifFiscal = "B12345674", Iban = DelCliente, MandatoReferencia = "MND-77", MandatoFecha = "2025-01-10" });
        var f = await FacturaAsync(c, cliente, formaPagoId: recibo, fecha: Ayudas.Hoy);
        var segundo = f.Vencimientos.Single(v => v.Numero == 2);
        var remesa = await LeerAsync<RemesaDto>(await c.PostAsJsonAsync("/tesoreria/remesa", new { Vencimientos = new[] { new { Tipo = "Factura", DocumentoId = f.Id, Numero = 2 } } }));

        (await CobroAsync(c, f.Id)).Vencimientos.Select(v => (v.Numero, v.RemesaNumero, v.RemesaCobrada)).Should().Equal((1, null, false), (2, remesa.Numero, false), (3, null, false));
        var unoSolo = new[] { new { Fecha = Ayudas.Hoy.AddDays(45), Importe = 363m } };
        (await ProblemaAsync(await CambiarAsync(c, f, formaPagoId: recibo, vencimientos: unoSolo), HttpStatusCode.Conflict, "factura.vencimiento_en_remesa")).Should().Contain($"{segundo.Fecha:dd/MM/yyyy}");

        // La propuesta ya cuenta con él: reparte solo lo demás.
        var propuesta = (await c.GetFromJsonAsync<PropuestaDto>($"/facturas/{f.Id}/vencimientos/propuesta"))!;
        propuesta.Vencimientos.Should().Equal(new PlazoPropuestoDto(Ayudas.Hoy, 242m), new PlazoPropuestoDto(segundo.Fecha, 121m));
        f = await LeerAsync<FacturaDto>(await CambiarAsync(c, f, vencimientos: propuesta.Vencimientos));
        f.Vencimientos.Should().BeEquivalentTo([new PlazoDto(1, Ayudas.Hoy, 242m), segundo]);

        // Cobrada la remesa, su cobro es de ese vencimiento y sigue sin poder tocarse; anulada otra, el suyo queda libre.
        (await c.PostAsJsonAsync($"/tesoreria/remesas/{remesa.RemesaId}/cobrar", new { })).EnsureSuccessStatusCode();
        var cobro = await CobroAsync(c, f.Id);
        cobro.Vencimientos.Select(v => (v.Numero, v.Pendiente, v.RemesaCobrada)).Should().Equal((1, 242m, false), (2, 0m, true));
        cobro.Cobros.Should().ContainSingle().Which.RemesaNumero.Should().Be(remesa.Numero);
        await ProblemaAsync(await CambiarAsync(c, f, vencimientos: unoSolo), HttpStatusCode.Conflict, "factura.vencimiento_en_remesa");

        var otra = await FacturaAsync(c, cliente, formaPagoId: recibo, fecha: Ayudas.Hoy);
        var suya = await LeerAsync<RemesaDto>(await c.PostAsJsonAsync("/tesoreria/remesa", new { FacturaIds = new[] { otra.Id } }));
        await ProblemaAsync(await CambiarAsync(c, otra, vencimientos: unoSolo), HttpStatusCode.Conflict, "factura.vencimiento_en_remesa");
        (await c.PostAsJsonAsync($"/tesoreria/remesas/{suya.RemesaId}/anular", new { })).EnsureSuccessStatusCode();
        (await LeerAsync<FacturaDto>(await CambiarAsync(c, otra, vencimientos: unoSolo))).Vencimientos.Should().ContainSingle();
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

    [Fact]
    public async Task Al_mandarla_queda_anotado_y_deja_de_salir_entre_las_que_faltan_por_enviar()
    {
        var correo = new CorreoCapturado();
        using var fabrica = _fabrica.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddScoped<IServicioCorreo>(_ => correo)));
        var (c, _) = await Ayudas.ConEmpresaAsync(fabrica);
        var cliente = await ClienteAsync(c);
        var (una, otra) = (await FacturaAsync(c, cliente), await FacturaAsync(c, cliente));
        await LeerAsync<FacturaDto>(await c.PostAsJsonAsync("/tickets", new { Lineas = new[] { new { Cantidad = 1m, Descripcion = "Café", PrecioUnitario = 2m, CodigoIva = "IVA10" } } }));
        (await ListaAsync(c, "?sinEnviar=true")).Should().BeEquivalentTo([una.NumeroCompleto, otra.NumeroCompleto], "un ticket se da en mano");

        (await c.PostAsJsonAsync($"/facturas/{una.Id}/enviar", new { Email = "mal" })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await VerAsync(c, una.Id)).EnviadaEn.Should().BeNull();
        (await c.PostAsJsonAsync($"/facturas/{una.Id}/enviar", new { Email = "compras@ejemplo.es; pagos@ejemplo.es" })).StatusCode.Should().Be(HttpStatusCode.NoContent);

        correo.Mensajes.Should().ContainSingle();
        una = await VerAsync(c, una.Id);
        una.EnviadaA.Should().Contain("compras@ejemplo.es").And.Contain("pagos@ejemplo.es");
        una.EnviadaEn.Should().BeCloseTo(DateTimeOffset.UtcNow, TimeSpan.FromMinutes(2));
        (await ListaAsync(c, "?sinEnviar=true")).Should().Equal(otra.NumeroCompleto);
    }

    [Fact]
    public async Task La_lista_dice_lo_que_falta_por_cobrar_y_se_filtra_por_ello()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (turia, ebro) = (await ClienteAsync(c), await ClienteAsync(c, "Hortalizas 100% Ebro SL", "B12345674"));
        var recibo = await FormaAsync(c, "Recibo 30 días", "Domiciliacion");
        var hace2Meses = Ayudas.Hoy.AddDays(-60);
        var vencida = await FacturaAsync(c, turia, formaPagoId: recibo, fecha: hace2Meses, descripcion: "Transporte_frigorífico");
        var enParte = await FacturaAsync(c, ebro, formaPagoId: recibo, fecha: Ayudas.Hoy);
        var cobrada = await FacturaAsync(c, ebro, 100m, recibo, Ayudas.Hoy);
        var anulada = await FacturaAsync(c, turia, 50m, recibo, Ayudas.Hoy);
        var original = await FacturaAsync(c, turia, 80m, recibo, Ayudas.Hoy);
        (await c.PostAsJsonAsync("/cobros", new { FacturaId = enParte.Id, Importe = 63m })).EnsureSuccessStatusCode();
        (await c.PostAsJsonAsync("/cobros", new { FacturaId = cobrada.Id, Importe = 121m })).EnsureSuccessStatusCode();
        (await c.PostAsJsonAsync($"/facturas/{anulada.Id}/anular", new { Motivo = "Duplicada" })).EnsureSuccessStatusCode();
        var rectificativa = await LeerAsync<FacturaDto>(await c.PostAsJsonAsync($"/facturas/{original.Id}/rectificar", new
        {
            Motivo = "Precio", Lineas = new[] { new { Cantidad = 1m, Descripcion = "Montaje", PrecioUnitario = 70m, CodigoIva = "IVA21" } },
        }));
        await LeerAsync<FacturaDto>(await CambiarAsync(c, enParte, formaPagoId: recibo, referencia: "PO-91"));

        var lista = (await c.GetFromJsonAsync<ListaDto>("/facturas/lista"))!;
        lista.HayMas.Should().BeFalse();
        lista.Facturas.Should().HaveCount(6);
        lista.Facturas[^1].Id.Should().Be(vencida.Id, "lo último, arriba");
        EnListaDto Una(FacturaDto f) => lista.Facturas.Single(x => x.Id == f.Id);
        Una(vencida).Should().Match<EnListaDto>(x => x.Situacion == "Vencida" && x.Pendiente == 363m && x.ProximoVencimiento == hace2Meses.AddDays(30) && x.FormaPagoNombre == "Recibo 30 días");
        Una(enParte).Should().Match<EnListaDto>(x => x.Situacion == "PorCobrar" && x.Cobrado == 63m && x.Pendiente == 300m && x.ProximoVencimiento == Ayudas.Hoy.AddDays(30) && x.Referencia == "PO-91");
        Una(cobrada).Should().Match<EnListaDto>(x => x.Situacion == "Cobrada" && x.Pendiente == 0m && x.ProximoVencimiento == null);
        Una(anulada).Should().Match<EnListaDto>(x => x.Situacion == "Anulada" && x.Pendiente == 0m);
        Una(original).Should().Match<EnListaDto>(x => x.Situacion == "Rectificada" && x.Pendiente == 0m);
        Una(rectificativa).Should().Match<EnListaDto>(x => x.Situacion == "PorCobrar" && x.Tipo == "Rectificativa" && x.Pendiente == 84.7m);

        async Task DaAsync(string consulta, params FacturaDto[] facturas) => (await ListaAsync(c, consulta)).Should().BeEquivalentTo(facturas.Select(f => f.NumeroCompleto), consulta);
        await DaAsync("?situacion=PorCobrar", vencida, enParte, rectificativa);
        await DaAsync("?situacion=Vencida", vencida);
        await DaAsync("?situacion=Cobrada", cobrada);
        await DaAsync("?situacion=Anulada", anulada);
        await DaAsync("?situacion=Rectificada", original);
        await DaAsync("?tipo=Rectificativa", rectificativa);
        await DaAsync($"?clienteId={ebro}", enParte, cobrada);
        await DaAsync($"?hasta={hace2Meses:yyyy-MM-dd}", vencida);
        await DaAsync($"?desde={Ayudas.Hoy:yyyy-MM-dd}&situacion=PorCobrar", enParte, rectificativa);
        await DaAsync("?texto=turia", vencida, anulada, original, rectificativa);
        await DaAsync("?texto=po-91", enParte);
        await DaAsync("?texto=B12345674", enParte, cobrada);
        await DaAsync("?texto=transporte_frig", vencida);
        await DaAsync("?texto=100%25", enParte, cobrada);
        await DaAsync("?texto=montaje_x");

        // De lo que ya no vale solo cambian las notas.
        await ProblemaAsync(await CambiarAsync(c, anulada, formaPagoId: recibo, referencia: "PO-92"), HttpStatusCode.Conflict, "factura.no_cambia");
        (await LeerAsync<FacturaDto>(await CambiarAsync(c, anulada, formaPagoId: recibo, notas: "La buena es la siguiente"))).NotasInternas.Should().Be("La buena es la siguiente");
    }

    [Fact]
    public async Task Quien_solo_consulta_la_ve_pero_no_la_cambia_y_otra_empresa_ni_la_ve()
    {
        var (c, empresaId) = await Ayudas.ConEmpresaAsync(_fabrica);
        var f = await FacturaAsync(c, await ClienteAsync(c));

        var email = Ayudas.EmailUnico();
        var invitado = await LeerAsync<InvitadoDto>(await c.PostAsJsonAsync("/usuarios/invitar", new { Email = email, Nombre = "Consulta", Rol = "solo_lectura" }));
        var anonimo = _fabrica.CreateClient();
        (await anonimo.PostAsJsonAsync("/auth/restablecer", new { Token = invitado.EnlaceContrasena, NuevaContrasena = "Contrasena1!" })).EnsureSuccessStatusCode();
        var lector = _fabrica.CreateClient();
        lector.DefaultRequestHeaders.Authorization = new("Bearer", (await LeerAsync<TokenDto>(await anonimo.PostAsJsonAsync("/auth/login", new { Email = email, Contrasena = "Contrasena1!" }))).Token);
        lector.DefaultRequestHeaders.Authorization = new("Bearer", (await LeerAsync<TokenDto>(await lector.PostAsync(new Uri($"/empresas/{empresaId}/seleccionar", UriKind.Relative), null))).Token);
        (await ListaAsync(lector)).Should().Equal(f.NumeroCompleto);
        (await CobroAsync(lector, f.Id)).Pendiente.Should().Be(363m);
        (await CambiarAsync(lector, f, referencia: "X")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var (otra, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await ListaAsync(otra)).Should().BeEmpty();
        (await otra.GetAsync(new Uri($"/facturas/{f.Id}/cobro", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await otra.GetAsync(new Uri($"/facturas/{f.Id}/vencimientos/propuesta", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.NotFound);
        await ProblemaAsync(await CambiarAsync(otra, f, referencia: "X"), HttpStatusCode.NotFound, "factura.no_encontrada");
    }
}
