using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Recuento de inventario (inventario físico): abrir una hoja de conteo sobre un almacén, anotar las
/// cantidades contadas y aplicar las diferencias al stock.
/// </summary>
public sealed class RecuentoEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public RecuentoEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record LineaResp(Guid Id, Guid ProductoId, decimal StockTeorico, decimal? CantidadContada, bool Contada, decimal Diferencia);
    private sealed record RecuentoResp(Guid Id, Guid AlmacenId, string Estado, int Lineas, int Contadas, decimal DiferenciaNeta, List<LineaResp>? Detalle);
    private sealed record ExistenciaResp(Guid ProductoId, Guid AlmacenId, decimal Cantidad);

    private async Task<(HttpClient cli, Guid almacen, Guid prod)> PrepararAsync(decimal stockInicial = 10m)
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var almacen = (await (await cli.PostAsJsonAsync("/inventario/almacenes", new { Codigo = "ALM1", Nombre = "Central" })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        var prod = (await (await cli.PostAsJsonAsync("/productos", new
        {
            Nombre = "Caja", Referencia = "K-1", PrecioUnitario = 2m, PrecioCompra = 1m, CodigoIva = "IVA21", Tipo = "Bien", ControlarStock = true,
        })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        (await cli.PostAsJsonAsync("/inventario/entrada", new { ProductoId = prod, AlmacenId = almacen, Cantidad = stockInicial }))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        return (cli, almacen, prod);
    }

    [Fact]
    public async Task Recuento_ajusta_el_stock_a_lo_contado()
    {
        var (cli, almacen, prod) = await PrepararAsync(10m);

        var recuento = (await (await cli.PostAsJsonAsync("/inventario/recuentos", new { AlmacenId = almacen })).Content.ReadFromJsonAsync<RecuentoResp>())!;
        recuento.Estado.Should().Be("Abierto");
        recuento.Lineas.Should().Be(1);
        var linea = recuento.Detalle!.Single();
        linea.StockTeorico.Should().Be(10m);
        linea.Contada.Should().BeFalse();

        // Se cuentan 8 (faltan 2).
        var conteo = (await (await cli.PutAsJsonAsync($"/inventario/recuentos/{recuento.Id}/conteo",
            new { Lineas = new[] { new { LineaId = linea.Id, Cantidad = 8m } } })).Content.ReadFromJsonAsync<RecuentoResp>())!;
        conteo.Detalle!.Single().Diferencia.Should().Be(-2m);
        conteo.DiferenciaNeta.Should().Be(-2m);

        var aplicado = (await (await cli.PostAsync($"/inventario/recuentos/{recuento.Id}/aplicar", null)).Content.ReadFromJsonAsync<RecuentoResp>())!;
        aplicado.Estado.Should().Be("Aplicado");

        // El stock queda ajustado a 8.
        var stock = await cli.GetFromJsonAsync<List<ExistenciaResp>>($"/inventario/stock/almacen/{almacen}");
        stock!.Single(e => e.ProductoId == prod).Cantidad.Should().Be(8m);
    }

    [Fact]
    public async Task No_se_puede_contar_un_recuento_ya_aplicado()
    {
        var (cli, almacen, _) = await PrepararAsync(5m);
        var recuento = (await (await cli.PostAsJsonAsync("/inventario/recuentos", new { AlmacenId = almacen })).Content.ReadFromJsonAsync<RecuentoResp>())!;
        var linea = recuento.Detalle!.Single();
        await cli.PutAsJsonAsync($"/inventario/recuentos/{recuento.Id}/conteo", new { Lineas = new[] { new { LineaId = linea.Id, Cantidad = 5m } } });
        (await cli.PostAsync($"/inventario/recuentos/{recuento.Id}/aplicar", null)).StatusCode.Should().Be(HttpStatusCode.OK);

        var r = await cli.PutAsJsonAsync($"/inventario/recuentos/{recuento.Id}/conteo", new { Lineas = new[] { new { LineaId = linea.Id, Cantidad = 4m } } });
        r.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Un_almacen_sin_existencias_no_puede_recontarse()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var almacen = (await (await cli.PostAsJsonAsync("/inventario/almacenes", new { Codigo = "VACIO", Nombre = "Vacío" })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        (await cli.PostAsJsonAsync("/inventario/recuentos", new { AlmacenId = almacen })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Anular_cierra_el_recuento_sin_tocar_el_stock()
    {
        var (cli, almacen, prod) = await PrepararAsync(7m);
        var recuento = (await (await cli.PostAsJsonAsync("/inventario/recuentos", new { AlmacenId = almacen })).Content.ReadFromJsonAsync<RecuentoResp>())!;
        var anulado = (await (await cli.PostAsync($"/inventario/recuentos/{recuento.Id}/anular", null)).Content.ReadFromJsonAsync<RecuentoResp>())!;
        anulado.Estado.Should().Be("Anulado");

        var stock = await cli.GetFromJsonAsync<List<ExistenciaResp>>($"/inventario/stock/almacen/{almacen}");
        stock!.Single(e => e.ProductoId == prod).Cantidad.Should().Be(7m);   // intacto
    }
}
