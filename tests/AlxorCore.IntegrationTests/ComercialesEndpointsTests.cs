using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Pruebas de integración del maestro de <b>comerciales/agentes</b> y de su asignación a los clientes.
/// </summary>
public sealed class ComercialesEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public ComercialesEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record ComercialResp(Guid Id, string? Codigo, string Nombre, string? Email, decimal ComisionPorcentaje, bool Activo);

    private sealed record ClienteResp(Guid Id, string Nombre, Guid? ComercialId);

    [Fact]
    public async Task Crea_un_comercial_y_lo_lista()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var crear = await cli.PostAsJsonAsync("/comerciales", new { Nombre = "Juan Ruiz", Email = "juan@demo.es", ComisionPorcentaje = 5m });
        crear.StatusCode.Should().Be(HttpStatusCode.Created);

        var lista = await cli.GetFromJsonAsync<List<ComercialResp>>("/comerciales");
        lista!.Should().ContainSingle(c => c.Nombre == "Juan Ruiz" && c.Email == "juan@demo.es" && c.ComisionPorcentaje == 5m && c.Activo);
    }

    [Fact]
    public async Task Dos_comerciales_pueden_llamarse_igual_y_los_distingue_el_codigo()
    {
        // Como en clientes y proveedores, lo que identifica al comercial es su código (dos personas pueden llamarse igual).
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await cli.PostAsJsonAsync("/comerciales", new { Nombre = "Marta Gil", ComisionPorcentaje = 3m });

        var otra = await cli.PostAsJsonAsync("/comerciales", new { Nombre = "marta gil", ComisionPorcentaje = 4m });

        otra.StatusCode.Should().Be(HttpStatusCode.Created);
        var lista = await cli.GetFromJsonAsync<List<ComercialResp>>("/comerciales");
        lista!.Where(c => c.Nombre.Equals("marta gil", StringComparison.OrdinalIgnoreCase)).Select(c => c.Codigo).Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public async Task Rechaza_una_comision_fuera_de_rango()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var r = await cli.PostAsJsonAsync("/comerciales", new { Nombre = "Fuera", ComisionPorcentaje = 150m });

        r.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task El_filtro_solo_activos_excluye_los_inactivos()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var id = (await (await cli.PostAsJsonAsync("/comerciales", new { Nombre = "Baja", ComisionPorcentaje = 2m })).Content.ReadFromJsonAsync<ComercialResp>())!.Id;
        await cli.PutAsJsonAsync($"/comerciales/{id}", new { Nombre = "Baja", Email = (string?)null, ComisionPorcentaje = 2m, Activo = false });

        var activos = await cli.GetFromJsonAsync<List<ComercialResp>>("/comerciales?soloActivos=true");

        activos!.Should().NotContain(c => c.Id == id);
    }

    [Fact]
    public async Task Edita_y_borra_un_comercial()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var id = (await (await cli.PostAsJsonAsync("/comerciales", new { Nombre = "Temporal", ComisionPorcentaje = 1m })).Content.ReadFromJsonAsync<ComercialResp>())!.Id;

        var editar = await cli.PutAsJsonAsync($"/comerciales/{id}", new { Nombre = "Definitivo", Email = "def@demo.es", ComisionPorcentaje = 8m, Activo = true });
        editar.StatusCode.Should().Be(HttpStatusCode.OK);

        var borrar = await cli.DeleteAsync(new Uri($"/comerciales/{id}", UriKind.Relative));
        borrar.StatusCode.Should().Be(HttpStatusCode.OK);

        var lista = await cli.GetFromJsonAsync<List<ComercialResp>>("/comerciales");
        lista!.Should().NotContain(c => c.Id == id);
    }

    [Fact]
    public async Task Asigna_un_comercial_a_un_cliente()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var comercialId = (await (await cli.PostAsJsonAsync("/comerciales", new { Nombre = "Agente", ComisionPorcentaje = 6m })).Content.ReadFromJsonAsync<ComercialResp>())!.Id;

        var cliente = await (await cli.PostAsJsonAsync("/clientes", new { Nombre = "Con agente", ComercialId = comercialId })).Content.ReadFromJsonAsync<ClienteResp>();

        var guardado = await cli.GetFromJsonAsync<ClienteResp>($"/clientes/{cliente!.Id}");
        guardado!.ComercialId.Should().Be(comercialId);
    }
}
