using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>La familia guarda y devuelve su contabilización e IVA por defecto.</summary>
public sealed class FamiliaContabilizacionEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public FamiliaContabilizacionEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record FamiliaDto(Guid Id, string Nombre, string? CuentaVentas, string? CuentaCompras, string? CodigoIvaDefecto, decimal? MargenObjetivo);

    [Fact]
    public async Task Alta_con_contabilizacion_se_guarda_y_relee()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var crear = await cli.PostAsJsonAsync("/familias", new
        {
            Nombre = "Bebidas",
            CuentaVentas = "70000001",
            CuentaCompras = "60000001",
            CodigoIvaDefecto = "iva21",
            MargenObjetivo = 35m,
        });
        crear.EnsureSuccessStatusCode();
        var creada = await crear.Content.ReadFromJsonAsync<FamiliaDto>();
        creada!.CuentaVentas.Should().Be("70000001");
        creada.CodigoIvaDefecto.Should().Be("IVA21");

        var lista = await cli.GetFromJsonAsync<List<FamiliaDto>>("/familias");
        var f = lista!.Single(x => x.Id == creada.Id);
        f.CuentaVentas.Should().Be("70000001");
        f.CuentaCompras.Should().Be("60000001");
        f.CodigoIvaDefecto.Should().Be("IVA21");
        f.MargenObjetivo.Should().Be(35m);
    }

    [Fact]
    public async Task Editar_cambia_la_contabilizacion()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var f = await (await cli.PostAsJsonAsync("/familias", new { Nombre = "Servicios" })).Content.ReadFromJsonAsync<FamiliaDto>();

        var editar = await cli.PutAsJsonAsync($"/familias/{f!.Id}", new { Nombre = "Servicios", CuentaVentas = "70500000", CodigoIvaDefecto = "IVA21", Activo = true });
        editar.EnsureSuccessStatusCode();
        (await editar.Content.ReadFromJsonAsync<FamiliaDto>())!.CuentaVentas.Should().Be("70500000");
    }
}
