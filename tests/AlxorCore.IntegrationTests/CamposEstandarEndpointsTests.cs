using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Pruebas de integración de los <b>campos de serie obligatorios</b>: una empresa marca obligatorio un
/// campo que ya trae la ficha (p. ej. el NIF del cliente) y el guardado se valida en el servidor.
/// </summary>
public sealed class CamposEstandarEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public CamposEstandarEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record EstandarResp(string Clave, string Etiqueta, bool Obligatorio);

    [Fact]
    public async Task Lista_los_campos_de_serie_de_una_entidad_opcionales_por_defecto()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var campos = await cli.GetFromJsonAsync<List<EstandarResp>>("/personalizacion/estandar?entidad=cliente");

        campos.Should().NotBeNull();
        campos!.Should().Contain(c => c.Clave == "nif");
        campos.Should().OnlyContain(c => c.Obligatorio == false);
    }

    [Fact]
    public async Task Marcar_obligatorio_un_campo_de_serie_se_refleja_al_listar()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var marcar = await cli.PutAsJsonAsync("/personalizacion/estandar", new { Entidad = "cliente", Clave = "nif", Obligatorio = true });
        marcar.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var campos = await cli.GetFromJsonAsync<List<EstandarResp>>("/personalizacion/estandar?entidad=cliente");
        campos!.Should().Contain(c => c.Clave == "nif" && c.Obligatorio);
    }

    [Fact]
    public async Task Un_campo_de_serie_inventado_no_se_puede_marcar()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var r = await cli.PutAsJsonAsync("/personalizacion/estandar", new { Entidad = "cliente", Clave = "inventado", Obligatorio = true });

        r.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Con_el_NIF_obligatorio_no_se_crea_un_cliente_sin_NIF()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await cli.PutAsJsonAsync("/personalizacion/estandar", new { Entidad = "cliente", Clave = "nif", Obligatorio = true });

        var sinNif = await cli.PostAsJsonAsync("/clientes", new { Nombre = "Cliente sin NIF" });
        sinNif.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var conNif = await cli.PostAsJsonAsync("/clientes", new { Nombre = "Cliente con NIF", NifFiscal = "B12345674" });
        conNif.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task La_obligatoriedad_de_serie_esta_aislada_por_empresa()
    {
        var (empresaA, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await empresaA.PutAsJsonAsync("/personalizacion/estandar", new { Entidad = "cliente", Clave = "nif", Obligatorio = true });

        var (empresaB, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var sinNif = await empresaB.PostAsJsonAsync("/clientes", new { Nombre = "Cliente B sin NIF" });

        sinNif.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Con_el_codigo_obligatorio_no_se_crea_una_familia_sin_codigo()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await cli.PutAsJsonAsync("/personalizacion/estandar", new { Entidad = "familia", Clave = "codigo", Obligatorio = true });

        var sinCodigo = await cli.PostAsJsonAsync("/familias", new { Nombre = "Bebidas" });
        sinCodigo.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var conCodigo = await cli.PostAsJsonAsync("/familias", new { Nombre = "Bebidas", Codigo = "BEB" });
        conCodigo.StatusCode.Should().Be(HttpStatusCode.Created);
    }
}
