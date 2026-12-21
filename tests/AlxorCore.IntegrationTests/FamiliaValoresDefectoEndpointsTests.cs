using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>La familia guarda y devuelve su IVA y margen por defecto (sus cuentas, en CuentasArticuloEndpointsTests).</summary>
public sealed class FamiliaValoresDefectoEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public FamiliaValoresDefectoEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record FamiliaDto(Guid Id, string Nombre, string? CodigoIvaDefecto, decimal? MargenObjetivo);

    [Fact]
    public async Task Alta_con_valores_por_defecto_se_guarda_y_relee()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var crear = await cli.PostAsJsonAsync("/familias", new
        {
            Nombre = "Bebidas",
            CodigoIvaDefecto = "iva21",
            MargenObjetivo = 35m,
        });
        crear.EnsureSuccessStatusCode();
        var creada = await crear.Content.ReadFromJsonAsync<FamiliaDto>();
        creada!.CodigoIvaDefecto.Should().Be("IVA21");

        var lista = await cli.GetFromJsonAsync<List<FamiliaDto>>("/familias");
        var f = lista!.Single(x => x.Id == creada.Id);
        f.CodigoIvaDefecto.Should().Be("IVA21");
        f.MargenObjetivo.Should().Be(35m);
    }

    [Fact]
    public async Task Editar_cambia_los_valores_por_defecto()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var f = await (await cli.PostAsJsonAsync("/familias", new { Nombre = "Servicios" })).Content.ReadFromJsonAsync<FamiliaDto>();

        var editar = await cli.PutAsJsonAsync($"/familias/{f!.Id}", new { Nombre = "Servicios", CodigoIvaDefecto = "IVA21", Activo = true });
        editar.EnsureSuccessStatusCode();
        (await editar.Content.ReadFromJsonAsync<FamiliaDto>())!.CodigoIvaDefecto.Should().Be("IVA21");
    }
}
