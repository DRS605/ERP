using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Xml.Linq;
using FluentAssertions;
using UglyToad.PdfPig;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>V2d4: la factura a un cliente de fuera lleva su identificación fiscal (NIF-IVA o la de su país), y así va en el impreso, en los ficheros y en los registros de la AEAT.</summary>
public class ClienteDeFueraEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private static readonly XNamespace Sf = AlxorCore.Facturacion.Aplicacion.XmlRegistro.Informacion;

    private readonly FabricaApiPruebas _fabrica;

    public ClienteDeFueraEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdDto(Guid Id);
    private sealed record EmpresaDto(string Nif);
    private sealed record FacturaDto(Guid Id, string NumeroCompleto, string? ClienteNif, decimal CuotaIva);
    private sealed record ListaDto(List<FacturaDto> Facturas);
    private sealed record PaginaDto(List<IdDto> Elementos);
    private sealed record PreverDto(List<string> Avisos);

    private static async Task<T> LeerAsync<T>(HttpResponseMessage r)
    {
        r.IsSuccessStatusCode.Should().BeTrue(await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task<Guid> ClienteAsync(HttpClient c, string nombre, string pais, string regimen, string? nif = null, string? nifIva = null) =>
        (await LeerAsync<IdDto>(await c.PostAsJsonAsync("/clientes", new
        {
            Nombre = nombre, NifFiscal = nif, NifIva = nifIva, Calle = "Hauptstrasse 5", CodigoPostal = "10115", Poblacion = "Berlin", Pais = pais, RegimenIva = regimen,
        }))).Id;

    private static object Factura(Guid cliente) => new
    {
        ClienteId = cliente, Lineas = new[] { new { Descripcion = "Naranja", Cantidad = 10m, PrecioUnitario = 3m, CodigoIva = "IVA21" } },
    };

    private static async Task<string> PapelAsync(HttpClient c, Guid factura)
    {
        using var pdf = PdfDocument.Open(await c.GetByteArrayAsync($"/facturas/{factura}/pdf"));
        return string.Concat(pdf.GetPages().Select(p => p.Text)).Replace(" ", string.Empty, StringComparison.Ordinal);
    }

    private static IReadOnlyList<string> Avisos(HttpResponseMessage r) =>
        r.Headers.TryGetValues("X-Avisos", out var v) ? JsonSerializer.Deserialize<List<string>>(Uri.UnescapeDataString(v.Single()))! : [];

    [Fact]
    public async Task Una_entrega_intracomunitaria_lleva_el_nif_iva_de_los_dos()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var empresa = (await c.GetFromJsonAsync<EmpresaDto>("/empresas/actual"))!;
        var cliente = await ClienteAsync(c, "Obst GmbH", "DE", "Intracomunitario", nifIva: "DE 123456789");

        var alta = await c.PostAsJsonAsync("/facturas", Factura(cliente));
        var factura = await LeerAsync<FacturaDto>(alta);
        (factura.ClienteNif, factura.CuotaIva).Should().Be(("DE123456789", 0m));
        Avisos(alta).Should().NotContain(a => a.Contains("no tiene NIF"));

        (await PapelAsync(c, factura.Id)).Should().Contain("NIF-IVADE123456789").And.Contain($"NIF-IVAES{empresa.Nif}");

        // El registro de VeriFactu y el SII no lo confunden con un NIF español.
        var registro = XDocument.Parse(await c.GetStringAsync($"/facturas/{factura.Id}/verifactu.xml")).Descendants(Sf + "IDDestinatario").Single();
        registro.Element(Sf + "NIF").Should().BeNull();
        registro.Element(Sf + "IDOtro")!.Elements().Select(e => e.Value).Should().Equal("DE", "02", "DE123456789");
        var sii = XDocument.Parse(await c.GetStringAsync($"/informes/sii?tipo=Emitidas&ejercicio={Ayudas.Hoy.Year}&periodo={Ayudas.Hoy.Month}"));
        sii.Descendants().Single(e => e.Name.LocalName == "Contraparte").Descendants().Single(e => e.Name.LocalName == "IDOtro").Elements().Select(e => e.Value).Should().Equal("DE", "02", "DE123456789");
        var comprador = XDocument.Parse(await c.GetStringAsync($"/facturas/{factura.Id}/facturae.xml")).Descendants("BuyerParty").Single();
        (comprador.Descendants("ResidenceTypeCode").Single().Value, comprador.Descendants("TaxIdentificationNumber").Single().Value).Should().Be(("U", "DE123456789"));

        // Y se les encuentra por él, a la factura y al cliente.
        (await c.GetFromJsonAsync<ListaDto>("/facturas/lista?texto=DE1234"))!.Facturas.Single().Id.Should().Be(factura.Id);
        (await c.GetFromJsonAsync<PaginaDto>("/clientes/buscar?texto=DE1234"))!.Elementos.Single().Id.Should().Be(cliente);
    }

    [Fact]
    public async Task Fuera_de_la_union_va_con_el_de_su_pais_y_quien_vende_con_su_nif()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var empresa = (await c.GetFromJsonAsync<EmpresaDto>("/empresas/actual"))!;
        var cliente = await ClienteAsync(c, "Miami Books Inc", "US", "Exportacion", nifIva: "US591234567");
        var factura = await LeerAsync<FacturaDto>(await c.PostAsJsonAsync("/facturas", Factura(cliente)));

        factura.ClienteNif.Should().Be("US591234567");
        XDocument.Parse(await c.GetStringAsync($"/facturas/{factura.Id}/verifactu.xml")).Descendants(Sf + "IDOtro").Single().Elements().Select(e => e.Value).Should().Equal("US", "04", "US591234567");
        (await PapelAsync(c, factura.Id)).Should().Contain("NIFUS591234567").And.Contain($"NIF{empresa.Nif}").And.NotContain("NIF-IVA");
        (await c.GetAsync($"/facturas/{factura.Id}/facturae.xml")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Sin_ningun_numero_se_avisa_y_la_rectificativa_lleva_el_que_se_ponga_despues()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        const string Aviso = "«Obst GmbH» no tiene NIF en su ficha, obligatorio en la factura.";
        var cliente = await ClienteAsync(c, "Obst GmbH", "DE", "General");
        (await LeerAsync<PreverDto>(await c.PostAsJsonAsync("/facturas/prever", Factura(cliente)))).Avisos.Should().Contain(Aviso);
        var alta = await c.PostAsJsonAsync("/facturas", Factura(cliente));
        Avisos(alta).Should().Contain(Aviso);
        var factura = await LeerAsync<FacturaDto>(alta);
        factura.ClienteNif.Should().BeNull();

        (await c.PutAsJsonAsync($"/clientes/{cliente}", new { NifIva = "DE123456789" })).IsSuccessStatusCode.Should().BeTrue();
        var rectificativa = await LeerAsync<FacturaDto>(await c.PostAsJsonAsync($"/facturas/{factura.Id}/rectificar", new
        {
            Motivo = "Faltaba su NIF-IVA", Lineas = new[] { new { Descripcion = "Naranja", Cantidad = 10m, PrecioUnitario = 3m, CodigoIva = "IVA21" } },
        }));

        rectificativa.ClienteNif.Should().Be("DE123456789");
        // Con IVA español, quien vende va con su NIF de siempre.
        (await PapelAsync(c, rectificativa.Id)).Should().Contain("NIF-IVADE123456789").And.NotContain("NIF-IVAES");
    }
}
