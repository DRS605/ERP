using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Pruebas de integración del maestro de <b>transportistas</b> y su asignación habitual al cliente.</summary>
public sealed class TransportistasEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public TransportistasEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record TransportistaResp(Guid Id, string Nombre, string? Codigo, string? NifFiscal, string? Telefono, string? Email, bool Activo);

    private sealed record ClienteResp(Guid Id, string Nombre, Guid? TransportistaHabitualId);

    [Fact]
    public async Task Crea_un_transportista_y_lo_lista()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var crear = await cli.PostAsJsonAsync("/transportistas", new { Nombre = "SEUR", Codigo = "SEUR", Telefono = "900100200" });
        crear.StatusCode.Should().Be(HttpStatusCode.Created);

        var lista = await cli.GetFromJsonAsync<List<TransportistaResp>>("/transportistas");
        lista!.Should().ContainSingle(t => t.Nombre == "SEUR" && t.Codigo == "SEUR" && t.Telefono == "900100200" && t.Activo);
    }

    [Fact]
    public async Task No_admite_nombres_duplicados()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await cli.PostAsJsonAsync("/transportistas", new { Nombre = "MRW" });

        var dup = await cli.PostAsJsonAsync("/transportistas", new { Nombre = "mrw" });

        dup.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Edita_y_borra_un_transportista()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var id = (await (await cli.PostAsJsonAsync("/transportistas", new { Nombre = "Temporal" })).Content.ReadFromJsonAsync<TransportistaResp>())!.Id;

        var editar = await cli.PutAsJsonAsync($"/transportistas/{id}", new { Nombre = "Definitivo", Email = "def@trans.es", Activo = true });
        editar.StatusCode.Should().Be(HttpStatusCode.OK);

        var borrar = await cli.DeleteAsync(new Uri($"/transportistas/{id}", UriKind.Relative));
        borrar.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var lista = await cli.GetFromJsonAsync<List<TransportistaResp>>("/transportistas");
        lista!.Should().NotContain(t => t.Id == id);
    }

    [Fact]
    public async Task Asigna_un_transportista_habitual_a_un_cliente()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var transId = (await (await cli.PostAsJsonAsync("/transportistas", new { Nombre = "Agencia Local" })).Content.ReadFromJsonAsync<TransportistaResp>())!.Id;

        var cliente = await (await cli.PostAsJsonAsync("/clientes", new { Nombre = "Con transportista", TransportistaHabitualId = transId })).Content.ReadFromJsonAsync<ClienteResp>();

        var guardado = await cli.GetFromJsonAsync<ClienteResp>($"/clientes/{cliente!.Id}");
        guardado!.TransportistaHabitualId.Should().Be(transId);
    }
}
