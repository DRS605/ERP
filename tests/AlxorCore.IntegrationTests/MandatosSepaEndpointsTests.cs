using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Mandatos SEPA (T4b): cada empresa tiene los suyos por deudor, en una de sus cuentas. La remesa elige el
/// mandato de cada adeudo y de su uso saca la secuencia (FRST, RCUR, OOFF), la caducidad (36 meses), el
/// esquema (CORE y B2B en remesas separadas) y la modificación del mandato (AMD/SMNDA).
/// </summary>
public sealed class MandatosSepaEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private const string Caixa = "ES9121000418450200051332";
    private const string CaixaOtra = "ES7921000813610123456789";
    private const string Sabadell = "ES2000810200280001234567";
    private const string Acreedor = "ES97000B12345678";

    private readonly FabricaApiPruebas _fabrica;

    public MandatosSepaEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record ClienteResp(Guid Id, Guid? SujetoId, string? Iban, string? MandatoReferencia, DateOnly? MandatoFecha);
    private sealed record FacturaResp(Guid Id, string NumeroCompleto, decimal Total);
    private sealed record ModificacionResp(string? ReferenciaAnterior, string? IbanAnterior, bool OtraEntidad);
    private sealed record MandatoResp(Guid Id, Guid SujetoId, string Referencia, string Esquema, string Tipo, DateOnly? FechaFirma, Guid? CuentaId, string? Iban,
        string? Bic, string? Titular, DateOnly? FechaBaja, string? MotivoBaja, int Adeudos, DateOnly? UltimoCargo, string Estado, string? Aviso, DateOnly? CaducaEl,
        string SiguienteSecuencia, ModificacionResp? Modificacion, string CodigoEsquema, bool Presentado);
    private sealed record RemesaResp(string FicheroXml, int NumeroAdeudos, decimal Total, List<string> Omitidas, Guid RemesaId, int Numero);
    private sealed record LineaResp(Guid Id, string Estado, Guid? MandatoId, string? MandatoReferencia, string? Iban, string? Secuencia);
    private sealed record RemesaDetalle(Guid Id, string Esquema, string Secuencia, List<LineaResp>? Lineas);
    private sealed record VencimientoResp(Guid DocumentoId, bool Domiciliable, string? Motivo, string? MandatoReferencia, string? Esquema, string? Secuencia, string? Iban);
    private sealed record CuentaResp(Guid Id, string Iban);
    private sealed record BancosResp(List<CuentaResp> Cuentas);
    private sealed record ProblemaResp(string? Title, string? Codigo);
    private sealed record FicheroCsbResp(string Fichero, int NumeroRegistros);
    private sealed record GrupoResp(Guid Id);
    private sealed record EmpresaResp(Guid Id);
    private sealed record SeleccionResp(string Token);

    private static async Task<string> MotivoAsync(HttpResponseMessage r) => (await r.Content.ReadFromJsonAsync<ProblemaResp>())!.Title ?? string.Empty;

    private static int Contar(string texto, string patron) => Regex.Matches(texto, Regex.Escape(patron)).Count;

    private static async Task<HttpClient> EmpresaConCobroAsync(FabricaApiPruebas fabrica)
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(fabrica);
        var r = await cli.PutAsJsonAsync("/empresas/actual/cobro", new { Iban = Caixa, IdentificadorAcreedor = Acreedor });
        r.StatusCode.Should().Be(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());
        return cli;
    }

    private static async Task<ClienteResp> ClienteAsync(HttpClient cli, object datos)
    {
        var r = await cli.PostAsJsonAsync("/clientes", datos);
        r.StatusCode.Should().Be(HttpStatusCode.Created, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<ClienteResp>())!;
    }

    private static async Task<FacturaResp> FacturaAsync(HttpClient cli, Guid clienteId, decimal precio = 100m)
    {
        var r = await cli.PostAsJsonAsync("/facturas", new { ClienteId = clienteId, Lineas = new[] { new { Cantidad = 1m, Descripcion = "Cuota", PrecioUnitario = precio, CodigoIva = "IVA0" } } });
        r.StatusCode.Should().Be(HttpStatusCode.Created, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<FacturaResp>())!;
    }

    private static async Task<RemesaResp> RemesarAsync(HttpClient cli, object cuerpo)
    {
        var r = await cli.PostAsJsonAsync("/tesoreria/remesa", cuerpo);
        r.StatusCode.Should().Be(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<RemesaResp>())!;
    }

    private static async Task<List<MandatoResp>> MandatosAsync(HttpClient cli, Guid sujetoId) =>
        (await cli.GetFromJsonAsync<List<MandatoResp>>($"/sujetos/{sujetoId}/mandatos"))!;

    private static async Task<MandatoResp> MandatoAsync(HttpClient cli, Guid id) =>
        (await cli.GetFromJsonAsync<MandatoResp>($"/sujetos/mandatos/{id}"))!;

    private static async Task<MandatoResp> CrearMandatoAsync(HttpClient cli, Guid sujetoId, object datos)
    {
        var r = await cli.PostAsJsonAsync($"/sujetos/{sujetoId}/mandatos", datos);
        r.StatusCode.Should().Be(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<MandatoResp>())!;
    }

    [Fact]
    public async Task Alta_con_referencia_automatica_edicion_baja_y_proyeccion_en_la_ficha()
    {
        var cli = await EmpresaConCobroAsync(_fabrica);
        var cliente = await ClienteAsync(cli, new { Nombre = "Huerta Levante SL", NifFiscal = "B12345674", Iban = Caixa });
        var sujeto = cliente.SujetoId!.Value;
        cliente.MandatoReferencia.Should().BeNull();
        (await MandatosAsync(cli, sujeto)).Should().BeEmpty();

        // Sin referencia: NIF-001, en la cuenta predeterminada para cobros, CORE recurrente, pendiente de firma.
        var primero = await CrearMandatoAsync(cli, sujeto, new { });
        primero.Referencia.Should().Be("B12345674-001");
        primero.Iban.Should().Be(Caixa);
        primero.Bic.Should().Be("CAIXESBBXXX");
        primero.Esquema.Should().Be("Core");
        primero.Tipo.Should().Be("Recurrente");
        primero.Estado.Should().Be("PendienteFirma");
        primero.Aviso.Should().Contain("pendiente de firma");
        primero.SiguienteSecuencia.Should().Be("FRST");

        var segundo = await CrearMandatoAsync(cli, sujeto, new { Esquema = "B2B", Tipo = "Unico", FechaFirma = "2025-03-01" });
        segundo.Referencia.Should().Be("B12345674-002");
        segundo.Estado.Should().Be("Vigente");
        segundo.SiguienteSecuencia.Should().Be("OOFF");
        segundo.CaducaEl.Should().Be(new DateOnly(2028, 3, 1));

        // La referencia no se repite en la empresa (sin distinguir mayúsculas).
        (await cli.PostAsJsonAsync($"/sujetos/{sujeto}/mandatos", new { Referencia = "B12345674-001" })).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await cli.PostAsJsonAsync($"/sujetos/{sujeto}/mandatos", new { Referencia = " b12345674 - 001 " })).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await cli.PostAsJsonAsync($"/sujetos/{sujeto}/mandatos", new { Referencia = "MND_1" })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await cli.PostAsJsonAsync($"/sujetos/{sujeto}/mandatos", new { Referencia = "M-FUT", FechaFirma = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(5) }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // Firmarlo y cambiar las notas.
        var put = await cli.PutAsJsonAsync($"/sujetos/mandatos/{primero.Id}", new { Referencia = "B12345674-001", FechaFirma = "2025-01-10", Notas = "Firmado en oficina" });
        put.StatusCode.Should().Be(HttpStatusCode.OK, await put.Content.ReadAsStringAsync());
        (await put.Content.ReadFromJsonAsync<MandatoResp>())!.Estado.Should().Be("Vigente");

        // La ficha muestra el mandato vigente más reciente de la cuenta de cobros.
        var ficha = (await cli.GetFromJsonAsync<ClienteResp>($"/clientes/{cliente.Id}"))!;
        ficha.MandatoReferencia.Should().Be("B12345674-002");
        ficha.MandatoFecha.Should().Be(new DateOnly(2025, 3, 1));

        // Baja (se conserva), reactivación y eliminación de uno que nunca se presentó.
        var baja = await cli.PostAsJsonAsync($"/sujetos/mandatos/{segundo.Id}/baja", new { Motivo = "Sustituido" });
        baja.StatusCode.Should().Be(HttpStatusCode.OK, await baja.Content.ReadAsStringAsync());
        var deBaja = (await baja.Content.ReadFromJsonAsync<MandatoResp>())!;
        deBaja.Estado.Should().Be("Baja");
        deBaja.MotivoBaja.Should().Be("Sustituido");
        (await cli.GetFromJsonAsync<ClienteResp>($"/clientes/{cliente.Id}"))!.MandatoReferencia.Should().Be("B12345674-001");
        (await cli.PostAsync(new Uri($"/sujetos/mandatos/{segundo.Id}/reactivar", UriKind.Relative), null)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await MandatoAsync(cli, segundo.Id)).Estado.Should().Be("Vigente");

        var lista = await MandatosAsync(cli, sujeto);
        lista.Select(m => m.Referencia).Should().BeEquivalentTo("B12345674-001", "B12345674-002");
        (await cli.DeleteAsync(new Uri($"/sujetos/mandatos/{segundo.Id}", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await cli.GetAsync(new Uri($"/sujetos/mandatos/{segundo.Id}", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task La_ficha_crea_el_mandato_y_si_cambia_el_iban_lo_pasa_a_la_cuenta_nueva()
    {
        var cli = await EmpresaConCobroAsync(_fabrica);
        var cliente = await ClienteAsync(cli, new { Nombre = "Cítricos Sur SL", NifFiscal = "B12345674", Iban = Caixa, MandatoReferencia = "MND-FICHA", MandatoFecha = "2025-01-10" });
        cliente.MandatoReferencia.Should().Be("MND-FICHA");

        var mandato = (await MandatosAsync(cli, cliente.SujetoId!.Value)).Should().ContainSingle().Subject;
        mandato.Iban.Should().Be(Caixa);
        mandato.Esquema.Should().Be("Core");
        mandato.FechaFirma.Should().Be(new DateOnly(2025, 1, 10));

        var put = await cli.PutAsJsonAsync($"/clientes/{cliente.Id}", new { Nombre = "Cítricos Sur SL", Iban = Sabadell });
        put.StatusCode.Should().Be(HttpStatusCode.OK, await put.Content.ReadAsStringAsync());
        var ficha = (await put.Content.ReadFromJsonAsync<ClienteResp>())!;
        ficha.Iban.Should().Be(Sabadell);
        ficha.MandatoReferencia.Should().Be("MND-FICHA");
        (await MandatoAsync(cli, mandato.Id)).Iban.Should().Be(Sabadell);

        // Otra referencia en la ficha cambia la del mandato (no crea otro).
        put = await cli.PutAsJsonAsync($"/clientes/{cliente.Id}", new { Nombre = "Cítricos Sur SL", MandatoReferencia = "MND-FICHA-2" });
        put.StatusCode.Should().Be(HttpStatusCode.OK, await put.Content.ReadAsStringAsync());
        (await MandatosAsync(cli, cliente.SujetoId!.Value)).Should().ContainSingle().Which.Referencia.Should().Be("MND-FICHA-2");
    }

    [Fact]
    public async Task Cada_empresa_del_grupo_tiene_sus_mandatos()
    {
        var cli = await EmpresaConCobroAsync(_fabrica);
        var cliente = await ClienteAsync(cli, new { Nombre = "Grupo Compartido SL", NifFiscal = "B12345674", Iban = Caixa, MandatoReferencia = "MND-A", MandatoFecha = "2025-01-10" });
        var grupo = (await cli.GetFromJsonAsync<GrupoResp>("/grupos/actual"))!.Id;

        var empresaB = (await (await cli.PostAsJsonAsync("/empresas", new { Nif = Ayudas.GenerarNif(), RazonSocial = "Empresa B SL", GrupoId = grupo }))
            .Content.ReadFromJsonAsync<EmpresaResp>())!.Id;
        var sel = (await (await cli.PostAsync(new Uri($"/empresas/{empresaB}/seleccionar", UriKind.Relative), null)).Content.ReadFromJsonAsync<SeleccionResp>())!;
        cli.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", sel.Token);

        (await MandatosAsync(cli, cliente.SujetoId!.Value)).Should().BeEmpty();
        (await cli.GetFromJsonAsync<ClienteResp>($"/clientes/{cliente.Id}"))!.MandatoReferencia.Should().BeNull();
        // En la empresa B la misma referencia está libre.
        (await CrearMandatoAsync(cli, cliente.SujetoId!.Value, new { Referencia = "MND-A", FechaFirma = "2025-02-01" })).Referencia.Should().Be("MND-A");
    }

    [Fact]
    public async Task Primero_FRST_y_luego_RCUR_dentro_de_una_remesa_y_entre_remesas()
    {
        var cli = await EmpresaConCobroAsync(_fabrica);
        var cliente = await ClienteAsync(cli, new { Nombre = "Recurrente SL", NifFiscal = "B12345674", Iban = Caixa, MandatoReferencia = "MND-REC", MandatoFecha = "2025-01-10" });
        var f1 = await FacturaAsync(cli, cliente.Id, 100m);
        var f2 = await FacturaAsync(cli, cliente.Id, 50m);
        var f3 = await FacturaAsync(cli, cliente.Id, 25m);

        var vencimientos = (await cli.GetFromJsonAsync<List<VencimientoResp>>("/tesoreria/remesas/vencimientos"))!;
        var v1 = vencimientos.Single(v => v.DocumentoId == f1.Id);
        v1.Domiciliable.Should().BeTrue();
        v1.MandatoReferencia.Should().Be("MND-REC");
        v1.Esquema.Should().Be("CORE");
        v1.Secuencia.Should().Be("FRST");
        v1.Iban.Should().Be("ES91 2100 0418 4502 0005 1332");

        var primera = await RemesarAsync(cli, new { FacturaIds = new[] { f1.Id, f2.Id } });
        primera.NumeroAdeudos.Should().Be(2);
        Contar(primera.FicheroXml, "<SeqTp>FRST</SeqTp>").Should().Be(1);
        Contar(primera.FicheroXml, "<SeqTp>RCUR</SeqTp>").Should().Be(1);
        primera.FicheroXml.Should().Contain("<MndtId>MND-REC</MndtId>").And.Contain("<DtOfSgntr>2025-01-10</DtOfSgntr>")
            .And.Contain("<Cd>CORE</Cd>").And.NotContain("AmdmntInd");
        // BIC de las dos entidades (acreedor y deudor) y el nombre del deudor.
        Contar(primera.FicheroXml, "<BIC>CAIXESBBXXX</BIC>").Should().BeGreaterThanOrEqualTo(2);
        primera.FicheroXml.Should().Contain("<Nm>Recurrente SL</Nm>");

        var detalle = (await cli.GetFromJsonAsync<RemesaDetalle>($"/tesoreria/remesas/{primera.RemesaId}"))!;
        detalle.Esquema.Should().Be("CORE");
        detalle.Secuencia.Should().Be("VARIAS");
        detalle.Lineas!.Should().OnlyContain(l => l.MandatoReferencia == "MND-REC" && l.MandatoId != null && l.Iban == "ES91 2100 0418 4502 0005 1332");
        detalle.Lineas!.Select(l => l.Secuencia).Should().BeEquivalentTo("FRST", "RCUR");

        var mandato = (await MandatosAsync(cli, cliente.SujetoId!.Value)).Single();
        mandato.Adeudos.Should().Be(2);
        mandato.Presentado.Should().BeTrue();
        mandato.SiguienteSecuencia.Should().Be("RCUR");

        var segunda = await RemesarAsync(cli, new { FacturaIds = new[] { f3.Id } });
        segunda.FicheroXml.Should().Contain("<SeqTp>RCUR</SeqTp>").And.NotContain("FRST");
        (await cli.GetFromJsonAsync<RemesaDetalle>($"/tesoreria/remesas/{segunda.RemesaId}"))!.Secuencia.Should().Be("RCUR");

        // Ya presentado: ni se elimina ni cambia de esquema, ni se borra su cuenta.
        (await cli.DeleteAsync(new Uri($"/sujetos/mandatos/{mandato.Id}", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await cli.PutAsJsonAsync($"/sujetos/mandatos/{mandato.Id}", new { Referencia = "MND-REC", Esquema = "B2B", FechaFirma = "2025-01-10" }))
            .StatusCode.Should().Be(HttpStatusCode.Conflict);
        var quitar = await cli.PutAsJsonAsync($"/sujetos/{cliente.SujetoId}/bancos", new { Cuentas = new[] { new { Iban = Sabadell, PredeterminadaCobros = true } } });
        quitar.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await MotivoAsync(quitar)).Should().Contain("MND-REC");
    }

    [Fact]
    public async Task Un_mandato_de_pago_unico_se_consume_con_el_primer_adeudo()
    {
        var cli = await EmpresaConCobroAsync(_fabrica);
        var cliente = await ClienteAsync(cli, new { Nombre = "Único SL", NifFiscal = "B12345674", Iban = Caixa });
        await CrearMandatoAsync(cli, cliente.SujetoId!.Value, new { Referencia = "MND-UNO", Tipo = "Unico", FechaFirma = "2025-05-05" });
        var f1 = await FacturaAsync(cli, cliente.Id, 100m);
        var f2 = await FacturaAsync(cli, cliente.Id, 60m);

        var remesa = await RemesarAsync(cli, new { FacturaIds = new[] { f1.Id, f2.Id } });
        remesa.NumeroAdeudos.Should().Be(1);
        remesa.FicheroXml.Should().Contain("<SeqTp>OOFF</SeqTp>");
        remesa.Omitidas.Should().ContainSingle().Which.Should().Contain("un solo adeudo");

        var otra = await cli.PostAsJsonAsync("/tesoreria/remesa", new { FacturaIds = new[] { f2.Id } });
        otra.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await MotivoAsync(otra)).Should().Contain("ya se usó");
    }

    [Fact]
    public async Task CORE_y_B2B_van_en_remesas_distintas()
    {
        var cli = await EmpresaConCobroAsync(_fabrica);
        var core = await ClienteAsync(cli, new { Nombre = "Particular", NifFiscal = "12345678Z", Iban = Caixa, MandatoReferencia = "MND-CORE", MandatoFecha = "2025-01-10" });
        var b2b = await ClienteAsync(cli, new { Nombre = "Empresa Cliente SL", NifFiscal = "B12345674", Iban = Sabadell });
        await CrearMandatoAsync(cli, b2b.SujetoId!.Value, new { Referencia = "MND-B2B", Esquema = "B2B", FechaFirma = "2025-02-02" });
        var fCore = await FacturaAsync(cli, core.Id);
        var fB2b = await FacturaAsync(cli, b2b.Id);

        // Automático con los dos: CORE, y el B2B se queda fuera explicando por qué.
        var auto = await RemesarAsync(cli, new { FacturaIds = new[] { fCore.Id, fB2b.Id } });
        auto.NumeroAdeudos.Should().Be(1);
        auto.FicheroXml.Should().Contain("<Cd>CORE</Cd>").And.Contain("MND-CORE").And.NotContain("MND-B2B");
        auto.Omitidas.Should().ContainSingle().Which.Should().Contain("es B2B");

        // Automático solo con mandatos B2B: remesa B2B.
        var soloB2b = await RemesarAsync(cli, new { FacturaIds = new[] { fB2b.Id } });
        soloB2b.FicheroXml.Should().Contain("<Cd>B2B</Cd>").And.Contain("<MndtId>MND-B2B</MndtId>").And.Contain("<BIC>BSABESBBXXX</BIC>");
        (await cli.GetFromJsonAsync<RemesaDetalle>($"/tesoreria/remesas/{soloB2b.RemesaId}"))!.Esquema.Should().Be("B2B");

        // Esquema pedido que no casa y esquema que no existe.
        var f3 = await FacturaAsync(cli, core.Id);
        var pedidaB2b = await cli.PostAsJsonAsync("/tesoreria/remesa", new { FacturaIds = new[] { f3.Id }, Esquema = "B2B" });
        pedidaB2b.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await MotivoAsync(pedidaB2b)).Should().Contain("es CORE");
        (await cli.PostAsJsonAsync("/tesoreria/remesa", new { FacturaIds = new[] { f3.Id }, Esquema = "COR1" })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Sin_firma_caducado_o_de_baja_no_se_domicilia()
    {
        var cli = await EmpresaConCobroAsync(_fabrica);
        var sinFirma = await ClienteAsync(cli, new { Nombre = "Sin Firma", NifFiscal = "B12345674", Iban = Caixa });
        await CrearMandatoAsync(cli, sinFirma.SujetoId!.Value, new { Referencia = "MND-SF" });
        var caducado = await ClienteAsync(cli, new { Nombre = "Caducado", NifFiscal = "12345678Z", Iban = Caixa });
        await CrearMandatoAsync(cli, caducado.SujetoId!.Value, new { Referencia = "MND-OLD", FechaFirma = "2020-01-10" });
        var baja = await ClienteAsync(cli, new { Nombre = "De Baja", Iban = Sabadell, MandatoReferencia = "MND-BAJA", MandatoFecha = "2025-01-10" });
        var mBaja = (await MandatosAsync(cli, baja.SujetoId!.Value)).Single();
        (await cli.PostAsJsonAsync($"/sujetos/mandatos/{mBaja.Id}/baja", new { Motivo = "Revocado" })).StatusCode.Should().Be(HttpStatusCode.OK);

        var facturas = new[] { await FacturaAsync(cli, sinFirma.Id), await FacturaAsync(cli, caducado.Id), await FacturaAsync(cli, baja.Id) };
        var r = await cli.PostAsJsonAsync("/tesoreria/remesa", new { FacturaIds = facturas.Select(f => f.Id).ToArray() });
        r.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var texto = await MotivoAsync(r);
        texto.Should().Contain("pendiente de firma").And.Contain("caducó el 10/01/2023").And.Contain("está de baja (Revocado)");

        var vencimientos = (await cli.GetFromJsonAsync<List<VencimientoResp>>("/tesoreria/remesas/vencimientos"))!;
        vencimientos.Where(v => facturas.Any(f => f.Id == v.DocumentoId)).Should().OnlyContain(v => !v.Domiciliable && v.Motivo != null);
    }

    [Fact]
    public async Task Cambiar_de_referencia_o_de_cuenta_se_comunica_como_modificacion_del_mandato()
    {
        var cli = await EmpresaConCobroAsync(_fabrica);
        var cliente = await ClienteAsync(cli, new { Nombre = "Cambios SL", NifFiscal = "B12345674", Iban = Caixa, MandatoReferencia = "MND-A", MandatoFecha = "2025-01-10" });
        var sujeto = cliente.SujetoId!.Value;
        var mandato = (await MandatosAsync(cli, sujeto)).Single();
        await RemesarAsync(cli, new { FacturaIds = new[] { (await FacturaAsync(cli, cliente.Id)).Id } });

        // 1) Otra referencia: OrgnlMndtId con la anterior.
        (await cli.PutAsJsonAsync($"/sujetos/mandatos/{mandato.Id}", new { Referencia = "MND-B", FechaFirma = "2025-01-10" })).StatusCode.Should().Be(HttpStatusCode.OK);
        var m = await MandatoAsync(cli, mandato.Id);
        m.Modificacion.Should().Be(new ModificacionResp("MND-A", null, false));
        m.SiguienteSecuencia.Should().Be("RCUR");
        var r1 = await RemesarAsync(cli, new { FacturaIds = new[] { (await FacturaAsync(cli, cliente.Id)).Id } });
        r1.FicheroXml.Should().Contain("<MndtId>MND-B</MndtId>").And.Contain("<AmdmntInd>true</AmdmntInd>")
            .And.Contain("<OrgnlMndtId>MND-A</OrgnlMndtId>").And.Contain("<SeqTp>RCUR</SeqTp>");
        (await MandatoAsync(cli, mandato.Id)).Modificacion.Should().BeNull();

        // 2) Otra cuenta del mismo banco (desde la ficha): OrgnlDbtrAcct con el IBAN anterior.
        (await cli.PutAsJsonAsync($"/clientes/{cliente.Id}", new { Nombre = "Cambios SL", Iban = CaixaOtra })).StatusCode.Should().Be(HttpStatusCode.OK);
        m = await MandatoAsync(cli, mandato.Id);
        m.Iban.Should().Be(CaixaOtra);
        m.Modificacion.Should().Be(new ModificacionResp(null, Caixa, false));
        var r2 = await RemesarAsync(cli, new { FacturaIds = new[] { (await FacturaAsync(cli, cliente.Id)).Id } });
        r2.FicheroXml.Should().Contain("<OrgnlDbtrAcct>").And.Contain($"<IBAN>{Caixa}</IBAN>").And.Contain($"<IBAN>{CaixaOtra}</IBAN>")
            .And.Contain("<SeqTp>RCUR</SeqTp>").And.NotContain("SMNDA");

        // 3) Cuenta de otro banco (desde Bancos): SMNDA y vuelve a ir como primero.
        var bancos = (await cli.GetFromJsonAsync<BancosResp>($"/sujetos/{sujeto}/bancos"))!;
        var guardar = await cli.PutAsJsonAsync($"/sujetos/{sujeto}/bancos", new
        {
            Cuentas = bancos.Cuentas.Select(c => (object)new { c.Id, c.Iban }).Append(new { Id = (Guid?)null, Iban = Sabadell }).ToArray(),
        });
        guardar.StatusCode.Should().Be(HttpStatusCode.OK, await guardar.Content.ReadAsStringAsync());
        var sabadell = (await guardar.Content.ReadFromJsonAsync<BancosResp>())!.Cuentas.Single(c => c.Iban == Sabadell);
        (await cli.PutAsJsonAsync($"/sujetos/mandatos/{mandato.Id}", new { Referencia = "MND-B", CuentaId = sabadell.Id, FechaFirma = "2025-01-10" }))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        m = await MandatoAsync(cli, mandato.Id);
        m.Modificacion.Should().Be(new ModificacionResp(null, null, true));
        m.SiguienteSecuencia.Should().Be("FRST");
        var r3 = await RemesarAsync(cli, new { FacturaIds = new[] { (await FacturaAsync(cli, cliente.Id)).Id } });
        r3.FicheroXml.Should().Contain("<Id>SMNDA</Id>").And.Contain("<SeqTp>FRST</SeqTp>").And.Contain($"<IBAN>{Sabadell}</IBAN>").And.NotContain("<OrgnlMndtId>");
    }

    [Fact]
    public async Task Impreso_del_mandato_en_pdf()
    {
        var cli = await EmpresaConCobroAsync(_fabrica);
        var cliente = await ClienteAsync(cli, new { Nombre = "Para Firmar SL", NifFiscal = "B12345674", Iban = Caixa, Calle = "Calle Mayor 1", CodigoPostal = "46001", Poblacion = "Valencia" });
        var core = await CrearMandatoAsync(cli, cliente.SujetoId!.Value, new { });
        var b2b = await CrearMandatoAsync(cli, cliente.SujetoId!.Value, new { Esquema = "B2B" });

        foreach (var m in new[] { core, b2b })
        {
            var r = await cli.GetAsync(new Uri($"/sujetos/mandatos/{m.Id}/pdf", UriKind.Relative));
            r.StatusCode.Should().Be(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());
            r.Content.Headers.ContentType!.MediaType.Should().Be("application/pdf");
            r.Content.Headers.ContentDisposition?.FileName.Should().Contain(m.Referencia);
            var bytes = await r.Content.ReadAsByteArrayAsync();
            bytes.Length.Should().BeGreaterThan(1000);
            System.Text.Encoding.ASCII.GetString(bytes, 0, 4).Should().Be("%PDF");
        }

        (await cli.GetAsync(new Uri($"/sujetos/mandatos/{Guid.NewGuid()}/pdf", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task El_identificador_de_acreedor_se_valida_y_el_cuaderno_19_usa_su_NIF_y_sufijo()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var mal = await cli.PutAsJsonAsync("/empresas/actual/cobro", new { Iban = Caixa, IdentificadorAcreedor = "ES98000B12345678" });
        mal.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await MotivoAsync(mal)).Should().Contain("dígitos de control");

        (await cli.PutAsJsonAsync("/empresas/actual/cobro", new { Iban = Caixa, IdentificadorAcreedor = "es97 001 b12345678" })).StatusCode.Should().Be(HttpStatusCode.OK);
        var cliente = await ClienteAsync(cli, new { Nombre = "C19 SL", NifFiscal = "B12345674", Iban = CaixaOtra });
        var factura = await FacturaAsync(cli, cliente.Id);

        var r = await cli.PostAsJsonAsync("/tesoreria/cuaderno19", new { FacturaIds = new[] { factura.Id } });
        r.StatusCode.Should().Be(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());
        var fichero = (await r.Content.ReadFromJsonAsync<FicheroCsbResp>())!;
        var lineas = fichero.Fichero.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        lineas[0].Should().StartWith("5180B12345678001");
        lineas[1].Should().StartWith("5170B12345678001");
    }
}
