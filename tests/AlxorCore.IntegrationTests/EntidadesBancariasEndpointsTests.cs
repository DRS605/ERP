using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Maestro de entidades bancarias (T7e1): del grupo, sembrado con la lista estándar la primera vez, con entidades propias
/// (cajas que faltan, bancos extranjeros). Lo que diga el maestro es lo que proponen la pestaña Bancos, la comprobación
/// de IBAN y las cuentas propias; las estándar no se borran, se dan de baja o se restablecen.
/// </summary>
public sealed class EntidadesBancariasEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    // IBAN con CCC y dígitos de control correctos.
    private const string CajaRural = "ES3830010099762712345678";
    private const string CajaRuralPropia = "ES2330010099732798765432";
    private const string Caixa = "ES9121000418450200051332";
    private const string Commerzbank = "DE89370400440532013000";

    private readonly FabricaApiPruebas _fabrica;

    public EntidadesBancariasEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record EntidadResp(Guid Id, string Pais, string PaisNombre, string? Codigo, string Nombre, string? Bic, string? Telefono,
        string? Email, string? Web, string? Notas, bool Activa, bool Estandar, bool CambiadaRespectoDeLaLista, string? NombreEstandar,
        string? BicEstandar, int Cuentas);
    private sealed record ComprobacionResp(bool Valido, string? Pais, string? Entidad, string? Bic);
    private sealed record FichaResp(Guid Id, Guid? SujetoId);
    private sealed record CuentaResp(Guid Id, string Iban, string? Bic, string? Entidad);
    private sealed record BancosResp(Guid SujetoId, List<CuentaResp> Cuentas);
    private sealed record RolResp(string Rol, Guid Id, string Nombre);
    private sealed record CuentaEnEntidadResp(Guid CuentaId, Guid SujetoId, string Sujeto, string? Nif, string Iban, bool Activa, List<RolResp> Fichas);
    private sealed record PropiaResp(Guid Id, string Alias, string Iban, string? Banco, bool Activa);
    private sealed record UsoResp(List<CuentaEnEntidadResp> Terceros, List<PropiaResp> Propias);
    private sealed record CuentaPropiaResp(Guid Id, string? Bic, string? Banco);
    private sealed record ProblemaResp(string? Title, string? Codigo);

    private static async Task<List<EntidadResp>> ListarAsync(HttpClient c, bool soloActivas = false) =>
        (await c.GetFromJsonAsync<List<EntidadResp>>($"/entidades-bancarias?soloActivas={soloActivas.ToString().ToLowerInvariant()}"))!;

    private static async Task<EntidadResp> CrearAsync(HttpClient c, object datos)
    {
        var r = await c.PostAsJsonAsync("/entidades-bancarias", datos);
        r.StatusCode.Should().Be(HttpStatusCode.Created, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<EntidadResp>())!;
    }

    private static async Task<FichaResp> CrearClienteAsync(HttpClient c, string nombre, string nif)
    {
        var r = await c.PostAsJsonAsync("/clientes", new { Nombre = nombre, NifFiscal = nif });
        r.StatusCode.Should().Be(HttpStatusCode.Created, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<FichaResp>())!;
    }

    private static async Task<ProblemaResp> ProblemaAsync(HttpResponseMessage r, HttpStatusCode esperado)
    {
        r.StatusCode.Should().Be(esperado, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<ProblemaResp>())!;
    }

    [Fact]
    public async Task La_primera_lectura_siembra_la_lista_estandar_una_sola_vez()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var primera = await ListarAsync(c);
        primera.Should().NotBeEmpty();
        var caixa = primera.Single(e => e.Pais == "ES" && e.Codigo == "2100");
        caixa.Nombre.Should().Be("CaixaBank");
        caixa.Bic.Should().Be("CAIXESBBXXX");
        caixa.Estandar.Should().BeTrue();
        caixa.Activa.Should().BeTrue();
        caixa.CambiadaRespectoDeLaLista.Should().BeFalse();
        caixa.PaisNombre.Should().Be("España");

        var segunda = await ListarAsync(c);
        segunda.Should().HaveCount(primera.Count);
        segunda.Where(e => e.Codigo == "2100").Should().ContainSingle();
        (await c.GetFromJsonAsync<EntidadResp>($"/entidades-bancarias/{caixa.Id}"))!.Nombre.Should().Be("CaixaBank");
    }

    [Fact]
    public async Task Una_entidad_propia_la_proponen_la_comprobacion_de_iban_y_la_pestana_bancos()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await c.GetFromJsonAsync<ComprobacionResp>($"/comprobar-iban?iban={CajaRural}"))!.Entidad.Should().BeNull("3001 no está en la lista estándar");

        var caja = await CrearAsync(c, new
        {
            Codigo = "3001", Nombre = "Caja Rural de Almendralejo", Bic = "bcoeesmm001", Telefono = "924 670 000",
            Email = "oficina@cajaalmendralejo.es", Web = "www.cajaalmendralejo.es", Notas = "Gestor: Ana",
        });
        caja.Pais.Should().Be("ES", "sin país es España");
        caja.Bic.Should().Be("BCOEESMM001");
        caja.Estandar.Should().BeFalse();
        caja.Email.Should().Be("oficina@cajaalmendralejo.es");

        var comprobada = (await c.GetFromJsonAsync<ComprobacionResp>($"/comprobar-iban?iban={CajaRural}"))!;
        comprobada.Valido.Should().BeTrue();
        comprobada.Entidad.Should().Be("Caja Rural de Almendralejo");
        comprobada.Bic.Should().Be("BCOEESMM001");

        var cli = await CrearClienteAsync(c, "Olivarera del Guadiana SC", "F06012348");
        var r = await c.PutAsJsonAsync($"/sujetos/{cli.SujetoId}/bancos", new { Cuentas = new object[] { new { Iban = CajaRural } } });
        r.StatusCode.Should().Be(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());
        var cuenta = (await r.Content.ReadFromJsonAsync<BancosResp>())!.Cuentas.Single();
        cuenta.Entidad.Should().Be("Caja Rural de Almendralejo");
        cuenta.Bic.Should().Be("BCOEESMM001");

        (await ListarAsync(c)).Single(e => e.Id == caja.Id).Cuentas.Should().Be(1);
    }

    [Fact]
    public async Task Un_banco_extranjero_con_su_codigo_del_iban()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var commerz = await CrearAsync(c, new { Pais = "de", Codigo = "37040044", Nombre = "Commerzbank Köln", Bic = "COBADEFFXXX" });
        commerz.Pais.Should().Be("DE");
        commerz.PaisNombre.Should().Be("Alemania");

        var comprobada = (await c.GetFromJsonAsync<ComprobacionResp>($"/comprobar-iban?iban={Commerzbank}"))!;
        comprobada.Entidad.Should().Be("Commerzbank Köln");
        comprobada.Bic.Should().Be("COBADEFFXXX");

        // En Alemania el código son 8 cifras; un BIC de otro país no vale.
        (await ProblemaAsync(await c.PostAsJsonAsync("/entidades-bancarias", new { Pais = "DE", Codigo = "3704", Nombre = "Corto" }), HttpStatusCode.BadRequest))
            .Title.Should().Contain("8 cifras");
        (await ProblemaAsync(await c.PostAsJsonAsync("/entidades-bancarias", new { Pais = "DE", Codigo = "10070000", Nombre = "Deutsche Bank", Bic = "CAIXESBBXXX" }), HttpStatusCode.BadRequest))
            .Codigo.Should().Be("entidad_bancaria.bic_otro_pais");
    }

    [Fact]
    public async Task No_se_repite_el_codigo_en_el_pais()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await CrearAsync(c, new { Codigo = "3001", Nombre = "Caja Rural de Almendralejo" });

        (await ProblemaAsync(await c.PostAsJsonAsync("/entidades-bancarias", new { Codigo = "3001", Nombre = "Otra" }), HttpStatusCode.Conflict))
            .Codigo.Should().Be("entidad_bancaria.duplicada");
        // Con una estándar (sembrada antes de comprobar) tampoco.
        (await ProblemaAsync(await c.PostAsJsonAsync("/entidades-bancarias", new { Codigo = "2100", Nombre = "Otra Caixa" }), HttpStatusCode.Conflict))
            .Codigo.Should().Be("entidad_bancaria.duplicada");
        // El mismo código en otro país es otra entidad.
        await CrearAsync(c, new { Pais = "PT", Codigo = "3001", Nombre = "Banco de Lisboa" });
    }

    [Fact]
    public async Task Una_estandar_se_edita_se_restablece_y_no_cambia_de_codigo()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var caixa = (await ListarAsync(c)).Single(e => e.Pais == "ES" && e.Codigo == "2100");

        var r = await c.PutAsJsonAsync($"/entidades-bancarias/{caixa.Id}", new { Nombre = "CaixaBank (oficina Mérida)", Telefono = "924 000 111" });
        r.StatusCode.Should().Be(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());
        var editada = (await r.Content.ReadFromJsonAsync<EntidadResp>())!;
        editada.Nombre.Should().Be("CaixaBank (oficina Mérida)");
        editada.Telefono.Should().Be("924 000 111");
        editada.Bic.Should().Be("CAIXESBBXXX", "un PUT solo cambia lo que trae");
        editada.CambiadaRespectoDeLaLista.Should().BeTrue();
        editada.NombreEstandar.Should().Be("CaixaBank");
        (await c.GetFromJsonAsync<ComprobacionResp>($"/comprobar-iban?iban={Caixa}"))!.Entidad.Should().Be("CaixaBank (oficina Mérida)");

        (await ProblemaAsync(await c.PutAsJsonAsync($"/entidades-bancarias/{caixa.Id}", new { Codigo = "2101" }), HttpStatusCode.BadRequest))
            .Codigo.Should().Be("entidad_bancaria.codigo_estandar");

        var restablecer = await c.PostAsync(new Uri($"/entidades-bancarias/{caixa.Id}/restablecer", UriKind.Relative), content: null);
        restablecer.StatusCode.Should().Be(HttpStatusCode.OK, await restablecer.Content.ReadAsStringAsync());
        var restablecida = (await restablecer.Content.ReadFromJsonAsync<EntidadResp>())!;
        restablecida.Nombre.Should().Be("CaixaBank");
        restablecida.CambiadaRespectoDeLaLista.Should().BeFalse();
        restablecida.Telefono.Should().Be("924 000 111", "restablecer no toca el contacto");
    }

    [Fact]
    public async Task Una_entidad_de_baja_deja_de_proponerse()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var caixa = (await ListarAsync(c)).Single(e => e.Pais == "ES" && e.Codigo == "2100");

        var r = await c.PutAsJsonAsync($"/entidades-bancarias/{caixa.Id}", new { Activa = false });
        r.StatusCode.Should().Be(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());

        (await ListarAsync(c, soloActivas: true)).Should().NotContain(e => e.Id == caixa.Id);
        var comprobada = (await c.GetFromJsonAsync<ComprobacionResp>($"/comprobar-iban?iban={Caixa}"))!;
        comprobada.Valido.Should().BeTrue();
        comprobada.Entidad.Should().BeNull();
        comprobada.Bic.Should().BeNull();
    }

    [Fact]
    public async Task Las_estandar_y_las_que_tienen_cuentas_no_se_eliminan()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var caixa = (await ListarAsync(c)).Single(e => e.Pais == "ES" && e.Codigo == "2100");
        (await ProblemaAsync(await c.DeleteAsync(new Uri($"/entidades-bancarias/{caixa.Id}", UriKind.Relative)), HttpStatusCode.Conflict))
            .Codigo.Should().Be("entidad_bancaria.estandar");

        var caja = await CrearAsync(c, new { Codigo = "3001", Nombre = "Caja Rural de Almendralejo" });
        var cli = await CrearClienteAsync(c, "Bodegas Tierra de Barros SL", "B06123459");
        (await c.PutAsJsonAsync($"/sujetos/{cli.SujetoId}/bancos", new { Cuentas = new object[] { new { Iban = CajaRural } } })).EnsureSuccessStatusCode();
        var enUso = await ProblemaAsync(await c.DeleteAsync(new Uri($"/entidades-bancarias/{caja.Id}", UriKind.Relative)), HttpStatusCode.Conflict);
        enUso.Codigo.Should().Be("entidad_bancaria.en_uso");
        enUso.Title.Should().Contain("1 cuenta de un tercero");

        var libre = await CrearAsync(c, new { Pais = "FR", Codigo = "30004", Nombre = "BNP Paribas" });
        (await c.DeleteAsync(new Uri($"/entidades-bancarias/{libre.Id}", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await c.GetAsync(new Uri($"/entidades-bancarias/{libre.Id}", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task El_uso_lista_las_cuentas_de_terceros_con_sus_fichas_y_las_propias()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var caja = await CrearAsync(c, new { Codigo = "3001", Nombre = "Caja Rural de Almendralejo", Bic = "BCOEESMM001" });
        var cli = await CrearClienteAsync(c, "Olivarera del Guadiana SC", "F06012348");
        (await c.PutAsJsonAsync($"/sujetos/{cli.SujetoId}/bancos", new { Cuentas = new object[] { new { Iban = CajaRural } } })).EnsureSuccessStatusCode();

        var propia = await c.PostAsJsonAsync("/tesoreria/cuentas-bancarias", new { Alias = "Caja Rural", Iban = CajaRuralPropia });
        propia.StatusCode.Should().Be(HttpStatusCode.Created, await propia.Content.ReadAsStringAsync());
        var cuentaPropia = (await propia.Content.ReadFromJsonAsync<CuentaPropiaResp>())!;
        cuentaPropia.Banco.Should().Be("Caja Rural de Almendralejo", "la cuenta propia también toma la entidad del maestro");
        cuentaPropia.Bic.Should().Be("BCOEESMM001");

        var uso = (await c.GetFromJsonAsync<UsoResp>($"/entidades-bancarias/{caja.Id}/uso"))!;
        var tercero = uso.Terceros.Should().ContainSingle().Subject;
        tercero.Sujeto.Should().Be("Olivarera del Guadiana SC");
        tercero.Nif.Should().Be("F06012348");
        tercero.Iban.Should().Be("ES38 3001 0099 7627 1234 5678", "se lee formateado");
        tercero.Fichas.Should().ContainSingle(f => f.Rol == "cliente" && f.Id == cli.Id);
        uso.Propias.Should().ContainSingle(p => p.Id == cuentaPropia.Id && p.Alias == "Caja Rural" && p.Iban.Replace(" ", "", StringComparison.Ordinal) == CajaRuralPropia);

        // Otra entidad no ve esas cuentas.
        var caixa = (await ListarAsync(c)).Single(e => e.Pais == "ES" && e.Codigo == "2100");
        var usoCaixa = (await c.GetFromJsonAsync<UsoResp>($"/entidades-bancarias/{caixa.Id}/uso"))!;
        usoCaixa.Terceros.Should().BeEmpty();
        usoCaixa.Propias.Should().BeEmpty();
    }

    [Fact]
    public async Task El_maestro_es_de_cada_grupo()
    {
        var (a, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (b, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var caja = await CrearAsync(a, new { Codigo = "3001", Nombre = "Caja Rural de Almendralejo" });

        (await ListarAsync(b)).Should().NotContain(e => e.Codigo == "3001" && e.Pais == "ES");
        (await b.GetAsync(new Uri($"/entidades-bancarias/{caja.Id}", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await b.GetFromJsonAsync<ComprobacionResp>($"/comprobar-iban?iban={CajaRural}"))!.Entidad.Should().BeNull();
    }
}
