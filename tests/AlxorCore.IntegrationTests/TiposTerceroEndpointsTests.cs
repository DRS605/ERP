using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Pruebas de integración del maestro de <b>tipos de tercero</b>: clasificar clientes y proveedores con
/// una lista gestionada, filtrada por ámbito.
/// </summary>
public sealed class TiposTerceroEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public TiposTerceroEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record TipoResp(Guid Id, string Nombre, string Ambito, bool Activo);

    [Fact]
    public async Task Crea_un_tipo_y_lo_lista()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var crear = await cli.PostAsJsonAsync("/tipos-tercero", new { Nombre = "Mayorista", Ambito = "Cliente" });
        crear.StatusCode.Should().Be(HttpStatusCode.Created);

        var tipos = await cli.GetFromJsonAsync<List<TipoResp>>("/tipos-tercero");
        tipos!.Should().ContainSingle(t => t.Nombre == "Mayorista" && t.Ambito == "Cliente" && t.Activo);
    }

    [Fact]
    public async Task No_admite_nombres_duplicados_sin_distinguir_mayusculas()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await cli.PostAsJsonAsync("/tipos-tercero", new { Nombre = "Minorista", Ambito = "Cliente" });

        var dup = await cli.PostAsJsonAsync("/tipos-tercero", new { Nombre = "minorista", Ambito = "Ambos" });

        dup.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task El_filtro_por_ambito_incluye_los_de_ambos()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await cli.PostAsJsonAsync("/tipos-tercero", new { Nombre = "Solo cliente", Ambito = "Cliente" });
        await cli.PostAsJsonAsync("/tipos-tercero", new { Nombre = "Solo proveedor", Ambito = "Proveedor" });
        await cli.PostAsJsonAsync("/tipos-tercero", new { Nombre = "Comun", Ambito = "Ambos" });

        var deCliente = await cli.GetFromJsonAsync<List<TipoResp>>("/tipos-tercero?ambito=Cliente");

        deCliente!.Select(t => t.Nombre).Should().Contain(new[] { "Solo cliente", "Comun" });
        deCliente.Select(t => t.Nombre).Should().NotContain("Solo proveedor");
    }

    [Fact]
    public async Task Edita_y_borra_un_tipo()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var id = (await (await cli.PostAsJsonAsync("/tipos-tercero", new { Nombre = "Temporal", Ambito = "Cliente" })).Content.ReadFromJsonAsync<TipoResp>())!.Id;

        var editar = await cli.PutAsJsonAsync($"/tipos-tercero/{id}", new { Nombre = "Definitivo", Ambito = "Ambos", Activo = false });
        editar.StatusCode.Should().Be(HttpStatusCode.OK);

        var borrar = await cli.DeleteAsync(new Uri($"/tipos-tercero/{id}", UriKind.Relative));
        borrar.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var tipos = await cli.GetFromJsonAsync<List<TipoResp>>("/tipos-tercero");
        tipos!.Should().NotContain(t => t.Id == id);
    }
}
