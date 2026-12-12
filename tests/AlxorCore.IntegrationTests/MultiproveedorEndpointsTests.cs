using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Multiproveedor: un artículo puede comprarse a varios proveedores con su propio precio y plazo, y la
/// reposición recomienda el mejor según el criterio (precio o plazo).
/// </summary>
public sealed class MultiproveedorEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public MultiproveedorEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record ReposResp(Guid ProductoId, decimal CantidadSugerida, Guid? ProveedorRecomendadoId, string? ProveedorRecomendado,
        decimal PrecioRecomendado, int PlazoRecomendado, string Criterio);

    private async Task<(HttpClient cli, Guid prod, Guid provA, Guid provB)> PrepararAsync()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var provA = (await (await cli.PostAsJsonAsync("/proveedores", new { Nombre = "Rápido SL" })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        var provB = (await (await cli.PostAsJsonAsync("/proveedores", new { Nombre = "Barato SL" })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        var prod = (await (await cli.PostAsJsonAsync("/productos", new
        {
            Nombre = "Caja", Referencia = "CAJ-1", PrecioUnitario = 2m, PrecioCompra = 1m, CodigoIva = "IVA21", Tipo = "Bien", ControlarStock = true,
        })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        // Stock de seguridad > 0 para que el artículo aparezca en la reposición sin ventas.
        (await cli.PutAsJsonAsync($"/productos/{prod}/niveles-stock", new { Minimo = 0m, Maximo = 0m, PlazoEntregaDias = 0, StockSeguridad = 5m }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        return (cli, prod, provA, provB);
    }

    [Fact]
    public async Task Guarda_proveedores_y_recomienda_el_mas_barato_por_defecto()
    {
        var (cli, prod, provA, provB) = await PrepararAsync();

        (await cli.PutAsJsonAsync($"/productos/{prod}/proveedores", new
        {
            Proveedores = new[]
            {
                new { ProveedorId = provA, PrecioCompra = 5m, PlazoEntregaDias = 2, ReferenciaProveedor = "R-100", Preferente = false, CantidadMinima = 0m },
                new { ProveedorId = provB, PrecioCompra = 4m, PlazoEntregaDias = 10, ReferenciaProveedor = (string?)null, Preferente = false, CantidadMinima = 0m },
            },
        })).StatusCode.Should().Be(HttpStatusCode.NoContent);

        var rep = await cli.GetFromJsonAsync<List<ReposResp>>("/productos/reposicion");
        var fila = rep!.Single(r => r.ProductoId == prod);
        fila.Criterio.Should().Be("precio");
        fila.ProveedorRecomendadoId.Should().Be(provB);   // el más barato
        fila.PrecioRecomendado.Should().Be(4m);
    }

    [Fact]
    public async Task Por_plazo_recomienda_el_mas_rapido()
    {
        var (cli, prod, provA, provB) = await PrepararAsync();
        await cli.PutAsJsonAsync($"/productos/{prod}/proveedores", new
        {
            Proveedores = new[]
            {
                new { ProveedorId = provA, PrecioCompra = 5m, PlazoEntregaDias = 2, Preferente = false, CantidadMinima = 0m },
                new { ProveedorId = provB, PrecioCompra = 4m, PlazoEntregaDias = 10, Preferente = false, CantidadMinima = 0m },
            },
        });

        var rep = await cli.GetFromJsonAsync<List<ReposResp>>("/productos/reposicion?criterio=plazo");
        var fila = rep!.Single(r => r.ProductoId == prod);
        fila.Criterio.Should().Be("plazo");
        fila.ProveedorRecomendadoId.Should().Be(provA);   // el más rápido
        fila.PlazoRecomendado.Should().Be(2);
    }

    [Fact]
    public async Task Rechaza_un_proveedor_inexistente()
    {
        var (cli, prod, provA, _) = await PrepararAsync();
        var r = await cli.PutAsJsonAsync($"/productos/{prod}/proveedores", new
        {
            Proveedores = new[] { new { ProveedorId = Guid.NewGuid(), PrecioCompra = 5m, PlazoEntregaDias = 2, Preferente = false, CantidadMinima = 0m } },
        });
        r.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Rechaza_proveedores_duplicados()
    {
        var (cli, prod, provA, _) = await PrepararAsync();
        var r = await cli.PutAsJsonAsync($"/productos/{prod}/proveedores", new
        {
            Proveedores = new[]
            {
                new { ProveedorId = provA, PrecioCompra = 5m, PlazoEntregaDias = 2, Preferente = false, CantidadMinima = 0m },
                new { ProveedorId = provA, PrecioCompra = 4m, PlazoEntregaDias = 3, Preferente = false, CantidadMinima = 0m },
            },
        });
        r.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
}
