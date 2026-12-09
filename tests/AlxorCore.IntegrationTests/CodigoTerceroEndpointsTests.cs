using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Pruebas de integración del <b>código de tercero</b>: cada cliente/proveedor tiene un código único por
/// grupo, que se autonumera si no se indica, es editable y se puede buscar.
/// </summary>
public sealed class CodigoTerceroEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public CodigoTerceroEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record ClienteResp(Guid Id, string Nombre, string? Codigo);
    private sealed record ProveedorResp(Guid Id, string Nombre, string? Codigo);
    private sealed record Pagina(List<ClienteResp> Elementos, int Total);

    [Fact]
    public async Task Los_clientes_se_autonumeran_correlativamente()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var uno = await (await cli.PostAsJsonAsync("/clientes", new { Nombre = "Primero" })).Content.ReadFromJsonAsync<ClienteResp>();
        var dos = await (await cli.PostAsJsonAsync("/clientes", new { Nombre = "Segundo" })).Content.ReadFromJsonAsync<ClienteResp>();

        uno!.Codigo.Should().Be("1");
        dos!.Codigo.Should().Be("2");
    }

    [Fact]
    public async Task Un_codigo_explicito_se_respeta_y_se_normaliza()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var c = await (await cli.PostAsJsonAsync("/clientes", new { Nombre = "Con código", Codigo = "0100" })).Content.ReadFromJsonAsync<ClienteResp>();

        c!.Codigo.Should().Be("100");
    }

    [Fact]
    public async Task No_se_puede_repetir_el_codigo_en_el_grupo()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await cli.PostAsJsonAsync("/clientes", new { Nombre = "Dueño del 55", Codigo = "55" });

        var repetido = await cli.PostAsJsonAsync("/clientes", new { Nombre = "Intruso", Codigo = "55" });

        repetido.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Se_puede_buscar_un_cliente_por_su_codigo()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await cli.PostAsJsonAsync("/clientes", new { Nombre = "Buscable", Codigo = "7742" });

        var pagina = await cli.GetFromJsonAsync<Pagina>("/clientes/buscar?texto=7742");

        pagina!.Elementos.Should().ContainSingle(c => c.Codigo == "7742" && c.Nombre == "Buscable");
    }

    [Fact]
    public async Task Los_proveedores_tambien_se_autonumeran()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var uno = await (await cli.PostAsJsonAsync("/proveedores", new { Nombre = "Prov Uno" })).Content.ReadFromJsonAsync<ProveedorResp>();
        var dos = await (await cli.PostAsJsonAsync("/proveedores", new { Nombre = "Prov Dos" })).Content.ReadFromJsonAsync<ProveedorResp>();

        uno!.Codigo.Should().Be("1");
        dos!.Codigo.Should().Be("2");
    }
}
