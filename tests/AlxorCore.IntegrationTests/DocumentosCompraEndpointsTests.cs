using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// T7d3a. Documentos que expide la empresa por una compra: el <b>recibo de compensación</b> al agricultor del REAGP y la
/// <b>autofactura</b> al que tiene acuerdo de facturación por el destinatario. Se numeran con la serie de la empresa al
/// registrar el gasto, quedan fijos (número, proveedor y fecha), se imprimen (original y duplicado) y se anota la firma
/// del titular o la conformidad del proveedor.
/// </summary>
public sealed class DocumentosCompraEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public DocumentosCompraEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record FiscalResp(Guid Id, string Regimen, Guid? ProveedorId);
    private sealed record ProveedorResp(Guid Id, string Nombre, string? NifFiscal, string Calle, string Poblacion, string RegimenIva, DateOnly? AutofacturacionDesde);
    private sealed record GastoResp(Guid Id, string Concepto, DateOnly Fecha, decimal BaseImponible, string CodigoIva, decimal PorcentajeIva, decimal CuotaIva,
        decimal RetencionIrpf, decimal Total, string Estado, string? NumeroFacturaProveedor, string? ProveedorNif, string? DocumentoExpedido,
        string? LugarOperacion, DateOnly? FirmadoEn);
    private sealed record PagResp(List<GastoResp> Elementos, int Total);
    private sealed record ProblemaResp(string? Title, string? Codigo);

    private static async Task<T> LeerAsync<T>(HttpResponseMessage r, HttpStatusCode esperado = HttpStatusCode.OK)
    {
        r.StatusCode.Should().Be(esperado, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task<string?> CodigoAsync(HttpResponseMessage r, HttpStatusCode esperado)
    {
        r.StatusCode.Should().Be(esperado, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<ProblemaResp>())!.Codigo;
    }

    /// <summary>Agricultor con domicilio y la ficha de proveedor con la que se le compra (lleva su parte fiscal).</summary>
    private static async Task<Guid> ProveedorAgricultorAsync(HttpClient c, string nombre, string nif, object? fiscal = null)
    {
        var agricultor = await LeerAsync<IdResp>(await c.PostAsJsonAsync("/agricultores", new
        {
            Nombre = nombre, NifFiscal = nif, PorcentajeIrpfDefecto = 2m,
            Calle = "Camí de la Mar, 4", CodigoPostal = "46470", Poblacion = "Catarroja", Provincia = "Valencia",
        }), HttpStatusCode.Created);
        if (fiscal is not null)
        {
            await LeerAsync<FiscalResp>(await c.PutAsJsonAsync($"/agricultores/{agricultor.Id}", fiscal));
        }

        var vinculado = await LeerAsync<FiscalResp>(await c.PostAsync(new Uri($"/agricultores/{agricultor.Id}/proveedor", UriKind.Relative), content: null));
        return vinculado.ProveedorId!.Value;
    }

    private static Task<GastoResp> CompraAsync(HttpClient c, Guid proveedor, string fecha = "2026-03-10", decimal importe = 1200m, string? lugar = null) =>
        CompraAsync(c, new { Concepto = "Naranja navelina", BaseImponible = importe, ProveedorId = proveedor, Fecha = fecha, LugarOperacion = lugar });

    private static async Task<GastoResp> CompraAsync(HttpClient c, object cuerpo) =>
        await LeerAsync<GastoResp>(await c.PostAsJsonAsync("/gastos", cuerpo), HttpStatusCode.Created);

    [Fact]
    public async Task Al_comprar_al_agricultor_del_reagp_se_le_expide_el_recibo_con_la_serie_de_la_empresa()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var prov = await ProveedorAgricultorAsync(c, "Joaquín Pérez Lloret", "33333333P");

        // La ficha de proveedor toma el domicilio del agricultor: figura en el recibo.
        var ficha = await c.GetFromJsonAsync<ProveedorResp>($"/proveedores/{prov}");
        ficha!.Calle.Should().Be("Camí de la Mar, 4");
        ficha.Poblacion.Should().Be("Catarroja");
        ficha.RegimenIva.Should().Be("Agricultura");

        var primero = await CompraAsync(c, prov, lugar: "Almacén de la cooperativa");
        var segundo = await CompraAsync(c, prov, fecha: "2026-03-11", importe: 500m);

        primero.DocumentoExpedido.Should().Be("ReciboCompensacion");
        primero.NumeroFacturaProveedor.Should().Be("RC2026/000001");
        primero.ProveedorNif.Should().Be("33333333P");
        primero.CodigoIva.Should().Be("REAGP12");
        primero.CuotaIva.Should().Be(144m);
        primero.RetencionIrpf.Should().Be(24m);
        primero.Total.Should().Be(1320m);
        primero.LugarOperacion.Should().Be("Almacén de la cooperativa");
        primero.FirmadoEn.Should().BeNull();
        segundo.NumeroFacturaProveedor.Should().Be("RC2026/000002");
        segundo.LugarOperacion.Should().Be("Catarroja", "sin lugar indicado, el de la población del titular");
    }

    [Fact]
    public async Task El_recibo_usa_la_serie_asignada_por_la_empresa()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await c.PostAsJsonAsync("/series/asignaciones", new { TipoDocumento = "ReciboCompensacion", Ambito = "Empresa", Prefijo = "REC" }))
            .StatusCode.Should().Be(HttpStatusCode.Created);
        var prov = await ProveedorAgricultorAsync(c, "Amparo Soler Climent", "44444444A");

        var recibo = await CompraAsync(c, prov);

        recibo.NumeroFacturaProveedor.Should().StartWith("REC2026/");
    }

    [Fact]
    public async Task El_recibo_no_lleva_numero_de_factura_ni_otro_iva_que_la_compensacion_y_necesita_el_nif()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var prov = await ProveedorAgricultorAsync(c, "Vicent Ferrer", "55555555K");

        (await CodigoAsync(await c.PostAsJsonAsync("/gastos", new { Concepto = "Caqui", BaseImponible = 100m, ProveedorId = prov, Fecha = "2026-03-10", NumeroFacturaProveedor = "F-7" }),
            HttpStatusCode.BadRequest)).Should().Be("gasto.numero_documento_expedido");
        (await CodigoAsync(await c.PostAsJsonAsync("/gastos", new { Concepto = "Caqui", BaseImponible = 100m, ProveedorId = prov, Fecha = "2026-03-10", CodigoIva = "IVA21" }),
            HttpStatusCode.BadRequest)).Should().Be("gasto.recibo_sin_compensacion");

        // Una ficha de proveedor del REAGP sin NIF (sin agricultor detrás) no recibe recibo: el NIF figura en él.
        var sinNif = await LeerAsync<IdResp>(await c.PostAsJsonAsync("/proveedores", new
        {
            Nombre = "Pepa Sin Nif", RegimenIva = "Agricultura", CodigoIvaDefecto = "REAGP12", Calle = "Major, 1", CodigoPostal = "46470", Poblacion = "Catarroja",
        }), HttpStatusCode.Created);
        (await CodigoAsync(await c.PostAsJsonAsync("/gastos", new { Concepto = "Caqui", BaseImponible = 100m, ProveedorId = sinNif.Id, Fecha = "2026-03-10" }),
            HttpStatusCode.BadRequest)).Should().Be("gasto.documento_sin_nif");
    }

    [Fact]
    public async Task Con_acuerdo_de_autofacturacion_la_empresa_expide_la_autofactura_desde_su_fecha()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var prov = await ProveedorAgricultorAsync(c, "SAT Horta Sud", "F46123451",
            new { Regimen = "General", CodigoImpuesto = "IVA4", AutofacturacionDesde = "2026-01-01" });
        (await c.GetFromJsonAsync<ProveedorResp>($"/proveedores/{prov}"))!.AutofacturacionDesde.Should().Be(new DateOnly(2026, 1, 1));

        var autofactura = await CompraAsync(c, prov, importe: 2400m);
        var anterior = await CompraAsync(c, new { Concepto = "Tomate", BaseImponible = 100m, ProveedorId = prov, Fecha = "2025-12-20", NumeroFacturaProveedor = "SAT-88" });

        autofactura.DocumentoExpedido.Should().Be("Autofactura");
        autofactura.NumeroFacturaProveedor.Should().Be("AF2026/000001");
        autofactura.CodigoIva.Should().Be("IVA4");
        autofactura.CuotaIva.Should().Be(96m);
        anterior.DocumentoExpedido.Should().BeNull("antes del acuerdo factura el proveedor");
        anterior.NumeroFacturaProveedor.Should().Be("SAT-88");
    }

    [Fact]
    public async Task El_documento_fija_su_numero_su_proveedor_y_su_fecha_pero_se_corrige_el_concepto_y_el_lugar()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var prov = await ProveedorAgricultorAsync(c, "Rosa Martí", "66666666Q");
        var recibo = await CompraAsync(c, prov);

        (await CodigoAsync(await c.PutAsJsonAsync($"/gastos/{recibo.Id}", new { NumeroFacturaProveedor = "X-1" }), HttpStatusCode.Conflict))
            .Should().Be("gasto.numero_documento_expedido");
        (await CodigoAsync(await c.PutAsJsonAsync($"/gastos/{recibo.Id}", new { Fecha = "2026-03-12" }), HttpStatusCode.Conflict))
            .Should().Be("gasto.documento_expedido_fijo");

        var corregido = await LeerAsync<GastoResp>(await c.PutAsJsonAsync($"/gastos/{recibo.Id}", new { Concepto = "Naranja lane late", LugarOperacion = "Puerto de Catarroja" }));

        corregido.Concepto.Should().Be("Naranja lane late");
        corregido.LugarOperacion.Should().Be("Puerto de Catarroja");
        corregido.NumeroFacturaProveedor.Should().Be(recibo.NumeroFacturaProveedor);
    }

    [Fact]
    public async Task Un_gasto_sin_documento_no_pasa_a_un_agricultor_del_reagp_sin_expedirle_el_recibo()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var agricultor = await ProveedorAgricultorAsync(c, "Tomás Llorens", "77777777B");
        var normal = await CompraAsync(c, new { Concepto = "Gasoil", BaseImponible = 80m, ProveedorTexto = "Gasolinera", Fecha = "2026-03-10", NumeroFacturaProveedor = "T-1" });

        (await CodigoAsync(await c.PutAsJsonAsync($"/gastos/{normal.Id}", new { ProveedorId = agricultor }), HttpStatusCode.Conflict))
            .Should().Be("gasto.requiere_documento");
    }

    [Fact]
    public async Task Se_anota_y_se_quita_la_firma_y_se_buscan_los_pendientes()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var agricultor = await ProveedorAgricultorAsync(c, "Joan Bou", "88888888Y");
        var sat = await ProveedorAgricultorAsync(c, "SAT El Palmar", "F46987657",
            new { Regimen = "General", CodigoImpuesto = "IVA4", AutofacturacionDesde = "2026-01-01" });
        var recibo = await CompraAsync(c, agricultor);
        var autofactura = await CompraAsync(c, sat);
        await CompraAsync(c, new { Concepto = "Gasoil", BaseImponible = 80m, ProveedorTexto = "Gasolinera", Fecha = "2026-03-10", NumeroFacturaProveedor = "T-1" });

        (await CodigoAsync(await c.PostAsJsonAsync($"/gastos/{recibo.Id}/firma", new { Fecha = "2026-03-09" }), HttpStatusCode.BadRequest))
            .Should().Be("gasto.firma_anterior");
        var firmado = await LeerAsync<GastoResp>(await c.PostAsJsonAsync($"/gastos/{recibo.Id}/firma", new { Fecha = "2026-03-12" }));
        firmado.FirmadoEn.Should().Be(new DateOnly(2026, 3, 12));

        var documentos = await c.GetFromJsonAsync<PagResp>("/gastos/buscar?documento=Expedido");
        var recibos = await c.GetFromJsonAsync<PagResp>("/gastos/buscar?documento=ReciboCompensacion");
        var pendientes = await c.GetFromJsonAsync<PagResp>("/gastos/buscar?sinFirmar=true");
        documentos!.Elementos.Select(g => g.Id).Should().BeEquivalentTo(new[] { recibo.Id, autofactura.Id });
        recibos!.Elementos.Should().ContainSingle(g => g.Id == recibo.Id);
        pendientes!.Elementos.Should().ContainSingle(g => g.Id == autofactura.Id);

        var quitada = await LeerAsync<GastoResp>(await c.DeleteAsync(new Uri($"/gastos/{recibo.Id}/firma", UriKind.Relative)));
        quitada.FirmadoEn.Should().BeNull();
        (await c.GetFromJsonAsync<PagResp>("/gastos/buscar?sinFirmar=true"))!.Total.Should().Be(2);
    }

    [Fact]
    public async Task Imprime_el_recibo_y_la_autofactura_y_no_un_gasto_sin_documento()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var agricultor = await ProveedorAgricultorAsync(c, "Maria Bellver", "99999999R");
        var recibo = await CompraAsync(c, agricultor);
        var normal = await CompraAsync(c, new { Concepto = "Gasoil", BaseImponible = 80m, ProveedorTexto = "Gasolinera", Fecha = "2026-03-10", NumeroFacturaProveedor = "T-1" });

        var pdf = await c.GetAsync(new Uri($"/gastos/{recibo.Id}/pdf", UriKind.Relative));

        pdf.StatusCode.Should().Be(HttpStatusCode.OK);
        pdf.Content.Headers.ContentType!.MediaType.Should().Be("application/pdf");
        pdf.Content.Headers.ContentDisposition!.FileName.Should().Contain("recibo-compensacion-RC2026-000001.pdf");
        var bytes = await pdf.Content.ReadAsByteArrayAsync();
        System.Text.Encoding.ASCII.GetString(bytes, 0, 4).Should().Be("%PDF");

        (await CodigoAsync(await c.GetAsync(new Uri($"/gastos/{normal.Id}/pdf", UriKind.Relative)), HttpStatusCode.Conflict)).Should().Be("gasto.sin_documento");
        (await CodigoAsync(await c.PostAsJsonAsync($"/gastos/{normal.Id}/firma", new { }), HttpStatusCode.Conflict)).Should().Be("gasto.sin_documento");
    }

    [Fact]
    public async Task Otra_empresa_no_imprime_ni_firma_el_recibo()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (otra, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var prov = await ProveedorAgricultorAsync(c, "Pau Gil", "12345678Z");
        var recibo = await CompraAsync(c, prov);

        (await otra.GetAsync(new Uri($"/gastos/{recibo.Id}/pdf", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await otra.PostAsJsonAsync($"/gastos/{recibo.Id}/firma", new { })).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await otra.DeleteAsync(new Uri($"/gastos/{recibo.Id}/firma", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
