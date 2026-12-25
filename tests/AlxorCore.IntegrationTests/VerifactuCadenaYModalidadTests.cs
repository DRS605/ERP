using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using UglyToad.PdfPig;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// B0-16: la cadena de registros VeriFactu de una empresa no se bifurca aunque se emita y anule a la vez,
/// la anulación se encadena con el registro anterior, y el QR y la leyenda «VERI*FACTU» de la factura
/// dependen de la modalidad de la empresa (no VERI*FACTU, VERI*FACTU o SII).
/// </summary>
public sealed class VerifactuCadenaYModalidadTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public VerifactuCadenaYModalidadTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record FacturaResp(
        Guid Id, string NumeroCompleto, string Estado, string? Huella, string? HuellaAnterior,
        string? HuellaAnulacion, string? HuellaAnteriorAnulacion);
    private sealed record EmpresaResp(string ModalidadFacturacion);

    /// <summary>Un registro de la cadena: su huella y la del registro al que sigue.</summary>
    private sealed record Registro(string Huella, string? Anterior);

    private static async Task<Guid> ClienteAsync(HttpClient c) =>
        (await (await c.PostAsJsonAsync("/clientes", new { Nombre = "Frutas del Sur SL", NifFiscal = "B12345674" }))
            .Content.ReadFromJsonAsync<IdResp>())!.Id;

    private static Task<HttpResponseMessage> EmitirAsync(HttpClient c, Guid cliente, decimal precio = 100m) =>
        c.PostAsJsonAsync("/facturas", new
        {
            ClienteId = cliente,
            Lineas = new[] { new { Cantidad = 1m, Descripcion = "Servicio", PrecioUnitario = precio, CodigoIva = "IVA21" } },
        });

    private static async Task<FacturaResp> EmitidaAsync(HttpClient c, Guid cliente, decimal precio = 100m)
    {
        var r = await EmitirAsync(c, cliente, precio);
        r.StatusCode.Should().Be(HttpStatusCode.Created, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<FacturaResp>())!;
    }

    private static async Task<FacturaResp> LeerAsync(HttpClient c, Guid id) =>
        (await c.GetFromJsonAsync<FacturaResp>($"/facturas/{id}"))!;

    /// <summary>Altas y anulaciones de las facturas dadas, como registros de la cadena.</summary>
    private static async Task<List<Registro>> RegistrosAsync(HttpClient c, IEnumerable<Guid> ids)
    {
        var registros = new List<Registro>();
        foreach (var id in ids)
        {
            var f = await LeerAsync(c, id);
            f.Huella.Should().NotBeNullOrEmpty();
            registros.Add(new Registro(f.Huella!, f.HuellaAnterior));
            if (f.HuellaAnulacion is not null)
            {
                registros.Add(new Registro(f.HuellaAnulacion, f.HuellaAnteriorAnulacion));
            }
        }

        return registros;
    }

    /// <summary>La cadena es una sola línea: un único inicio, nadie comparte anterior y se recorre entera.</summary>
    private static void DebeSerUnaCadenaLineal(List<Registro> registros)
    {
        registros.Count(r => r.Anterior is null).Should().Be(1, "solo el primer registro de la empresa no tiene anterior");
        registros.Where(r => r.Anterior is not null).Select(r => r.Anterior).Should().OnlyHaveUniqueItems("dos registros no pueden seguir al mismo");

        var siguiente = registros.Where(r => r.Anterior is not null).ToDictionary(r => r.Anterior!, r => r);
        var actual = registros.Single(r => r.Anterior is null);
        var recorridos = 1;
        while (siguiente.TryGetValue(actual.Huella, out var s))
        {
            actual = s;
            recorridos++;
        }

        recorridos.Should().Be(registros.Count, "la cadena debe pasar por todos los registros");
    }

    [Fact]
    public async Task Emisiones_simultaneas_no_bifurcan_la_cadena()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);

        var respuestas = await Task.WhenAll(Enumerable.Range(1, 8).Select(i => EmitirAsync(c, cliente, 100m + i)));

        var ids = new List<Guid>();
        foreach (var r in respuestas)
        {
            r.StatusCode.Should().Be(HttpStatusCode.Created, await r.Content.ReadAsStringAsync());
            ids.Add((await r.Content.ReadFromJsonAsync<FacturaResp>())!.Id);
        }

        DebeSerUnaCadenaLineal(await RegistrosAsync(c, ids));
    }

    [Fact]
    public async Task Anulaciones_y_emisiones_simultaneas_siguen_en_una_sola_cadena()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var a = await EmitidaAsync(c, cliente);
        var b = await EmitidaAsync(c, cliente);

        var tareas = new List<Task<HttpResponseMessage>>
        {
            c.PostAsJsonAsync($"/facturas/{a.Id}/anular", new { Motivo = "Duplicada" }),
            c.PostAsJsonAsync($"/facturas/{b.Id}/anular", new { Motivo = "Importe erróneo" }),
        };
        tareas.AddRange(Enumerable.Range(1, 4).Select(i => EmitirAsync(c, cliente, 50m + i)));
        var respuestas = await Task.WhenAll(tareas);

        var ids = new List<Guid> { a.Id, b.Id };
        foreach (var r in respuestas)
        {
            r.IsSuccessStatusCode.Should().BeTrue(await r.Content.ReadAsStringAsync());
            if (r.StatusCode == HttpStatusCode.Created)
            {
                ids.Add((await r.Content.ReadFromJsonAsync<FacturaResp>())!.Id);
            }
        }

        var registros = await RegistrosAsync(c, ids);
        registros.Should().HaveCount(8); // 6 altas + 2 anulaciones
        DebeSerUnaCadenaLineal(registros);
    }

    [Fact]
    public async Task La_anulacion_se_encadena_con_el_ultimo_registro_y_la_siguiente_alta_con_ella()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var a = await EmitidaAsync(c, cliente);
        var b = await EmitidaAsync(c, cliente);

        (await c.PostAsJsonAsync($"/facturas/{a.Id}/anular", new { Motivo = "Duplicada" })).StatusCode.Should().Be(HttpStatusCode.OK);
        var anulada = await LeerAsync(c, a.Id);
        var tras = await EmitidaAsync(c, cliente);

        anulada.Estado.Should().Be("Anulada");
        anulada.HuellaAnulacion.Should().MatchRegex("^[0-9A-F]{64}$");
        anulada.HuellaAnteriorAnulacion.Should().Be(b.Huella, "la anulación sigue al último registro, el alta de B");
        tras.HuellaAnterior.Should().Be(anulada.HuellaAnulacion, "la siguiente alta sigue a la anulación");
    }

    private static async Task<(string Texto, int Imagenes)> PdfAsync(HttpClient c, Guid facturaId)
    {
        var resp = await c.GetAsync($"/facturas/{facturaId}/pdf");
        resp.StatusCode.Should().Be(HttpStatusCode.OK);
        using var pdf = PdfDocument.Open(await resp.Content.ReadAsByteArrayAsync());
        var paginas = pdf.GetPages().ToList();
        var texto = new string(string.Concat(paginas.Select(p => p.Text)).Where(ch => !char.IsWhiteSpace(ch)).ToArray());
        return (texto, paginas.Sum(p => p.GetImages().Count()));
    }

    private static async Task ModalidadAsync(HttpClient c, string modalidad)
    {
        if (modalidad == "Verifactu")
        {
            await Ayudas.ActivarVerifactuAsync(c);
        }

        var r = await c.PutAsJsonAsync("/empresas/actual/modalidad-facturacion", new { ModalidadFacturacion = modalidad });
        r.StatusCode.Should().Be(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());
        (await r.Content.ReadFromJsonAsync<EmpresaResp>())!.ModalidadFacturacion.Should().Be(modalidad);
    }

    [Fact]
    public async Task Por_defecto_la_factura_lleva_QR_sin_la_leyenda_VERIFACTU()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await c.GetFromJsonAsync<EmpresaResp>("/empresas/actual"))!.ModalidadFacturacion.Should().Be("NoVerifactu");
        var f = await EmitidaAsync(c, await ClienteAsync(c));

        var (texto, imagenes) = await PdfAsync(c, f.Id);

        imagenes.Should().Be(1, "lleva el QR de cotejo no VERI*FACTU");
        texto.Should().NotContain("VERI*FACTU").And.NotContain("verificable");
    }

    [Fact]
    public async Task En_modalidad_VERIFACTU_lleva_QR_y_leyenda()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await ModalidadAsync(c, "Verifactu");
        var f = await EmitidaAsync(c, await ClienteAsync(c));

        var (texto, imagenes) = await PdfAsync(c, f.Id);

        imagenes.Should().Be(1);
        texto.Should().Contain("VERI*FACTU").And.Contain("Facturaverificableenlasedeelectrónica");
    }

    [Fact]
    public async Task Una_empresa_del_SII_no_imprime_QR_ni_leyenda()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await ModalidadAsync(c, "Sii");
        var f = await EmitidaAsync(c, await ClienteAsync(c));

        var (texto, imagenes) = await PdfAsync(c, f.Id);

        imagenes.Should().Be(0);
        texto.Should().NotContain("VERI*FACTU").And.NotContain("Huella:");
    }

    private static async Task<Guid> TicketAsync(HttpClient c)
    {
        var r = await c.PostAsJsonAsync("/tickets", new
        {
            ClienteId = (Guid?)null,
            Lineas = new[] { new { Cantidad = 1m, Descripcion = "Café", PrecioUnitario = 2m, CodigoIva = "IVA21" } },
        });
        r.StatusCode.Should().Be(HttpStatusCode.Created, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<IdResp>())!.Id;
    }

    [Fact]
    public async Task El_ticket_tambien_lleva_el_QR_y_en_VERIFACTU_la_leyenda()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var (textoNo, imagenesNo) = await PdfAsync(c, await TicketAsync(c));
        await ModalidadAsync(c, "Verifactu");
        var (textoVf, imagenesVf) = await PdfAsync(c, await TicketAsync(c));

        imagenesNo.Should().Be(1, "el QR de cotejo; el emblema es un dibujo");
        textoNo.Should().NotContain("VERI*FACTU");
        imagenesVf.Should().Be(1);
        textoVf.Should().Contain("VERI*FACTU").And.Contain("Facturaverificableenlasedeelectrónica");
    }

    [Fact]
    public async Task El_ticket_de_una_empresa_del_SII_no_lleva_QR()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await ModalidadAsync(c, "Sii");

        var (texto, imagenes) = await PdfAsync(c, await TicketAsync(c));

        imagenes.Should().Be(0);
        texto.Should().NotContain("VERI*FACTU");
    }

    [Fact]
    public async Task Rechaza_una_modalidad_desconocida()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var r = await c.PutAsJsonAsync("/empresas/actual/modalidad-facturacion", new { ModalidadFacturacion = "Ticketbai" });

        r.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
}
