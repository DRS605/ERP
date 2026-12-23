using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Picking por ubicación con FEFO: el plan reparte la cantidad pedida entre los lotes disponibles
/// empezando por el que antes caduca; ejecutarlo genera las salidas de stock.
/// </summary>
public sealed class PickingEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public PickingEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record LineaResp(string? Lote, DateOnly? Caducidad, decimal Cantidad);
    private sealed record PlanResp(Guid ProductoId, Guid AlmacenId, decimal Solicitado, decimal Asignado, decimal Falta, bool Ejecutado, List<LineaResp> Lineas);
    private sealed record ExistenciaResp(Guid ProductoId, decimal Cantidad, string? Lote);

    private async Task<(HttpClient cli, Guid almacen, Guid prod)> PrepararAsync()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var almacen = (await (await cli.PostAsJsonAsync("/inventario/almacenes", new { Codigo = "ALM1", Nombre = "Central" })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        var prod = (await (await cli.PostAsJsonAsync("/productos", new
        {
            Nombre = "Yogur", Referencia = "Y-1", PrecioUnitario = 1m, PrecioCompra = 0.5m, CodigoIva = "IVA21", Tipo = "Bien", ControlarStock = true, Seguimiento = "Lote",
        })).Content.ReadFromJsonAsync<IdResp>())!.Id;

        // Lote L2 caduca más tarde (30 uds); lote L1 caduca antes (20 uds).
        (await cli.PostAsJsonAsync("/inventario/entrada", new { ProductoId = prod, AlmacenId = almacen, Cantidad = 30m, Lote = "L2", Caducidad = Ayudas.Hoy.AddMonths(6).ToString("yyyy-MM-dd") }))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        (await cli.PostAsJsonAsync("/inventario/entrada", new { ProductoId = prod, AlmacenId = almacen, Cantidad = 20m, Lote = "L1", Caducidad = Ayudas.Hoy.AddMonths(1).ToString("yyyy-MM-dd") }))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        return (cli, almacen, prod);
    }

    [Fact]
    public async Task El_plan_empieza_por_el_lote_que_antes_caduca()
    {
        var (cli, almacen, prod) = await PrepararAsync();

        var plan = await cli.GetFromJsonAsync<PlanResp>($"/inventario/picking/plan?productoId={prod}&almacenId={almacen}&cantidad=35");
        plan!.Asignado.Should().Be(35m);
        plan.Falta.Should().Be(0m);
        plan.Lineas.Should().HaveCount(2);
        plan.Lineas[0].Lote.Should().Be("L1");    // el que antes caduca
        plan.Lineas[0].Cantidad.Should().Be(20m);
        plan.Lineas[1].Lote.Should().Be("L2");
        plan.Lineas[1].Cantidad.Should().Be(15m);
    }

    [Fact]
    public async Task Ejecutar_descuenta_siguiendo_fefo()
    {
        var (cli, almacen, prod) = await PrepararAsync();

        var ejec = (await (await cli.PostAsJsonAsync("/inventario/picking", new { ProductoId = prod, AlmacenId = almacen, Cantidad = 35m, Referencia = "Pedido 1" })).Content.ReadFromJsonAsync<PlanResp>())!;
        ejec.Ejecutado.Should().BeTrue();

        var stock = await cli.GetFromJsonAsync<List<ExistenciaResp>>($"/inventario/stock/almacen/{almacen}");
        stock!.Where(e => e.Lote == "L1").Sum(e => e.Cantidad).Should().Be(0m);    // agotado el que caduca antes
        stock.Where(e => e.Lote == "L2").Sum(e => e.Cantidad).Should().Be(15m);    // queda la mitad del otro
    }

    [Fact]
    public async Task No_se_puede_ejecutar_mas_de_lo_disponible()
    {
        var (cli, almacen, prod) = await PrepararAsync();
        var r = await cli.PostAsJsonAsync("/inventario/picking", new { ProductoId = prod, AlmacenId = almacen, Cantidad = 1000m });
        r.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // El stock no se ha tocado.
        var stock = await cli.GetFromJsonAsync<List<ExistenciaResp>>($"/inventario/stock/almacen/{almacen}");
        stock!.Sum(e => e.Cantidad).Should().Be(50m);
    }

    [Fact]
    public async Task El_plan_marca_la_falta_si_no_llega_el_stock()
    {
        var (cli, almacen, prod) = await PrepararAsync();
        var plan = await cli.GetFromJsonAsync<PlanResp>($"/inventario/picking/plan?productoId={prod}&almacenId={almacen}&cantidad=60");
        plan!.Asignado.Should().Be(50m);
        plan.Falta.Should().Be(10m);
    }
}
