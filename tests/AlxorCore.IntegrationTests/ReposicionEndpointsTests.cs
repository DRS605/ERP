using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Pruebas de los niveles de stock (mínimo/máximo) y del informe de reposición: los artículos por
/// debajo de su mínimo aparecen con la cantidad sugerida para reponer hasta el máximo.
/// </summary>
public sealed class ReposicionEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public ReposicionEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record ProductoResp(Guid Id, string Nombre, decimal StockMinimo, decimal StockMaximo);
    private sealed record ReposResp(Guid ProductoId, string Nombre, decimal StockActual, decimal StockMinimo, decimal StockMaximo, decimal CantidadSugerida, string? ProveedorHabitual);

    [Fact]
    public async Task Un_articulo_bajo_minimo_aparece_en_reposicion_con_cantidad_sugerida()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var prod = (await (await cliente.PostAsJsonAsync("/productos", new
        {
            Nombre = "Tornillo M8", Referencia = "TOR-8", PrecioUnitario = 1m, PrecioCompra = 0.12m, CodigoIva = "IVA21", Tipo = "Bien", ControlarStock = true,
        })).Content.ReadFromJsonAsync<ProductoResp>())!;

        (await cliente.PutAsJsonAsync($"/productos/{prod.Id}/niveles-stock", new { Minimo = 10m, Maximo = 30m }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        var rep = await cliente.GetFromJsonAsync<List<ReposResp>>("/productos/reposicion");
        var fila = rep!.Single(r => r.ProductoId == prod.Id);
        fila.StockActual.Should().Be(0m);
        fila.StockMinimo.Should().Be(10m);
        fila.CantidadSugerida.Should().Be(30m);   // repone hasta el máximo (30 − 0)
    }

    [Fact]
    public async Task No_admite_un_maximo_menor_que_el_minimo()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var prod = (await (await cliente.PostAsJsonAsync("/productos", new
        {
            Nombre = "Tuerca M8", Referencia = "TUE-8", PrecioUnitario = 1m, PrecioCompra = 0.09m, CodigoIva = "IVA21", Tipo = "Bien", ControlarStock = true,
        })).Content.ReadFromJsonAsync<ProductoResp>())!;

        (await cliente.PutAsJsonAsync($"/productos/{prod.Id}/niveles-stock", new { Minimo = 20m, Maximo = 5m }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Un_articulo_sin_minimo_no_sale_en_reposicion()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var prod = (await (await cliente.PostAsJsonAsync("/productos", new
        {
            Nombre = "Papel A4", Referencia = "PAP-A4", PrecioUnitario = 3m, PrecioCompra = 2m, CodigoIva = "IVA21", Tipo = "Bien", ControlarStock = true,
        })).Content.ReadFromJsonAsync<ProductoResp>())!;

        var rep = await cliente.GetFromJsonAsync<List<ReposResp>>("/productos/reposicion");
        rep!.Should().NotContain(r => r.ProductoId == prod.Id);
    }
}
