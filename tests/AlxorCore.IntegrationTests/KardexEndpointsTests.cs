using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Kardex (cardex) de un artículo: los movimientos en orden cronológico con el saldo acumulado que va
/// dejando cada uno, con saldo inicial correcto al acotar por fecha.
/// </summary>
public sealed class KardexEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public KardexEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record LineaResp(DateOnly Fecha, string Tipo, decimal Cantidad, decimal Saldo);
    private sealed record KardexResp(Guid ProductoId, decimal SaldoInicial, decimal SaldoFinal, List<LineaResp> Lineas);

    private async Task<(HttpClient cli, Guid almacen, Guid prod)> PrepararAsync()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var almacen = (await (await cli.PostAsJsonAsync("/inventario/almacenes", new { Codigo = "ALM1", Nombre = "Central" })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        var prod = (await (await cli.PostAsJsonAsync("/productos", new
        {
            Nombre = "Caja", Referencia = "K-1", PrecioUnitario = 1m, PrecioCompra = 0.5m, CodigoIva = "IVA21", Tipo = "Bien", ControlarStock = true,
        })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        (await cli.PostAsJsonAsync("/inventario/entrada", new { ProductoId = prod, AlmacenId = almacen, Cantidad = 100m, Fecha = "2026-01-10" })).EnsureSuccessStatusCode();
        (await cli.PostAsJsonAsync("/inventario/salida", new { ProductoId = prod, AlmacenId = almacen, Cantidad = 30m, Fecha = "2026-02-10" })).EnsureSuccessStatusCode();
        (await cli.PostAsJsonAsync("/inventario/entrada", new { ProductoId = prod, AlmacenId = almacen, Cantidad = 50m, Fecha = "2026-03-10" })).EnsureSuccessStatusCode();
        return (cli, almacen, prod);
    }

    [Fact]
    public async Task El_kardex_acumula_el_saldo_en_orden_cronologico()
    {
        var (cli, _, prod) = await PrepararAsync();

        var k = await cli.GetFromJsonAsync<KardexResp>($"/inventario/kardex/{prod}");
        k!.SaldoInicial.Should().Be(0m);
        k.Lineas.Should().HaveCount(3);
        k.Lineas[0].Saldo.Should().Be(100m);   // entrada 100
        k.Lineas[1].Saldo.Should().Be(70m);     // salida 30
        k.Lineas[2].Saldo.Should().Be(120m);    // entrada 50
        k.SaldoFinal.Should().Be(120m);
    }

    [Fact]
    public async Task Acotar_por_fecha_calcula_el_saldo_inicial()
    {
        var (cli, _, prod) = await PrepararAsync();

        // Desde 2026-02-01: lo anterior (entrada 100) va al saldo inicial.
        var k = await cli.GetFromJsonAsync<KardexResp>($"/inventario/kardex/{prod}?desde=2026-02-01");
        k!.SaldoInicial.Should().Be(100m);
        k.Lineas.Should().HaveCount(2);         // salida y última entrada
        k.Lineas[0].Saldo.Should().Be(70m);
        k.SaldoFinal.Should().Be(120m);
    }
}
