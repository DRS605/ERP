using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Pruebas de integración del parámetro de <b>longitud de código</b> de los maestros.</summary>
public sealed class ParametrosCodificacionTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public ParametrosCodificacionTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);

    private sealed record CodigoResp(string Codigo);

    private sealed record ClienteResp(Guid Id, string? Codigo);

    private sealed record ProveedorResp(Guid Id, string? Codigo);

    [Fact]
    public async Task Sin_parametro_el_codigo_no_lleva_relleno()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var siguiente = await cli.GetFromJsonAsync<CodigoResp>("/clientes/siguiente-codigo");
        siguiente!.Codigo.Should().Be("1");

        var id = (await (await cli.PostAsJsonAsync("/clientes", new { Nombre = "Cliente sin relleno", NifFiscal = "B12345674" })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        var leido = await cli.GetFromJsonAsync<ClienteResp>($"/clientes/{id}");
        leido!.Codigo.Should().Be("1");
    }

    [Fact]
    public async Task Con_longitud_7_el_codigo_de_cliente_se_rellena_con_ceros()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var resp = await cli.PutAsJsonAsync("/parametros/codificacion", new[] { new { Entidad = "cliente", Longitud = 7 } });
        resp.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var siguiente = await cli.GetFromJsonAsync<CodigoResp>("/clientes/siguiente-codigo");
        siguiente!.Codigo.Should().Be("0000001");

        var id = (await (await cli.PostAsJsonAsync("/clientes", new { Nombre = "Cliente relleno", NifFiscal = "B12345609" })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        var leido = await cli.GetFromJsonAsync<ClienteResp>($"/clientes/{id}");
        leido!.Codigo.Should().Be("0000001");

        // El siguiente, con uno ya creado, es el 2 también rellenado.
        var siguiente2 = await cli.GetFromJsonAsync<CodigoResp>("/clientes/siguiente-codigo");
        siguiente2!.Codigo.Should().Be("0000002");
    }

    [Fact]
    public async Task La_longitud_es_independiente_por_maestro()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await cli.PutAsJsonAsync("/parametros/codificacion", new[]
        {
            new { Entidad = "cliente", Longitud = 4 },
            new { Entidad = "proveedor", Longitud = 6 },
        });

        var idC = (await (await cli.PostAsJsonAsync("/clientes", new { Nombre = "C", NifFiscal = "B12345674" })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        (await cli.GetFromJsonAsync<ClienteResp>($"/clientes/{idC}"))!.Codigo.Should().Be("0001");

        var idP = (await (await cli.PostAsJsonAsync("/proveedores", new { Nombre = "P", NifFiscal = "B12345609" })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        (await cli.GetFromJsonAsync<ProveedorResp>($"/proveedores/{idP}"))!.Codigo.Should().Be("000001");
    }

    [Fact]
    public async Task Listar_devuelve_siempre_todas_las_entidades()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var lista = await cli.GetFromJsonAsync<List<ParametroResp>>("/parametros/codificacion");
        lista!.Select(p => p.Entidad).Should().BeEquivalentTo(new[] { "cliente", "proveedor", "agricultor", "comercial" });
        lista.Should().OnlyContain(p => p.Longitud == 0);
    }

    [Fact]
    public async Task Longitud_fuera_de_rango_devuelve_400()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var resp = await cli.PutAsJsonAsync("/parametros/codificacion", new[] { new { Entidad = "cliente", Longitud = 25 } });
        resp.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task El_prefijo_se_antepone_al_codigo()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var resp = await cli.PutAsJsonAsync("/parametros/codificacion", new[] { new { Entidad = "cliente", Longitud = 5, Prefijo = "cli" } });
        resp.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var siguiente = await cli.GetFromJsonAsync<CodigoResp>("/clientes/siguiente-codigo");
        siguiente!.Codigo.Should().Be("CLI00001");

        var id = (await (await cli.PostAsJsonAsync("/clientes", new { Nombre = "Cliente prefijo", NifFiscal = "B12345674" })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        (await cli.GetFromJsonAsync<ClienteResp>($"/clientes/{id}"))!.Codigo.Should().Be("CLI00001");
    }

    [Fact]
    public async Task Listar_incluye_el_prefijo_configurado()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await cli.PutAsJsonAsync("/parametros/codificacion", new[] { new { Entidad = "proveedor", Longitud = 4, Prefijo = "PRV" } });

        var lista = await cli.GetFromJsonAsync<List<ParametroResp>>("/parametros/codificacion");
        lista!.Single(p => p.Entidad == "proveedor").Prefijo.Should().Be("PRV");
        lista.Single(p => p.Entidad == "cliente").Prefijo.Should().BeEmpty();
    }

    [Fact]
    public async Task Prefijo_mas_longitud_mayor_que_doce_devuelve_400()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var resp = await cli.PutAsJsonAsync("/parametros/codificacion", new[] { new { Entidad = "cliente", Longitud = 10, Prefijo = "CLIE" } });
        resp.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    private sealed record ParametroResp(string Entidad, int Longitud, string Prefijo);
}
