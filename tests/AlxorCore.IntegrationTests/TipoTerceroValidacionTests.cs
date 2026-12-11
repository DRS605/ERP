using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// El tipo (categoría) de un cliente o proveedor debe existir en el maestro de tipos de tercero y estar
/// activo para ese ámbito. Un tipo vacío sigue siendo válido (tercero sin clasificar).
/// </summary>
public sealed class TipoTerceroValidacionTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public TipoTerceroValidacionTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record TerceroResp(Guid Id, string Nombre, string? Tipo);

    [Fact]
    public async Task Un_cliente_con_tipo_inexistente_se_rechaza()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var r = await cli.PostAsJsonAsync("/clientes", new { Nombre = "Sin tipo válido", NifFiscal = "B12345674", Tipo = "Mayorista" });

        r.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Un_cliente_con_tipo_del_maestro_se_crea()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await cli.PostAsJsonAsync("/tipos-tercero", new { Nombre = "Mayorista", Ambito = "Cliente" })).StatusCode.Should().Be(HttpStatusCode.Created);

        var creado = await (await cli.PostAsJsonAsync("/clientes", new { Nombre = "ACME", NifFiscal = "B12345674", Tipo = "mayorista" }))
            .Content.ReadFromJsonAsync<TerceroResp>();

        creado!.Tipo.Should().Be("mayorista");
    }

    [Fact]
    public async Task Un_cliente_sin_tipo_se_crea()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var r = await cli.PostAsJsonAsync("/clientes", new { Nombre = "Sin clasificar", NifFiscal = "B12345674" });

        r.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Un_tipo_solo_de_proveedores_no_vale_para_un_cliente()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await cli.PostAsJsonAsync("/tipos-tercero", new { Nombre = "Acreedor", Ambito = "Proveedor" });

        var r = await cli.PostAsJsonAsync("/clientes", new { Nombre = "Mal", NifFiscal = "B12345674", Tipo = "Acreedor" });

        r.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Un_proveedor_con_tipo_del_maestro_se_crea_y_uno_inexistente_se_rechaza()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await cli.PostAsJsonAsync("/tipos-tercero", new { Nombre = "Transporte", Ambito = "Ambos" });

        var ok = await cli.PostAsJsonAsync("/proveedores", new { Nombre = "Transportes SL", NifFiscal = "B12345674", Tipo = "Transporte" });
        ok.StatusCode.Should().Be(HttpStatusCode.Created);

        var mal = await cli.PostAsJsonAsync("/proveedores", new { Nombre = "Otro", NifFiscal = "B12345675", Tipo = "Inexistente" });
        mal.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
}
