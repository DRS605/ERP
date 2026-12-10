using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Pruebas de integración del maestro de <b>zonas/rutas de reparto</b> y su asignación al cliente.</summary>
public sealed class ZonasRepartoEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public ZonasRepartoEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record ZonaResp(Guid Id, string Nombre, string? Codigo, int? DiaReparto, int Orden, bool Activa);

    private sealed record ClienteResp(Guid Id, string Nombre, Guid? ZonaRepartoId);

    [Fact]
    public async Task Crea_zonas_y_las_lista_ordenadas_por_orden()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        await cli.PostAsJsonAsync("/zonas-reparto", new { Nombre = "Zona B", Orden = 2 });
        await cli.PostAsJsonAsync("/zonas-reparto", new { Nombre = "Zona A", Orden = 1, Codigo = "A", DiaReparto = 3 });

        var lista = await cli.GetFromJsonAsync<List<ZonaResp>>("/zonas-reparto");
        lista!.Select(z => z.Nombre).Should().ContainInOrder("Zona A", "Zona B");
        lista.Single(z => z.Nombre == "Zona A").DiaReparto.Should().Be(3);
    }

    [Fact]
    public async Task No_admite_nombres_duplicados()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await cli.PostAsJsonAsync("/zonas-reparto", new { Nombre = "Centro" });

        var dup = await cli.PostAsJsonAsync("/zonas-reparto", new { Nombre = "centro" });

        dup.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Rechaza_un_dia_de_reparto_invalido()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var r = await cli.PostAsJsonAsync("/zonas-reparto", new { Nombre = "Mala", DiaReparto = 9 });

        r.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Edita_y_borra_una_zona()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var id = (await (await cli.PostAsJsonAsync("/zonas-reparto", new { Nombre = "Temporal" })).Content.ReadFromJsonAsync<ZonaResp>())!.Id;

        var editar = await cli.PutAsJsonAsync($"/zonas-reparto/{id}", new { Nombre = "Definitiva", DiaReparto = 5, Orden = 3, Activa = true });
        editar.StatusCode.Should().Be(HttpStatusCode.OK);

        var borrar = await cli.DeleteAsync(new Uri($"/zonas-reparto/{id}", UriKind.Relative));
        borrar.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var lista = await cli.GetFromJsonAsync<List<ZonaResp>>("/zonas-reparto");
        lista!.Should().NotContain(z => z.Id == id);
    }

    [Fact]
    public async Task Asigna_una_zona_a_un_cliente()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var zonaId = (await (await cli.PostAsJsonAsync("/zonas-reparto", new { Nombre = "Reparto Este" })).Content.ReadFromJsonAsync<ZonaResp>())!.Id;

        var cliente = await (await cli.PostAsJsonAsync("/clientes", new { Nombre = "Con zona", ZonaRepartoId = zonaId })).Content.ReadFromJsonAsync<ClienteResp>();

        var guardado = await cli.GetFromJsonAsync<ClienteResp>($"/clientes/{cliente!.Id}");
        guardado!.ZonaRepartoId.Should().Be(zonaId);
    }
}
