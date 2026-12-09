using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Pruebas de integración de Sujetos (identidad fiscal raíz) y vinculación de roles.</summary>
public sealed class SujetosEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public SujetosEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record SujetoDto(Guid Id, string Tipo, string TipoIdentificador, string? Identificador, string Nombre,
        string NombreCompleto, bool EsIntracomunitario, bool Activo, bool EsCliente, bool EsProveedor);
    private sealed record ResolverResp(SujetoDto Sujeto, bool Creado);
    private sealed record Pagina(List<SujetoDto> Elementos, int Total);
    private sealed record IdDto(Guid Id);

    [Fact]
    public async Task Crear_sujeto_normaliza_identificador_y_queda_activo()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var crear = await cliente.PostAsJsonAsync("/sujetos", new
        {
            Tipo = "Juridica",
            TipoIdentificador = "Nif",
            Identificador = " b-1234 5674 ",
            Nombre = "Cliente SL",
        });
        crear.StatusCode.Should().Be(HttpStatusCode.Created);
        var sujeto = await crear.Content.ReadFromJsonAsync<SujetoDto>();
        sujeto!.Identificador.Should().Be("B12345674");
        sujeto.Activo.Should().BeTrue();
        sujeto.NombreCompleto.Should().Be("Cliente SL");
    }

    [Fact]
    public async Task Resolver_reutiliza_el_sujeto_existente_por_identificador()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var primero = await (await cliente.PostAsJsonAsync("/sujetos", new { Tipo = "Juridica", TipoIdentificador = "Nif", Identificador = "B12345674", Nombre = "ACME SL" })).Content.ReadFromJsonAsync<SujetoDto>();

        var resolver = await cliente.PostAsJsonAsync("/sujetos/resolver", new { Tipo = "Juridica", TipoIdentificador = "Nif", Identificador = "B-12.345.674", Nombre = "ACME duplicado" });
        resolver.StatusCode.Should().Be(HttpStatusCode.OK);
        var resp = await resolver.Content.ReadFromJsonAsync<ResolverResp>();

        resp!.Creado.Should().BeFalse();
        resp.Sujeto.Id.Should().Be(primero!.Id);
    }

    [Fact]
    public async Task Crear_sujeto_con_identificador_duplicado_devuelve_409()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await cliente.PostAsJsonAsync("/sujetos", new { Tipo = "Juridica", TipoIdentificador = "Nif", Identificador = "B99999999", Nombre = "Uno SL" });

        var segundo = await cliente.PostAsJsonAsync("/sujetos", new { Tipo = "Juridica", TipoIdentificador = "Nif", Identificador = "B99999999", Nombre = "Dos SL" });
        segundo.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Vincular_un_cliente_marca_el_rol_en_el_sujeto()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var sujeto = await (await cliente.PostAsJsonAsync("/sujetos", new { Tipo = "Juridica", TipoIdentificador = "Nif", Identificador = "B11111111", Nombre = "Bodega del Sol SL" })).Content.ReadFromJsonAsync<SujetoDto>();
        var clienteCreado = await (await cliente.PostAsJsonAsync("/clientes", new { Nombre = "Bodega del Sol SL", NifFiscal = "B11111111" })).Content.ReadFromJsonAsync<IdDto>();

        var vincular = await cliente.PostAsJsonAsync($"/clientes/{clienteCreado!.Id}/sujeto", new { SujetoId = sujeto!.Id });
        vincular.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var obtenido = await cliente.GetFromJsonAsync<SujetoDto>($"/sujetos/{sujeto.Id}");
        obtenido!.EsCliente.Should().BeTrue();
        obtenido.EsProveedor.Should().BeFalse();
    }

    [Fact]
    public async Task Mismo_sujeto_puede_ser_cliente_y_proveedor()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var sujeto = await (await cliente.PostAsJsonAsync("/sujetos", new { Tipo = "Juridica", TipoIdentificador = "Nif", Identificador = "B22222222", Nombre = "Mixta SL" })).Content.ReadFromJsonAsync<SujetoDto>();
        var cli = await (await cliente.PostAsJsonAsync("/clientes", new { Nombre = "Mixta SL", NifFiscal = "B22222222" })).Content.ReadFromJsonAsync<IdDto>();
        var prov = await (await cliente.PostAsJsonAsync("/proveedores", new { Nombre = "Mixta SL", NifFiscal = "B22222222" })).Content.ReadFromJsonAsync<IdDto>();

        await cliente.PostAsJsonAsync($"/clientes/{cli!.Id}/sujeto", new { SujetoId = sujeto!.Id });
        await cliente.PostAsJsonAsync($"/proveedores/{prov!.Id}/sujeto", new { SujetoId = sujeto.Id });

        var obtenido = await cliente.GetFromJsonAsync<SujetoDto>($"/sujetos/{sujeto.Id}");
        obtenido!.EsCliente.Should().BeTrue();
        obtenido.EsProveedor.Should().BeTrue();
    }

    [Fact]
    public async Task Buscar_sujetos_por_identificador()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await cliente.PostAsJsonAsync("/sujetos", new { Tipo = "Juridica", TipoIdentificador = "Nif", Identificador = "B33333333", Nombre = "Buscable SL" });

        var pagina = await cliente.GetFromJsonAsync<Pagina>("/sujetos?texto=B33333333");
        pagina!.Elementos.Should().ContainSingle(s => s.Identificador == "B33333333");
    }

    [Fact]
    public async Task Los_sujetos_estan_aislados_por_grupo()
    {
        var (a, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await a.PostAsJsonAsync("/sujetos", new { Tipo = "Juridica", TipoIdentificador = "Nif", Identificador = "B44444444", Nombre = "Sujeto de A" });
        var (b, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var paginaB = await b.GetFromJsonAsync<Pagina>("/sujetos?texto=B44444444");
        paginaB!.Elementos.Should().BeEmpty();
    }
}
