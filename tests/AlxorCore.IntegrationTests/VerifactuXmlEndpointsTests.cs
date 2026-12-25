using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AlxorCore.Facturacion.Aplicacion;
using FluentAssertions;
using Npgsql;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>El registro de facturación de cada factura en el formato de la AEAT, y lo que impide expedirla en VERI*FACTU.</summary>
public sealed class VerifactuXmlEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public VerifactuXmlEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record ClienteResp(Guid Id);

    private sealed record FacturaResp(Guid Id, string NumeroCompleto, string? Huella, decimal Total, string? HuellaAnulacion, string? ModalidadRegistro);

    private static async Task<Guid> ClienteAsync(HttpClient c, object datos)
    {
        var r = await c.PostAsJsonAsync("/clientes", datos);
        r.StatusCode.Should().Be(HttpStatusCode.Created, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<ClienteResp>())!.Id;
    }

    private static object Factura(Guid clienteId, string codigoIva = "IVA21", decimal precio = 100m) =>
        new { ClienteId = clienteId, Lineas = new[] { new { Cantidad = 1m, Descripcion = "Servicio", PrecioUnitario = precio, CodigoIva = codigoIva } } };

    private static async Task<FacturaResp> EmitirAsync(HttpClient c, object factura, string ruta = "/facturas")
    {
        var r = await c.PostAsJsonAsync(ruta, factura);
        r.StatusCode.Should().Be(HttpStatusCode.Created, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<FacturaResp>())!;
    }

    private static async Task<string?> CodigoAsync(HttpResponseMessage r) =>
        JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement.TryGetProperty("codigo", out var codigo) ? codigo.GetString() : null;

    /// <summary>El fichero, ya comprobado con el esquema de la AEAT.</summary>
    private static async Task<string> XmlAsync(HttpClient c, Guid facturaId, bool anulacion = false)
    {
        var resp = await c.GetAsync($"/facturas/{facturaId}/verifactu.xml{(anulacion ? "?anulacion=true" : string.Empty)}");
        resp.StatusCode.Should().Be(HttpStatusCode.OK, await resp.Content.ReadAsStringAsync());
        resp.Content.Headers.ContentType!.MediaType.Should().Be("application/xml");
        var xml = await resp.Content.ReadAsStringAsync();
        xml.Should().StartWith("<?xml version=\"1.0\" encoding=\"UTF-8\"?>", "el fichero va en UTF-8 y tiene que decirlo");
        XmlRegistro.Comprobar(xml).Should().BeNull();
        return xml;
    }

    private static async Task EnVerifactuAsync(HttpClient c) =>
        (await c.PutAsJsonAsync("/empresas/actual/modalidad-facturacion", new { ModalidadFacturacion = "Verifactu" })).StatusCode.Should().Be(HttpStatusCode.OK);

    [Fact]
    public async Task El_registro_de_alta_cumple_el_esquema_de_la_AEAT_y_lleva_la_huella_de_la_factura()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var factura = await EmitirAsync(c, Factura(await ClienteAsync(c, new { Nombre = "Cliente XML", NifFiscal = "12345678Z" })));

        var xml = await XmlAsync(c, factura.Id);

        xml.Should().Contain("<sf:NumSerieFactura>" + factura.NumeroCompleto + "</sf:NumSerieFactura>");
        xml.Should().Contain("<sf:TipoFactura>F1</sf:TipoFactura>").And.Contain("<sf:NIF>12345678Z</sf:NIF>");
        xml.Should().Contain("<sf:TipoImpositivo>21.00</sf:TipoImpositivo>").And.Contain("<sf:ImporteTotal>121.00</sf:ImporteTotal>");
        xml.Should().Contain("<sf:PrimerRegistro>S</sf:PrimerRegistro>").And.Contain("<sf:Huella>" + factura.Huella + "</sf:Huella>");
        xml.Should().Contain("<sf:NombreSistemaInformatico>Core Evolution</sf:NombreSistemaInformatico>").And.Contain("<sf:NIF>B98765431</sf:NIF>");

        var segunda = await EmitirAsync(c, Factura(await ClienteAsync(c, new { Nombre = "Otro", NifFiscal = "A28123453" })));
        (await XmlAsync(c, segunda.Id)).Should().Contain($"<sf:RegistroAnterior><sf:IDEmisorFactura>").And
            .Contain($"<sf:NumSerieFactura>{factura.NumeroCompleto}</sf:NumSerieFactura>").And.Contain($"<sf:Huella>{factura.Huella}</sf:Huella></sf:RegistroAnterior>");
    }

    [Fact]
    public async Task Se_declara_el_importe_con_el_recargo_y_sin_quitar_la_retencion()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = await ClienteAsync(c, new { Nombre = "Minorista", NifFiscal = "12345678Z", RecargoEquivalencia = true });
        var factura = await EmitirAsync(c, new
        {
            ClienteId = clienteId,
            PorcentajeIrpf = 15m,
            Lineas = new[] { new { Cantidad = 1m, Descripcion = "Mercancía", PrecioUnitario = 100m, CodigoIva = "IVA21" } },
        });
        factura.Total.Should().Be(111.20m, "el cliente retiene 15 € y paga lo demás");

        var xml = await XmlAsync(c, factura.Id);
        xml.Should().Contain("<sf:CuotaTotal>26.20</sf:CuotaTotal>").And.Contain("<sf:ImporteTotal>126.20</sf:ImporteTotal>").And.Contain("<sf:CuotaRecargoEquivalencia>5.20</sf:CuotaRecargoEquivalencia>");

        var hoy = Ayudas.Hoy;
        var sii = await c.GetStringAsync($"/informes/sii?tipo=Emitidas&ejercicio={hoy.Year}&periodo={hoy.Month:00}");
        sii.Should().Contain("<siiLR:ImporteTotal>126.20</siiLR:ImporteTotal>");
    }

    [Fact]
    public async Task El_ticket_se_marca_como_F2_en_el_xml()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var ticket = await EmitirAsync(c, new { Lineas = new[] { new { Cantidad = 1m, Descripcion = "Café", PrecioUnitario = 2m, CodigoIva = "IVA10" } } }, "/tickets");

        (await XmlAsync(c, ticket.Id)).Should().Contain("<sf:TipoFactura>F2</sf:TipoFactura>").And.NotContain("<sf:Destinatarios>");
    }

    [Fact]
    public async Task La_anulacion_tiene_su_propio_registro()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var factura = await EmitirAsync(c, Factura(await ClienteAsync(c, new { Nombre = "Cliente XML", NifFiscal = "12345678Z" })));
        var sin = await c.GetAsync($"/facturas/{factura.Id}/verifactu.xml?anulacion=true");
        (sin.StatusCode, await CodigoAsync(sin)).Should().Be((HttpStatusCode.NotFound, "factura.sin_registro"));

        (await c.PostAsJsonAsync($"/facturas/{factura.Id}/anular", new { Motivo = "Duplicada" })).StatusCode.Should().Be(HttpStatusCode.OK);

        var anulada = (await c.GetFromJsonAsync<FacturaResp>($"/facturas/{factura.Id}"))!;
        var xml = await XmlAsync(c, factura.Id, anulacion: true);
        xml.Should().Contain("<sf:RegistroAnulacion").And.Contain($"<sf:NumSerieFacturaAnulada>{factura.NumeroCompleto}</sf:NumSerieFacturaAnulada>")
            .And.Contain($"<sf:Huella>{factura.Huella}</sf:Huella></sf:RegistroAnterior>").And.Contain($"<sf:Huella>{anulada.HuellaAnulacion}</sf:Huella></sf:RegistroAnulacion>");
        (await XmlAsync(c, factura.Id)).Should().Contain("<sf:RegistroAlta", "el de alta no se toca");
    }

    [Fact]
    public async Task El_de_una_factura_anterior_a_que_se_guardara_se_escribe_igual()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var factura = await EmitirAsync(c, Factura(await ClienteAsync(c, new { Nombre = "Cliente XML", NifFiscal = "12345678Z" })));
        (await c.PostAsJsonAsync($"/facturas/{factura.Id}/anular", new { Motivo = "Duplicada" })).StatusCode.Should().Be(HttpStatusCode.OK);
        var (alta, anulacion) = (await XmlAsync(c, factura.Id), await XmlAsync(c, factura.Id, anulacion: true));

        await using (var conexion = new NpgsqlConnection(FabricaApiPruebas.Conexion))
        {
            await conexion.OpenAsync();
            await using var orden = new NpgsqlCommand("UPDATE facturacion.registro_facturacion SET xml = NULL WHERE factura_id = @id", conexion);
            orden.Parameters.AddWithValue("id", factura.Id);
            (await orden.ExecuteNonQueryAsync()).Should().Be(2);
        }

        // Lo de si hay más de una empresa se mira al escribirlo.
        static string SinEso(string xml) => System.Text.RegularExpressions.Regex.Replace(xml, "<sf:IndicadorMultiplesOT>.</sf:IndicadorMultiplesOT>", string.Empty);
        SinEso(await XmlAsync(c, factura.Id)).Should().Be(SinEso(alta));
        SinEso(await XmlAsync(c, factura.Id, anulacion: true)).Should().Be(SinEso(anulacion));
    }

    [Fact]
    public async Task En_VERIFACTU_no_se_expide_lo_que_la_AEAT_rechazaria_y_la_vista_previa_lo_avisa()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var empresa = await ClienteAsync(c, new { Nombre = "Sin NIF, S.L." });
        var particular = await ClienteAsync(c, new { Nombre = "Ana Pérez", EsParticular = true });
        var antes = await EmitirAsync(c, Factura(empresa));
        antes.ModalidadRegistro.Should().Be("NoVerifactu", "sin remitir los registros, la falta del NIF solo se avisa");
        await EnVerifactuAsync(c);

        var no = await c.PostAsJsonAsync("/facturas", Factura(empresa));
        (no.StatusCode, await CodigoAsync(no)).Should().Be((HttpStatusCode.BadRequest, "verifactu.cliente_sin_nif"));
        var previa = await c.PostAsJsonAsync("/facturas/prever", Factura(empresa));
        (await previa.Content.ReadAsStringAsync()).Should().Contain("Falta el NIF de Sin NIF, S.L.");

        var suya = await EmitirAsync(c, Factura(particular));
        suya.ModalidadRegistro.Should().Be("Verifactu");
        (await XmlAsync(c, suya.Id)).Should().Contain("<sf:TipoFactura>F2</sf:TipoFactura>").And.Contain("<sf:FacturaSinIdentifDestinatarioArt61d>S");

        var agraria = await c.PostAsJsonAsync("/facturas", Factura(await ClienteAsync(c, new { Nombre = "Comprador", NifFiscal = "A28123453" }), "REAGP12"));
        (await CodigoAsync(agraria)).Should().Be("verifactu.compensacion_agraria");
        (await EmitirAsync(c, Factura(particular))).NumeroCompleto.Should().EndWith("000003", "lo que no se expide no gasta número");
    }

    [Fact]
    public async Task Un_tipo_de_IVA_puede_llevar_su_clave_de_regimen_y_su_calificacion()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        async Task<JsonElement> TipoAsync(string codigo) => (await c.GetFromJsonAsync<JsonElement>("/tipos-iva")).EnumerateArray().Single(t => t.GetProperty("codigo").GetString() == codigo);
        var iva21 = await TipoAsync("IVA21");
        iva21.GetProperty("enBienes").GetProperty("regimen").GetString().Should().Be("01");
        iva21.GetProperty("claveRegimen").ValueKind.Should().Be(JsonValueKind.Null);

        var alquiler = new { Codigo = "ALQ21", Nombre = "Alquiler de local", Porcentaje = 21m, RecargoEquivalencia = 0m, Clase = "Ordinario", ClaveRegimen = "11" };
        (await c.PostAsJsonAsync("/tipos-iva", alquiler)).StatusCode.Should().Be(HttpStatusCode.Created);
        var id = (await TipoAsync("ALQ21")).GetProperty("id").GetGuid();
        // Un PUT que no trae la clave no la quita.
        (await c.PutAsJsonAsync($"/tipos-iva/{id}", new { Nombre = "Arrendamiento de local" })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await TipoAsync("ALQ21")).GetProperty("claveRegimen").GetString().Should().Be("11");

        var factura = await EmitirAsync(c, Factura(await ClienteAsync(c, new { Nombre = "Inquilino", NifFiscal = "A28123453" }), "ALQ21"));
        (await XmlAsync(c, factura.Id)).Should().Contain("<sf:ClaveRegimen>11</sf:ClaveRegimen><sf:CalificacionOperacion>S1</sf:CalificacionOperacion>");

        var mal = await c.PutAsJsonAsync($"/tipos-iva/{id}", new { ClaveRegimen = "02" });
        (mal.StatusCode, await CodigoAsync(mal)).Should().Be((HttpStatusCode.BadRequest, "tipoiva.claves_incompatibles"));
        (await CodigoAsync(await c.PutAsJsonAsync($"/tipos-iva/{id}", new { Calificacion = "Z9" }))).Should().Be("tipoiva.calificacion");

        var claves = await c.GetFromJsonAsync<JsonElement>("/tipos-iva/claves");
        claves.GetProperty("clases").GetArrayLength().Should().Be(15);
        claves.GetProperty("regimenes").EnumerateArray().Select(r => r.GetProperty("codigo").GetString()).Should().Contain("18").And.NotContain("20");
    }
}
