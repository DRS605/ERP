using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Pruebas de integración del registro de <b>ajustes</b> (catálogo tipado + resolución grupo/empresa).</summary>
public sealed class AjustesTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public AjustesTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record AjusteResp(
        string Clave,
        string Seccion,
        string Tipo,
        string Descripcion,
        string ValorPorDefecto,
        string? ValorGrupo,
        string? ValorEmpresa,
        string ValorEfectivo);

    [Fact]
    public async Task Listar_devuelve_el_catalogo_con_valores_por_defecto()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var lista = await cli.GetFromJsonAsync<List<AjusteResp>>("/parametros/ajustes");

        lista!.Should().Contain(a => a.Clave == "decimales.precios");
        lista.Should().Contain(a => a.Clave == "divisa.funcional" && a.ValorEfectivo == "EUR");
        lista.Should().OnlyContain(a => a.ValorGrupo == null && a.ValorEmpresa == null);
    }

    [Fact]
    public async Task Guardar_en_grupo_fija_el_valor_efectivo()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var resp = await cli.PutAsJsonAsync("/parametros/ajustes", new[]
        {
            new { Clave = "divisa.funcional", Ambito = "grupo", Valor = "USD" },
        });
        resp.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var lista = await cli.GetFromJsonAsync<List<AjusteResp>>("/parametros/ajustes");
        var divisa = lista!.Single(a => a.Clave == "divisa.funcional");
        divisa.ValorGrupo.Should().Be("USD");
        divisa.ValorEmpresa.Should().BeNull();
        divisa.ValorEfectivo.Should().Be("USD");
    }

    [Fact]
    public async Task El_override_de_empresa_prevalece_sobre_el_de_grupo()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        await cli.PutAsJsonAsync("/parametros/ajustes", new[]
        {
            new { Clave = "decimales.precios", Ambito = "grupo", Valor = "2" },
            new { Clave = "decimales.precios", Ambito = "empresa", Valor = "4" },
        });

        var lista = await cli.GetFromJsonAsync<List<AjusteResp>>("/parametros/ajustes");
        var dec = lista!.Single(a => a.Clave == "decimales.precios");
        dec.ValorGrupo.Should().Be("2");
        dec.ValorEmpresa.Should().Be("4");
        dec.ValorEfectivo.Should().Be("4");
    }

    [Fact]
    public async Task Eliminar_el_override_de_empresa_revierte_al_valor_de_grupo()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        await cli.PutAsJsonAsync("/parametros/ajustes", new[]
        {
            new { Clave = "decimales.cantidades", Ambito = "grupo", Valor = "2" },
            new { Clave = "decimales.cantidades", Ambito = "empresa", Valor = "3" },
        });

        var borrado = await cli.DeleteAsync("/parametros/ajustes/empresa/decimales.cantidades");
        borrado.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var lista = await cli.GetFromJsonAsync<List<AjusteResp>>("/parametros/ajustes");
        var dec = lista!.Single(a => a.Clave == "decimales.cantidades");
        dec.ValorEmpresa.Should().BeNull();
        dec.ValorGrupo.Should().Be("2");
        dec.ValorEfectivo.Should().Be("2");
    }

    [Fact]
    public async Task Clave_desconocida_devuelve_400()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var resp = await cli.PutAsJsonAsync("/parametros/ajustes", new[]
        {
            new { Clave = "no.existe", Ambito = "grupo", Valor = "x" },
        });
        resp.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Valor_no_entero_para_un_ajuste_entero_devuelve_400()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var resp = await cli.PutAsJsonAsync("/parametros/ajustes", new[]
        {
            new { Clave = "decimales.precios", Ambito = "grupo", Valor = "abc" },
        });
        resp.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Ambito_invalido_devuelve_400()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var resp = await cli.PutAsJsonAsync("/parametros/ajustes", new[]
        {
            new { Clave = "divisa.funcional", Ambito = "mundial", Valor = "USD" },
        });
        resp.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
}
