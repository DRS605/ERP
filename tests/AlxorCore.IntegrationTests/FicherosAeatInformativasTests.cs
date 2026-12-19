using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Ficheros de las informativas 347, 349 y 190 de punta a punta: diseño de registro de la AEAT
/// (posiciones 1-indexadas), nº de justificante, sustitutiva, provincia y exclusiones del 347.
/// </summary>
public sealed class FicherosAeatInformativasTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public FicherosAeatInformativasTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record Linea347Resp(string Nombre, string? Nif, string ClaveOperacion, decimal ImporteAnual, decimal T1, string CodigoProvincia);
    private sealed record Modelo347Resp(List<Linea347Resp> Clientes, List<Linea347Resp> Proveedores, int DocumentosConRetencion, int DocumentosExtranjero);
    private sealed record DeclaracionAnualResp(Modelo347Resp Modelo347);
    private sealed record Operador349Resp(string Clave, string NifIva, string Nombre, decimal BaseImponible);
    private sealed record Modelo349Resp(List<Operador349Resp> Operadores, List<Operador349Resp> Rectificaciones);

    private static string Campo(string registro, int desde, int hasta) => registro.Substring(desde - 1, hasta - desde + 1);

    private static async Task<Guid> ClienteAsync(HttpClient c, object datos) =>
        (await (await c.PostAsJsonAsync("/clientes", datos)).Content.ReadFromJsonAsync<IdResp>())!.Id;

    private static Task<HttpResponseMessage> FacturarAsync(HttpClient c, Guid clienteId, decimal precio, string iva) =>
        c.PostAsJsonAsync("/facturas", new
        {
            ClienteId = clienteId,
            FechaEmision = "2026-02-10",
            Lineas = new[] { new { Cantidad = 1m, Descripcion = "Venta", PrecioUnitario = precio, CodigoIva = iva } },
        });

    private static async Task<string[]> FicheroAsync(HttpClient c, string ruta)
    {
        var r = await c.GetAsync(ruta);
        r.StatusCode.Should().Be(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadAsStringAsync()).Split("\r\n");
    }

    /// <summary>Un cliente nacional, uno que retiene IRPF y uno intracomunitario, por encima del umbral.</summary>
    private async Task<HttpClient> EmpresaConVentasAsync()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var nacional = await ClienteAsync(c, new { Nombre = "Gran Cliente SL", NifFiscal = "A11111119", CodigoPostal = "46001", Provincia = "Valencia" });
        var retenedor = await ClienteAsync(c, new { Nombre = "Pagadora SL", NifFiscal = "B22222228", PorcentajeIrpfDefecto = 15m });
        var aleman = await ClienteAsync(c, new { Nombre = "Kunde GmbH", NifFiscal = "X1234567L", NifIva = "DE123456789", Pais = "DE" });

        (await FacturarAsync(c, nacional, 5000m, "IVA21")).StatusCode.Should().Be(HttpStatusCode.Created);
        (await FacturarAsync(c, retenedor, 5000m, "IVA21")).StatusCode.Should().Be(HttpStatusCode.Created);
        (await FacturarAsync(c, aleman, 5000m, "IVA0")).StatusCode.Should().Be(HttpStatusCode.Created);
        return c;
    }

    [Fact]
    public async Task El_347_excluye_las_ventas_con_retencion_y_las_intracomunitarias_y_resuelve_la_provincia()
    {
        var c = await EmpresaConVentasAsync();

        var m = (await c.GetFromJsonAsync<DeclaracionAnualResp>("/informes/declaracion-anual?anio=2026"))!.Modelo347;

        m.Clientes.Should().ContainSingle();
        m.Clientes[0].Should().Match<Linea347Resp>(l =>
            l.Nombre == "Gran Cliente SL" && l.ClaveOperacion == "B" && l.ImporteAnual == 6050m && l.T1 == 6050m && l.CodigoProvincia == "46");
        m.DocumentosConRetencion.Should().Be(1);
        m.DocumentosExtranjero.Should().Be(1);
    }

    [Fact]
    public async Task El_fichero_347_sigue_el_diseno_de_registro_de_la_AEAT()
    {
        var c = await EmpresaConVentasAsync();

        var registros = await FicheroAsync(c, "/informes/modelo-347/fichero?anio=2026");

        registros.Should().HaveCount(2).And.OnlyContain(r => r.Length == 500);
        var cab = registros[0];
        Campo(cab, 108, 120).Should().Be("3472026000001");
        Campo(cab, 123, 135).Should().Be("0000000000000");
        Campo(cab, 136, 144).Should().Be("000000001");
        Campo(cab, 145, 160).Should().Be(" 000000000605000");

        var declarado = registros[1];
        Campo(declarado, 18, 26).Should().Be("A11111119");
        Campo(declarado, 76, 78).Should().Be("D46");
        Campo(declarado, 82, 82).Should().Be("B");
        Campo(declarado, 83, 98).Should().Be(" 000000000605000");
        Campo(declarado, 136, 151).Should().Be(" 000000000605000");  // 1T
        Campo(declarado, 300, 305).Should().Be("000000");
    }

    [Fact]
    public async Task La_sustitutiva_y_la_persona_de_contacto_llegan_al_registro_de_declarante()
    {
        var c = await EmpresaConVentasAsync();

        var cab = (await FicheroAsync(c, "/informes/modelo-347/fichero?anio=2026&sustituye=3472026000001&contacto=Ana%20P%C3%A9rez"))[0];

        Campo(cab, 68, 107).TrimEnd().Should().Be("ANA PEREZ");
        Campo(cab, 108, 120).Should().Be("3472026000002");
        Campo(cab, 122, 135).Should().Be("S3472026000001");
    }

    [Theory]
    [InlineData("/informes/modelo-347/fichero?anio=2026&justificante=123", "aeat.justificante_invalido")]
    [InlineData("/informes/modelo-347/fichero?anio=2026&sustituye=3492026000001", "aeat.sustituye_invalido")]
    [InlineData("/informes/modelo-349/fichero?anio=2026&trimestre=1&justificante=3472026010001", "aeat.justificante_invalido")]
    [InlineData("/informes/modelo-190/fichero?anio=2026&justificante=1902026000001&sustituye=1902026000001", "aeat.justificante_repetido")]
    public async Task Un_justificante_mal_formado_es_400(string ruta, string codigo)
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var r = await c.GetAsync(ruta);

        r.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await r.Content.ReadAsStringAsync()).Should().Contain(codigo);
    }

    [Fact]
    public async Task El_349_solo_declara_NIF_IVA_de_otros_estados_y_sigue_el_diseno()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var frances = await ClienteAsync(c, new { Nombre = "Client SARL", NifFiscal = "X7654321F", NifIva = "12345678901", Pais = "FR" });
        var conNifIvaEspanol = await ClienteAsync(c, new { Nombre = "Nacional SL", NifFiscal = "B33333337", NifIva = "ESB33333337" });
        await FacturarAsync(c, frances, 1200m, "IVA0");
        await FacturarAsync(c, conNifIvaEspanol, 800m, "IVA21");

        var m = (await c.GetFromJsonAsync<Modelo349Resp>("/informes/modelo-349?anio=2026&trimestre=1"))!;
        m.Operadores.Should().ContainSingle(o => o.NifIva == "FR12345678901" && o.Clave == "E" && o.BaseImponible == 1200m);
        m.Rectificaciones.Should().BeEmpty();

        var registros = await FicheroAsync(c, "/informes/modelo-349/fichero?anio=2026&trimestre=1");
        registros.Should().HaveCount(2).And.OnlyContain(r => r.Length == 500);
        Campo(registros[0], 108, 120).Should().Be("3492026010001");
        Campo(registros[0], 136, 161).Should().Be("1T000000001000000000120000");
        Campo(registros[1], 76, 92).TrimEnd().Should().Be("FR12345678901");
        Campo(registros[1], 93, 132).TrimEnd().Should().Be("CLIENT SARL");
        Campo(registros[1], 133, 146).Should().Be("E0000000120000");
    }

    [Fact]
    public async Task El_190_lleva_justificante_y_el_total_de_retenciones_sin_signo()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var prov = (await (await c.PostAsJsonAsync("/proveedores",
            new { Nombre = "Ana Profesional", NifFiscal = "11111111H", Provincia = "Madrid" })).Content.ReadFromJsonAsync<IdResp>())!;
        await c.PostAsJsonAsync("/gastos", new
        {
            Concepto = "Servicios profesionales", BaseImponible = 1000m, CodigoIva = "IVA21",
            ProveedorId = prov.Id, PorcentajeIrpf = 15m, Fecha = "2026-02-10",
        });

        var cab = (await FicheroAsync(c, "/informes/modelo-190/fichero?anio=2026&justificante=1900000000777"))[0];

        Campo(cab, 108, 120).Should().Be("1900000000777");
        Campo(cab, 145, 160).Should().Be(" 000000000100000");
        Campo(cab, 161, 175).Should().Be("000000000015000");
    }
}
