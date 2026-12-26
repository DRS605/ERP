using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Recepcion.Aplicacion;
using FluentAssertions;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;
using static System.FormattableString;

namespace AlxorCore.IntegrationTests;

/// <summary>El buzón de facturas: del documento recibido a la factura de compra registrada, con sus albaranes, sus diferencias y sus ficheros.</summary>
public sealed class BuzonFacturasEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public BuzonFacturasEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdDto(Guid Id);
    private sealed record ProblemaDto(string Title, string? Codigo);
    private sealed record EmpresaDto(Guid Id, string Nif);
    private sealed record ProductoDto(Guid Id, string Referencia);
    private sealed record ArchivoDto(Guid Id, string Nombre, string Tipo, int Tamano);
    private sealed record RecibidaDto(Guid Id, string Estado, Guid? ProveedorId, string? ProveedorTexto, string? NumeroFactura, DateOnly? FechaFactura, decimal? BaseImponible, decimal? Total, string? Formato, string? NumeroRegistro,
        Guid? GastoId, string? ResueltaPor, string? MotivoRechazo, List<ArchivoDto> Archivos);
    private sealed record ListaDto(List<RecibidaDto> Facturas, bool HayMas, int Pendientes);
    private sealed record LineaAlbaranDto(Guid Id, string Descripcion, decimal Cantidad, decimal PrecioUnitario);
    private sealed record AlbaranDto(Guid Id, string NumeroCompleto, string Estado, List<LineaAlbaranDto> Lineas);
    private sealed record LineaDto(Guid? ProductoId, string Descripcion, decimal Cantidad, string? Unidad, decimal PrecioUnitario, decimal Descuento, decimal Importe, string? CodigoIva, Guid? LineaAlbaranId, Guid? LineaPedidoId, bool Suplido);
    private sealed record LineasDto(Guid? ProveedorId, string Divisa, List<LineaDto> Lineas);
    private sealed record CasadoDto(string Tipo, Guid Id, string NumeroCompleto, decimal Importe, bool Citado);
    private sealed record DiferenciaDto(string Descripcion, string Documento, decimal CantidadDocumento, decimal CantidadFactura, decimal PrecioDocumento, decimal PrecioFactura);
    private sealed record AltaDto(string Nombre, string? NifFiscal, string? NifIva, string? CodigoPostal, string? Poblacion, string Pais, string? Email, string RegimenIva, string? Iban = null);
    private sealed record CuotaDto(string CodigoIva, decimal Cuota);
    private sealed record RegistradaDto(Guid Id, string NumeroCompleto);
    private sealed record RectificadaDto(Guid? Id, string? Numero);
    private sealed record RectificacionDto(bool PorSustitucion, List<RectificadaDto> Facturas);
    private sealed record PropuestaDto(RecibidaDto Recibida, Guid? ProveedorId, string? ProveedorNombre, AltaDto? Proveedor, string? Numero, DateOnly? Fecha, decimal? Total, decimal? PorcentajeIrpf, List<CuotaDto> Cuotas, LineasDto Lineas,
        List<CasadoDto> Documentos, List<DiferenciaDto> Diferencias, RectificacionDto? Rectificacion, RegistradaDto? Registrada, List<string> Avisos);
    private sealed record GastoDto(Guid Id, string NumeroCompleto, string Estado, decimal BaseImponible, decimal Total);
    private sealed record AdjuntoDto(string Nombre, string Tipo);
    private sealed record FichaGastoDto(List<AdjuntoDto> Adjuntos);
    private sealed record BuzonDto(string Servidor, string Usuario, bool ConClave, string? UltimoError, DateTimeOffset? RevisadoEn);
    private sealed record ConBuzonDto(BuzonDto? Buzon);
    private sealed record RevisionDto(int Correos, int Altas, int Repetidas, List<string> NoAdmitidos);

    private static async Task<T> LeerAsync<T>(HttpResponseMessage r)
    {
        r.IsSuccessStatusCode.Should().BeTrue("{0}", await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task<string> ProblemaAsync(HttpResponseMessage r, HttpStatusCode estado, string codigo)
    {
        r.StatusCode.Should().Be(estado, "{0}", await r.Content.ReadAsStringAsync());
        var p = (await r.Content.ReadFromJsonAsync<ProblemaDto>())!;
        p.Codigo.Should().Be(codigo, "{0}", p.Title);
        return p.Title;
    }

    private static async Task<Guid> CrearAsync(HttpClient c, string ruta, object datos) => (await LeerAsync<IdDto>(await c.PostAsJsonAsync(ruta, datos))).Id;

    private static async Task<ProductoDto> ArticuloAsync(HttpClient c, string nombre) =>
        await LeerAsync<ProductoDto>(await c.PostAsJsonAsync("/productos", new { Nombre = nombre, Tipo = "Bien", ControlarStock = true, PrecioCompra = 1m, CodigoIva = "IVA21" }));

    private static async Task<AlbaranDto> AlbaranAsync(HttpClient c, Guid proveedor, string referencia, params (Guid Articulo, decimal Cantidad, decimal Precio)[] lineas) => await LeerAsync<AlbaranDto>(await c.PostAsJsonAsync("/compras/albaranes",
        new { ProveedorId = proveedor, Referencia = referencia, Lineas = lineas.Select(l => new { ProductoId = l.Articulo, l.Cantidad, PrecioUnitario = l.Precio }) }));

    private static Task<HttpResponseMessage> EnviarAsync(HttpClient c, string nombre, byte[] contenido) => c.PostAsJsonAsync("/recepcion/facturas", new { NombreArchivo = nombre, ContenidoBase64 = Convert.ToBase64String(contenido) });

    private static async Task<RecibidaDto> RecibirAsync(HttpClient c, string nombre, byte[] contenido) => await LeerAsync<RecibidaDto>(await EnviarAsync(c, nombre, contenido));

    private static async Task<PropuestaDto> ProponerAsync(HttpClient c, Guid id, Guid? proveedor = null) => await LeerAsync<PropuestaDto>(await c.GetAsync($"/recepcion/facturas/{id}/propuesta{(proveedor is null ? "" : $"?proveedorId={proveedor}")}"));

    /// <summary>La factura tal como se propone.</summary>
    private static object Como(PropuestaDto p) => new
    {
        p.ProveedorId, NumeroFacturaProveedor = p.Numero, FechaFactura = p.Fecha, p.PorcentajeIrpf, TotalFactura = p.Total, p.Cuotas, Concepto = "Compra",
        Lineas = p.Lineas.Lineas.Select(l => new { l.ProductoId, l.Descripcion, l.Cantidad, l.Unidad, l.PrecioUnitario, l.Descuento, l.CodigoIva, l.LineaAlbaranId, l.LineaPedidoId, l.Suplido }),
    };

    private sealed record LineaUbl(string Nombre, decimal Cantidad, decimal Precio, string? Codigo = null, string? Suyo = null, decimal Iva = 21m)
    {
        public decimal Importe => Math.Round(Cantidad * Precio, 2, MidpointRounding.AwayFromZero);
    }

    private static byte[] Ubl(string numero, string nif, LineaUbl[] lineas, string? albaran = null, string? para = null, string nombre = "Plásticos del Sur SL", string? iban = null, decimal cuotaDeMas = 0m, string? rectifica = null)
    {
        var hoy = Ayudas.Hoy.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var tipos = lineas.GroupBy(l => l.Iva).Select(g => (Tipo: g.Key, Base: g.Sum(l => l.Importe), Cuota: Math.Round(g.Sum(l => l.Importe) * g.Key / 100m, 2, MidpointRounding.AwayFromZero) + cuotaDeMas)).ToList();
        var (b, c) = (tipos.Sum(t => t.Base), tipos.Sum(t => t.Cuota));
        var (doc, linea, cantidad) = rectifica is null ? ("Invoice", "InvoiceLine", "InvoicedQuantity") : ("CreditNote", "CreditNoteLine", "CreditedQuantity");
        var xml = new StringBuilder(Invariant($"<{doc}><ID>{numero}</ID><IssueDate>{hoy}</IssueDate><DocumentCurrencyCode>EUR</DocumentCurrencyCode>"));
        xml.Append(albaran is null ? string.Empty : $"<DespatchDocumentReference><ID>{albaran}</ID></DespatchDocumentReference>");
        xml.Append(rectifica is null ? string.Empty : $"<BillingReference><InvoiceDocumentReference><ID>{rectifica}</ID></InvoiceDocumentReference></BillingReference>");
        xml.Append($"<AccountingSupplierParty><Party><PostalAddress><StreetName>Calle Mayor 3</StreetName><CityName>Almería</CityName><PostalZone>04001</PostalZone><Country><IdentificationCode>ES</IdentificationCode></Country></PostalAddress>");
        xml.Append($"<PartyTaxScheme><CompanyID>ES{nif}</CompanyID></PartyTaxScheme><PartyLegalEntity><RegistrationName>{nombre}</RegistrationName></PartyLegalEntity><Contact><ElectronicMail>facturas@plasticos.es</ElectronicMail></Contact></Party></AccountingSupplierParty>");
        xml.Append(para is null ? string.Empty : $"<AccountingCustomerParty><Party><PartyTaxScheme><CompanyID>ES{para}</CompanyID></PartyTaxScheme></Party></AccountingCustomerParty>");
        xml.Append(iban is null ? string.Empty : $"<PaymentMeans><PayeeFinancialAccount><ID>{iban}</ID></PayeeFinancialAccount></PaymentMeans><DueDate>{hoy}</DueDate>");
        xml.Append("<TaxTotal>").AppendJoin(string.Empty, tipos.Select(t => Invariant($"<TaxSubtotal><TaxableAmount>{t.Base}</TaxableAmount><TaxAmount>{t.Cuota}</TaxAmount><TaxCategory><Percent>{t.Tipo}</Percent></TaxCategory></TaxSubtotal>"))).Append("</TaxTotal>");
        xml.Append(Invariant($"<LegalMonetaryTotal><TaxExclusiveAmount>{b}</TaxExclusiveAmount><TaxInclusiveAmount>{b + c}</TaxInclusiveAmount><PayableAmount>{b + c}</PayableAmount></LegalMonetaryTotal>"));
        foreach (var l in lineas)
        {
            xml.Append(Invariant($"<{linea}><{cantidad} unitCode=\"C62\">{l.Cantidad}</{cantidad}><LineExtensionAmount>{l.Importe}</LineExtensionAmount><Item><Name>{l.Nombre}</Name>"));
            xml.Append(l.Codigo is null ? string.Empty : $"<SellersItemIdentification><ID>{l.Codigo}</ID></SellersItemIdentification>").Append(l.Suyo is null ? string.Empty : $"<BuyersItemIdentification><ID>{l.Suyo}</ID></BuyersItemIdentification>");
            xml.Append(Invariant($"<ClassifiedTaxCategory><Percent>{l.Iva}</Percent></ClassifiedTaxCategory></Item><Price><PriceAmount>{l.Precio}</PriceAmount></Price></{linea}>"));
        }

        return Encoding.UTF8.GetBytes(xml.Append($"</{doc}>").ToString());
    }

    [Fact]
    public async Task Una_factura_electronica_que_cita_su_albaran_se_registra_con_el_y_queda_adjunta()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var nif = Ayudas.GenerarNif();
        var proveedor = await CrearAsync(c, "/proveedores", new { Nombre = "Plásticos del Sur SL", NifFiscal = nif });
        var film = await ArticuloAsync(c, "Film 500");
        var albaran = await AlbaranAsync(c, proveedor, "ALB-77", (film.Id, 100m, 1.20m));
        await AlbaranAsync(c, proveedor, "ALB-78", (film.Id, 50m, 1.20m));

        var recibida = await RecibirAsync(c, "f118.xml", Ubl("F-118", nif, [new LineaUbl("Film", 100m, 1.20m, Suyo: film.Referencia)], "ALB-77"));
        (recibida.ProveedorId, recibida.NumeroFactura, recibida.BaseImponible, recibida.Total, recibida.Formato).Should().Be((proveedor, "F-118", 120m, 145.20m, "Ubl"));

        var p = await ProponerAsync(c, recibida.Id);
        p.Documentos.Should().ContainSingle().Which.Should().Be(new CasadoDto("AlbaranCompra", albaran.Id, albaran.NumeroCompleto, 120m, true));
        p.Lineas.Lineas.Should().ContainSingle(l => l.LineaAlbaranId == albaran.Lineas[0].Id && l.Cantidad == 100m);
        (p.Diferencias.Count, p.Avisos.Count, p.Cuotas.Count).Should().Be((0, 0, 0), "{0}", string.Join(" / ", p.Avisos));

        var gasto = await LeerAsync<GastoDto>(await c.PostAsJsonAsync($"/recepcion/facturas/{recibida.Id}/registrar", Como(p)));
        gasto.Total.Should().Be(145.20m);

        var registrada = (await c.GetFromJsonAsync<RecibidaDto>($"/recepcion/facturas/{recibida.Id}"))!;
        (registrada.Estado, registrada.GastoId, registrada.NumeroRegistro, registrada.ResueltaPor).Should().Be(("Contabilizada", gasto.Id, gasto.NumeroCompleto, "Ana"));
        (await c.GetFromJsonAsync<FichaGastoDto>($"/compras/facturas/{gasto.Id}"))!.Adjuntos.Should().Equal(new AdjuntoDto("f118.xml", "application/xml"));
        (await c.GetFromJsonAsync<AlbaranDto>($"/compras/albaranes/{albaran.Id}"))!.Estado.Should().Be("Facturado");

        await ProblemaAsync(await c.PostAsJsonAsync($"/recepcion/facturas/{recibida.Id}/registrar", Como(p)), HttpStatusCode.Conflict, "recepcion.ya_contabilizada");
        await ProblemaAsync(await c.GetAsync($"/recepcion/facturas/{recibida.Id}/propuesta"), HttpStatusCode.Conflict, "recepcion.ya_contabilizada");
        (await ProblemaAsync(await EnviarAsync(c, "otra-vez.xml", Ubl("F-118", nif, [new LineaUbl("Film", 100m, 1.20m, Suyo: film.Referencia)], "ALB-77")), HttpStatusCode.Conflict, "recepcion.repetida")).Should().Contain(gasto.NumeroCompleto);

        // Al anular la factura de compra, el documento vuelve a estar pendiente.
        (await c.PostAsJsonAsync($"/compras/facturas/{gasto.Id}/anular", new { Motivo = "Error de proveedor" })).IsSuccessStatusCode.Should().BeTrue();
        (await c.GetFromJsonAsync<ListaDto>("/recepcion/facturas/lista?situacion=Pendiente"))!.Facturas.Should().ContainSingle(f => f.Id == recibida.Id && f.NumeroRegistro == null);
    }

    [Fact]
    public async Task Lo_que_no_se_factura_como_se_recibio_se_propone_con_las_cantidades_de_la_factura_y_se_dice()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var nif = Ayudas.GenerarNif();
        var proveedor = await CrearAsync(c, "/proveedores", new { Nombre = "Plásticos del Sur SL", NifFiscal = nif });
        var (film, tubo, abono) = (await ArticuloAsync(c, "Film 500"), await ArticuloAsync(c, "Tubo 32"), await ArticuloAsync(c, "Abono"));
        var albaran = await AlbaranAsync(c, proveedor, "A-9", (film.Id, 100m, 1.20m), (tubo.Id, 10m, 5m), (abono.Id, 4m, 30m));

        // Factura 90 de film, más caro, 12 tubos y los portes; el abono no lo factura.
        var recibida = await RecibirAsync(c, "f.xml", Ubl("F-9", nif, [new LineaUbl("Film", 90m, 1.30m, Suyo: film.Referencia), new LineaUbl("Tubo", 12m, 5m, Suyo: tubo.Referencia)], "A-9"));
        var p = await ProponerAsync(c, recibida.Id);

        p.Lineas.Lineas.Select(l => (l.ProductoId, l.Cantidad, l.PrecioUnitario, l.Importe, DeAlbaran: l.LineaAlbaranId is not null)).Should().Equal(
            (film.Id, 90m, 1.30m, 117m, true), (tubo.Id, 10m, 5m, 50m, true), (tubo.Id, 2m, 5m, 10m, false));
        p.Diferencias.Select(d => (d.Descripcion, d.CantidadDocumento, d.CantidadFactura, d.PrecioDocumento, d.PrecioFactura)).Should().BeEquivalentTo(
            [("Film 500", 100m, 90m, 1.20m, 1.30m), ("Tubo 32", 10m, 12m, 5m, 5m), ("Abono", 4m, 0m, 30m, 0m)]);
        p.Diferencias.Should().OnlyContain(d => d.Documento == albaran.NumeroCompleto);
        p.Avisos.Should().Equal("3 líneas no se facturan como se recibieron.");

        var gasto = await LeerAsync<GastoDto>(await c.PostAsJsonAsync($"/recepcion/facturas/{recibida.Id}/registrar", Como(p)));
        gasto.BaseImponible.Should().Be(177m);
        (await c.GetFromJsonAsync<AlbaranDto>($"/compras/albaranes/{albaran.Id}"))!.Estado.Should().NotBe("Facturado", "el abono y diez de film siguen pendientes");
    }

    [Fact]
    public async Task Una_linea_de_la_factura_reune_varias_del_albaran_y_un_articulo_sin_codigo_se_reconoce_por_su_nombre()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var nif = Ayudas.GenerarNif();
        var proveedor = await CrearAsync(c, "/proveedores", new { Nombre = "Plásticos del Sur SL", NifFiscal = nif });
        var (film, tubo) = (await ArticuloAsync(c, "Film 500"), await ArticuloAsync(c, "Tubo de riego 32"));
        await AlbaranAsync(c, proveedor, "A-10", (film.Id, 5m, 20m), (tubo.Id, 10m, 5m), (film.Id, 4m, 24m));

        var p = await ProponerAsync(c, (await RecibirAsync(c, "f.xml", Ubl("F-10", nif, [new LineaUbl("Film negro", 10m, 24m, Suyo: film.Referencia), new LineaUbl("TUBO DE RIEGO 32", 10m, 5m)], "A-10"))).Id);

        // Los 10 de film son los 5 y los 4 recibidos, y uno que no ha llegado.
        p.Lineas.Lineas.Select(l => (l.ProductoId, l.Cantidad, l.PrecioUnitario, DeAlbaran: l.LineaAlbaranId is not null)).Should().Equal((film.Id, 5m, 24m, true), (tubo.Id, 10m, 5m, true), (film.Id, 4m, 24m, true), (film.Id, 1m, 24m, false));
        p.Diferencias.Select(d => (d.Descripcion, d.CantidadDocumento, d.CantidadFactura, d.PrecioDocumento, d.PrecioFactura)).Should().Equal(("Film 500", 5m, 5m, 20m, 24m), ("Film 500", 4m, 5m, 24m, 24m));
        p.Avisos.Should().Equal("2 líneas no se facturan como se recibieron.");
    }

    [Fact]
    public async Task Sin_citar_nada_se_busca_por_importe_y_si_hay_varios_no_se_elige()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var nif = Ayudas.GenerarNif();
        var proveedor = await CrearAsync(c, "/proveedores", new { Nombre = "Plásticos del Sur SL", NifFiscal = nif });
        var film = await ArticuloAsync(c, "Film 500");
        var uno = await AlbaranAsync(c, proveedor, "A-1", (film.Id, 100m, 1m));
        var dos = await AlbaranAsync(c, proveedor, "A-2", (film.Id, 40m, 1m));
        await AlbaranAsync(c, proveedor, "A-3", (film.Id, 33m, 1m));

        var suman = await ProponerAsync(c, (await RecibirAsync(c, "f1.xml", Ubl("F-1", nif, [new LineaUbl("Material", 1m, 140m)]))).Id);
        suman.Documentos.Select(d => (d.Id, d.Citado)).Should().BeEquivalentTo([(uno.Id, false), (dos.Id, false)]);
        suman.Lineas.Lineas.Sum(l => l.Importe).Should().Be(140m);

        await AlbaranAsync(c, proveedor, "A-4", (film.Id, 40m, 1m));
        var varios = await ProponerAsync(c, (await RecibirAsync(c, "f2.xml", Ubl("F-2", nif, [new LineaUbl("Material", 1m, 40m)]))).Id);
        varios.Documentos.Should().BeEmpty();
        varios.Avisos.Should().ContainSingle(a => a.Contains("varios documentos pendientes"));
        varios.Lineas.Lineas.Should().ContainSingle(l => l.Descripcion == "Material" && l.CodigoIva == "IVA21" && l.LineaAlbaranId == null);
    }

    [Fact]
    public async Task Un_proveedor_sin_ficha_se_da_de_alta_con_los_datos_del_documento()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var nif = Ayudas.GenerarNif();
        var recibida = await RecibirAsync(c, "f.xml", Ubl("F-1", nif, [new LineaUbl("Papel", 2m, 10m), new LineaUbl("Libro", 1m, 20m, Iva: 4m)], iban: "ES91 2100 0418 4502 0005 1332", cuotaDeMas: 0.01m));

        var p = await ProponerAsync(c, recibida.Id);
        p.ProveedorId.Should().BeNull();
        p.Proveedor.Should().Be(new AltaDto("Plásticos del Sur SL", nif, null, "04001", "Almería", "ES", "facturas@plasticos.es", "General", "ES9121000418450200051332"));
        p.Lineas.Lineas.Select(l => (l.Descripcion, l.Importe, l.CodigoIva)).Should().Equal(("Papel", 20m, "IVA21"), ("Libro", 20m, "IVA4"));
        p.Cuotas.Should().Equal(new CuotaDto("IVA21", 4.21m), new CuotaDto("IVA4", 0.81m));

        var proveedor = await CrearAsync(c, "/proveedores", p.Proveedor!);
        var con = await ProponerAsync(c, recibida.Id, proveedor);
        (con.ProveedorId, con.Proveedor).Should().Be((proveedor, null));
        (await LeerAsync<GastoDto>(await c.PostAsJsonAsync($"/recepcion/facturas/{recibida.Id}/registrar", Como(con)))).Total.Should().Be(45.02m);

        // La siguiente ya lo reconoce.
        (await RecibirAsync(c, "f2.xml", Ubl("F-2", nif, [new LineaUbl("Papel", 1m, 10m)]))).ProveedorId.Should().Be(proveedor);
    }

    [Fact]
    public async Task Avisa_del_destinatario_de_la_cuenta_de_pago_y_de_la_que_ya_esta_registrada()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var nif = Ayudas.GenerarNif();
        var proveedor = await CrearAsync(c, "/proveedores", new { Nombre = "Plásticos del Sur SL", NifFiscal = nif, Iban = "ES9121000418450200051332" });
        var gasto = await LeerAsync<GastoDto>(await c.PostAsJsonAsync("/compras/facturas", new
        {
            ProveedorId = proveedor, NumeroFacturaProveedor = "F-1", FechaFactura = Ayudas.Hoy, Concepto = "Compra", Lineas = new[] { new { Descripcion = "Papel", Cantidad = 1m, PrecioUnitario = 10m, CodigoIva = "IVA21" } },
        }));

        var recibida = await RecibirAsync(c, "f.xml", Ubl("F-1", nif, [new LineaUbl("Papel", 1m, 10m)], para: "B98765431", iban: "ES7620770024003102575766"));
        var p = await ProponerAsync(c, recibida.Id);

        p.Registrada!.NumeroCompleto.Should().Be(gasto.NumeroCompleto);
        p.Avisos.Should().HaveCount(3);
        p.Avisos.Should().Contain(a => a.Contains("ESB98765431")).And.Contain(a => a.Contains("ES76 2077 0024 0031 0257 5766")).And.Contain(a => a.Contains(gasto.NumeroCompleto));

        // Es la misma: se vincula en vez de registrarla otra vez.
        await ProblemaAsync(await c.PostAsJsonAsync($"/recepcion/facturas/{recibida.Id}/registrar", Como(p)), HttpStatusCode.Conflict, "gasto.factura_duplicada");
        await ProblemaAsync(await c.PostAsJsonAsync($"/recepcion/facturas/{recibida.Id}/vincular", new { GastoId = Guid.NewGuid() }), HttpStatusCode.NotFound, "gasto.no_encontrado");
        (await LeerAsync<GastoDto>(await c.PostAsJsonAsync($"/recepcion/facturas/{recibida.Id}/vincular", new { GastoId = gasto.Id }))).Id.Should().Be(gasto.Id);
        (await c.GetFromJsonAsync<FichaGastoDto>($"/compras/facturas/{gasto.Id}"))!.Adjuntos.Should().ContainSingle(a => a.Nombre == "f.xml");
        (await c.GetFromJsonAsync<RecibidaDto>($"/recepcion/facturas/{recibida.Id}"))!.NumeroRegistro.Should().Be(gasto.NumeroCompleto);
    }

    [Fact]
    public async Task Un_abono_propone_la_factura_que_rectifica()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var nif = Ayudas.GenerarNif();
        await CrearAsync(c, "/proveedores", new { Nombre = "Plásticos del Sur SL", NifFiscal = nif });
        var original = await RecibirAsync(c, "f.xml", Ubl("F-1", nif, [new LineaUbl("Papel", 10m, 10m)]));
        var gasto = await LeerAsync<GastoDto>(await c.PostAsJsonAsync($"/recepcion/facturas/{original.Id}/registrar", Como(await ProponerAsync(c, original.Id))));

        var abono = await RecibirAsync(c, "ab.xml", Ubl("AB-1", nif, [new LineaUbl("Papel", 2m, 10m)], rectifica: "F-1"));
        abono.Total.Should().Be(-24.20m);
        var p = await ProponerAsync(c, abono.Id);
        p.Rectificacion!.Facturas.Should().Equal(new RectificadaDto(gasto.Id, "F-1"));
        p.Lineas.Lineas.Should().ContainSingle(l => l.Cantidad == -2m && l.Importe == -20m);
        p.Documentos.Should().BeEmpty();
    }

    [Fact]
    public async Task La_factura_de_otra_empresa_del_programa_se_lee_de_su_PDF_y_de_su_Facturae()
    {
        var (vende, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (compra, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (suya, nuestra) = ((await vende.GetFromJsonAsync<EmpresaDto>("/empresas/actual"))!, (await compra.GetFromJsonAsync<EmpresaDto>("/empresas/actual"))!);
        var cliente = await CrearAsync(vende, "/clientes", new { Nombre = "La compradora SL", NifFiscal = nuestra.Nif, Calle = "Calle 1", CodigoPostal = "04001", Poblacion = "Almería", Provincia = "Almería" });
        var factura = await LeerAsync<JsonElement>(await vende.PostAsJsonAsync("/facturas", new
        {
            ClienteId = cliente,
            Lineas = new[] { new { Descripcion = "Film 500", Cantidad = 100m, PrecioUnitario = 12.34m, CodigoIva = "IVA21" }, new { Descripcion = "Libro de campo", Cantidad = 2m, PrecioUnitario = 15m, CodigoIva = "IVA4" } },
        }));
        var (id, numero) = (factura.GetProperty("id").GetGuid(), factura.GetProperty("numeroCompleto").GetString());
        var proveedor = await CrearAsync(compra, "/proveedores", new { Nombre = "La vendedora SL", NifFiscal = suya.Nif });

        var pdf = await RecibirAsync(compra, "factura.pdf", await vende.GetByteArrayAsync($"/facturas/{id}/pdf"));
        (pdf.Formato, pdf.NumeroFactura, pdf.FechaFactura, pdf.ProveedorId, pdf.BaseImponible, pdf.Total).Should().Be(("Pdf", numero, Ayudas.Hoy, proveedor, 1264m, 1524.34m));
        var p = await ProponerAsync(compra, pdf.Id);
        p.Lineas.Lineas.Select(l => (l.Importe, l.CodigoIva)).Should().Equal((1234m, "IVA21"), (30m, "IVA4"));
        p.Avisos.Should().BeEmpty();

        var xml = await RecibirAsync(compra, "factura.xml", await vende.GetByteArrayAsync($"/facturas/{id}/facturae.xml"));
        (xml.Formato, xml.NumeroFactura, xml.ProveedorId, xml.BaseImponible, xml.Total).Should().Be(("Facturae", numero, proveedor, 1264m, 1524.34m));
        (await ProponerAsync(compra, xml.Id)).Lineas.Lineas.Select(l => (l.Descripcion, l.Cantidad, l.PrecioUnitario, l.Importe, l.CodigoIva)).Should().Equal(
            ("Film 500", 100m, 12.34m, 1234m, "IVA21"), ("Libro de campo", 2m, 15m, 30m, "IVA4"));

        // Busca también dentro del documento.
        (await compra.GetFromJsonAsync<ListaDto>("/recepcion/facturas/lista?texto=libro de campo"))!.Facturas.Should().Contain(f => f.Id == pdf.Id);
    }

    [Fact]
    public async Task Rechazar_y_recuperar()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var recibida = await RecibirAsync(c, "f.xml", Ubl("F-1", Ayudas.GenerarNif(), [new LineaUbl("Papel", 1m, 10m)]));

        (await LeerAsync<RecibidaDto>(await c.PostAsJsonAsync($"/recepcion/facturas/{recibida.Id}/rechazar", new { Motivo = "No es nuestra" }))).Estado.Should().Be("Rechazada");
        await ProblemaAsync(await c.GetAsync($"/recepcion/facturas/{recibida.Id}/propuesta"), HttpStatusCode.Conflict, "recepcion.rechazada");
        var lista = (await c.GetFromJsonAsync<ListaDto>("/recepcion/facturas/lista?situacion=Rechazada"))!;
        (lista.Pendientes, lista.Facturas.Single().MotivoRechazo, lista.Facturas.Single().ResueltaPor).Should().Be((0, "No es nuestra", "Ana"));

        (await LeerAsync<RecibidaDto>(await c.PostAsync($"/recepcion/facturas/{recibida.Id}/recuperar", null))).Estado.Should().Be("Recibida");
        (await ProponerAsync(c, recibida.Id)).Numero.Should().Be("F-1");
    }

    [Fact]
    public async Task Otra_empresa_no_ve_ni_registra_los_documentos()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (otra, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var recibida = await RecibirAsync(c, "f.xml", Ubl("F-1", Ayudas.GenerarNif(), [new LineaUbl("Papel", 1m, 10m)]));

        foreach (var ruta in new[] { "", "/documento", "/propuesta" })
        {
            (await otra.GetAsync($"/recepcion/facturas/{recibida.Id}{ruta}")).StatusCode.Should().Be(HttpStatusCode.NotFound, ruta);
        }

        (await otra.PostAsJsonAsync($"/recepcion/facturas/{recibida.Id}/registrar", new { Concepto = "X", Lineas = new[] { new { Descripcion = "X", Cantidad = 1m, PrecioUnitario = 1m } } })).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    /// <summary>Un servidor de correo con los correos que se le ponen.</summary>
    private sealed class CorreoDePrueba : ILectorCorreo
    {
        public List<CorreoEntrante> Correos { get; } = [];

        public string? Clave { get; private set; }

        public Task<Resultado<int>> ProbarAsync(ConexionBuzon conexion, CancellationToken ct = default) =>
            Task.FromResult(conexion.Clave == "mal" ? Resultado.Fallo<int>(Error.Validacion("buzon.credenciales", "El usuario o la contraseña no son correctos.")) : Resultado.Ok(Correos.Count));

        public async Task<Resultado<LecturaBuzon>> LeerAsync(ConexionBuzon conexion, long? validez, long? ultimo, Func<CorreoEntrante, CancellationToken, Task> tratar, CancellationToken ct = default)
        {
            Clave = conexion.Clave;
            foreach (var correo in Correos.Where(x => validez is null || x.Correo > ultimo).ToList())
            {
                await tratar(correo, ct);
            }

            return Resultado.Ok(new LecturaBuzon(1, Correos.Count));
        }
    }

    [Fact]
    public async Task El_buzon_de_la_empresa_se_configura_y_se_revisa_sin_devolver_su_contrasena()
    {
        var correo = new CorreoDePrueba();
        using var fabrica = _fabrica.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddScoped<ILectorCorreo>(_ => correo)));
        var (c, empresaId) = await Ayudas.ConEmpresaAsync(fabrica);
        (await c.GetFromJsonAsync<ConBuzonDto>("/recepcion/buzon"))!.Buzon.Should().BeNull();
        await ProblemaAsync(await c.PostAsync("/recepcion/buzon/procesar", null), HttpStatusCode.Conflict, "buzon.sin_configurar");

        object Datos(string? clave) => new { Servidor = "imap.correo.es", Puerto = 993, Seguridad = "Ssl", Usuario = "facturas@empresa.es", Clave = clave, IntervaloMinutos = 15, Activo = true };
        await ProblemaAsync(await c.PostAsJsonAsync("/recepcion/buzon/probar", Datos("mal")), HttpStatusCode.BadRequest, "buzon.credenciales");
        var guardado = await c.PutAsJsonAsync("/recepcion/buzon", Datos("secreta"));
        (await guardado.Content.ReadAsStringAsync()).Should().NotContain("secreta");
        (await LeerAsync<BuzonDto>(guardado)).Should().Be(new BuzonDto("imap.correo.es", "facturas@empresa.es", true, null, null));
        await using (var bd = new NpgsqlConnection(FabricaApiPruebas.Conexion))
        {
            await bd.OpenAsync();
            await using var leer = new NpgsqlCommand($"SELECT set_config('app.lectura_global', 'on', false); SELECT position('secreta'::bytea in clave_cifrada) FROM recepcion.buzon_correo WHERE empresa_id = '{empresaId}'", bd);
            await using var filas = await leer.ExecuteReaderAsync();
            (await filas.NextResultAsync() && await filas.ReadAsync()).Should().BeTrue();
            filas.GetInt32(0).Should().Be(0);
        }

        var nif = Ayudas.GenerarNif();
        await CrearAsync(c, "/proveedores", new { Nombre = "Plásticos del Sur SL", NifFiscal = nif });
        correo.Correos.Add(new CorreoEntrante("admin@plasticos.es", "Factura", DateTimeOffset.UtcNow, [new FicheroEntrante("f.xml", Ubl("F-1", nif, [new LineaUbl("Papel", 1m, 10m)])), new FicheroEntrante("leeme.txt", "hola"u8.ToArray())], 1, 1));
        var revision = await LeerAsync<RevisionDto>(await c.PostAsync("/recepcion/buzon/procesar", null));
        (revision.Correos, revision.Altas, revision.NoAdmitidos.Count, correo.Clave).Should().Be((1, 1, 1, "secreta"));
        (await LeerAsync<RevisionDto>(await c.PostAsync("/recepcion/buzon/procesar", null))).Altas.Should().Be(0);
        (await c.GetFromJsonAsync<ListaDto>("/recepcion/facturas/lista"))!.Facturas.Should().ContainSingle(f => f.NumeroFactura == "F-1" && f.ProveedorTexto == "Plásticos del Sur SL");
        (await c.GetFromJsonAsync<ConBuzonDto>("/recepcion/buzon"))!.Buzon!.RevisadoEn.Should().NotBeNull();

        (await c.DeleteAsync("/recepcion/buzon")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await c.GetFromJsonAsync<ConBuzonDto>("/recepcion/buzon"))!.Buzon.Should().BeNull();
    }
}
