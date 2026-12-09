using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Pruebas del catálogo de características (ejes de variante con valores predefinidos).</summary>
public sealed class CaracteristicasEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public CaracteristicasEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record CaracteristicaDto(Guid Id, string Nombre, List<string> Valores, bool Activa);

    [Fact]
    public async Task Alta_normaliza_valores_y_se_lista()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var crear = await cli.PostAsJsonAsync("/caracteristicas", new { Nombre = "Color", Valores = new[] { "Rojo", "Verde", "rojo", "  " } });
        crear.StatusCode.Should().Be(HttpStatusCode.OK);
        var c = await crear.Content.ReadFromJsonAsync<CaracteristicaDto>();
        c!.Nombre.Should().Be("Color");
        c.Valores.Should().Equal("Rojo", "Verde");

        var lista = await cli.GetFromJsonAsync<List<CaracteristicaDto>>("/caracteristicas");
        lista!.Should().ContainSingle(x => x.Id == c.Id);
    }

    [Fact]
    public async Task Editar_y_borrar()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var c = await (await cli.PostAsJsonAsync("/caracteristicas", new { Nombre = "Talla", Valores = new[] { "S", "M" } })).Content.ReadFromJsonAsync<CaracteristicaDto>();

        var editar = await cli.PutAsJsonAsync($"/caracteristicas/{c!.Id}", new { Nombre = "Talla", Valores = new[] { "S", "M", "L" }, Activa = true });
        editar.StatusCode.Should().Be(HttpStatusCode.OK);
        (await editar.Content.ReadFromJsonAsync<CaracteristicaDto>())!.Valores.Should().Equal("S", "M", "L");

        var borrar = await cli.DeleteAsync(new Uri($"/caracteristicas/{c.Id}", UriKind.Relative));
        borrar.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await cli.GetFromJsonAsync<List<CaracteristicaDto>>("/caracteristicas"))!.Should().BeEmpty();
    }

    [Fact]
    public async Task Rechaza_nombre_vacio()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var r = await cli.PostAsJsonAsync("/caracteristicas", new { Nombre = "", Valores = new[] { "A" } });
        r.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Las_caracteristicas_estan_aisladas_por_grupo()
    {
        var (a, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await a.PostAsJsonAsync("/caracteristicas", new { Nombre = "Acabado", Valores = new[] { "Mate" } });
        var (b, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await b.GetFromJsonAsync<List<CaracteristicaDto>>("/caracteristicas"))!.Should().BeEmpty();
    }
}
