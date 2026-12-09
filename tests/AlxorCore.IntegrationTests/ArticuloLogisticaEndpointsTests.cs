using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>El alta de artículo guarda y devuelve la ficha logística y de comercio exterior.</summary>
public sealed class ArticuloLogisticaEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public ArticuloLogisticaEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record ProductoDto(Guid Id, string Nombre, decimal? PesoNeto, decimal? Alto, string? PaisOrigen,
        string? CodigoIntrastat, string? CodigoBarras, string? Marca, string? Fabricante);

    [Fact]
    public async Task Alta_con_ficha_logistica_se_guarda_y_relee()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var crear = await cli.PostAsJsonAsync("/productos", new
        {
            Nombre = "Caja tomate 5kg",
            PrecioUnitario = 10m,
            Tipo = "Bien",
            CodigoIva = "IVA4",
            Unidad = "ud",
            PesoNeto = 4.8m,
            PesoBruto = 5.2m,
            Alto = 12m,
            Ancho = 30m,
            Fondo = 40m,
            PaisOrigen = "es",
            CodigoIntrastat = "07020000",
            CodigoBarras = "8412345678901",
            Marca = "Bonnysa",
            Fabricante = "Cooperativa",
        });
        crear.EnsureSuccessStatusCode();
        var creado = await crear.Content.ReadFromJsonAsync<ProductoDto>();

        var p = await cli.GetFromJsonAsync<ProductoDto>($"/productos/{creado!.Id}");
        p!.PesoNeto.Should().Be(4.8m);
        p.Alto.Should().Be(12m);
        p.PaisOrigen.Should().Be("ES");
        p.CodigoIntrastat.Should().Be("07020000");
        p.CodigoBarras.Should().Be("8412345678901");
        p.Marca.Should().Be("Bonnysa");
        p.Fabricante.Should().Be("Cooperativa");
    }
}
