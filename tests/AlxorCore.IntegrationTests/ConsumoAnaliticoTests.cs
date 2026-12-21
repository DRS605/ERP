using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Consumo de almacén con imputación analítica (Inc INV-ANA1): la salida de material descuenta stock e
/// imputa su coste al proyecto, cerrando el circuito almacén → analítica.
/// </summary>
public sealed class ConsumoAnaliticoTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;
    public ConsumoAnaliticoTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record ExistenciaResp(Guid ProductoId, decimal Cantidad);
    private sealed record ProyectoResp(Guid Id, decimal CosteMateriales, decimal CosteReal);

    private static async Task<(Guid prod, Guid alm)> ProductoConStockAsync(HttpClient c, decimal cantidad)
    {
        var alm = (await (await c.PostAsJsonAsync("/inventario/almacenes", new { Codigo = "ALM1", Nombre = "Central" })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        var prod = (await (await c.PostAsJsonAsync("/productos", new { Nombre = "Material", PrecioUnitario = 10m, PrecioCompra = 5m, CodigoIva = "IVA21" })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        (await c.PostAsJsonAsync("/inventario/entrada", new { ProductoId = prod, AlmacenId = alm, Cantidad = cantidad })).StatusCode.Should().Be(HttpStatusCode.OK);
        return (prod, alm);
    }

    private static async Task<Guid> ProyectoAsync(HttpClient c) =>
        (await (await c.PostAsJsonAsync("/proyectos", new { Nombre = "Obra 1", Presupuesto = 10000m })).Content.ReadFromJsonAsync<IdResp>())!.Id;

    private static async Task<Guid> CentroAsync(HttpClient c) =>
        (await (await c.PostAsJsonAsync("/centros-coste", new { Codigo = "CC1", Nombre = "Taller", Activo = true })).Content.ReadFromJsonAsync<IdResp>())!.Id;

    [Fact]
    public async Task El_consumo_descuenta_stock_e_imputa_el_material_al_proyecto()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (prod, alm) = await ProductoConStockAsync(c, 100m);
        var proyecto = await ProyectoAsync(c);

        var exist = (await (await c.PostAsJsonAsync("/inventario/consumo", new
        {
            ProductoId = prod,
            AlmacenId = alm,
            Cantidad = 10m,
            CosteUnitario = 5m,
            ProyectoId = proyecto,
        })).Content.ReadFromJsonAsync<ExistenciaResp>())!;

        // Stock descontado: 100 - 10 = 90.
        exist.Cantidad.Should().Be(90m);

        // El proyecto recibe la imputación de material: 10 × 5 = 50.
        var p = (await c.GetFromJsonAsync<ProyectoResp>($"/proyectos/{proyecto}"))!;
        p.CosteMateriales.Should().Be(50m);
        p.CosteReal.Should().Be(50m);
    }

    [Fact]
    public async Task El_consumo_a_un_proyecto_cerrado_falla_y_no_descuenta_stock()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (prod, alm) = await ProductoConStockAsync(c, 100m);
        var proyecto = await ProyectoAsync(c);
        (await c.PostAsync($"/proyectos/{proyecto}/cerrar", null)).StatusCode.Should().Be(HttpStatusCode.OK);

        var r = await c.PostAsJsonAsync("/inventario/consumo", new
        {
            ProductoId = prod,
            AlmacenId = alm,
            Cantidad = 10m,
            CosteUnitario = 5m,
            ProyectoId = proyecto,
        });
        r.StatusCode.Should().BeOneOf(HttpStatusCode.Conflict, HttpStatusCode.BadRequest, HttpStatusCode.NotFound);

        // El stock NO se ha tocado (la imputación falló antes de descontar).
        var exist = (await (await c.PostAsJsonAsync("/inventario/consumo", new
        {
            ProductoId = prod,
            AlmacenId = alm,
            Cantidad = 1m,
            CentroCosteId = await CentroAsync(c),
        })).Content.ReadFromJsonAsync<ExistenciaResp>())!;
        exist.Cantidad.Should().Be(99m); // 100 intacto - este consumo de 1 (sin proyecto)
    }

    [Fact]
    public async Task El_consumo_sin_proyecto_descuenta_stock_y_no_necesita_imputacion()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (prod, alm) = await ProductoConStockAsync(c, 20m);

        var exist = (await (await c.PostAsJsonAsync("/inventario/consumo", new
        {
            ProductoId = prod,
            AlmacenId = alm,
            Cantidad = 5m,
            CentroCosteId = await CentroAsync(c),
        })).Content.ReadFromJsonAsync<ExistenciaResp>())!;
        exist.Cantidad.Should().Be(15m);
    }

    [Fact]
    public async Task El_consumo_sin_stock_suficiente_falla()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (prod, alm) = await ProductoConStockAsync(c, 3m);

        var r = await c.PostAsJsonAsync("/inventario/consumo", new { ProductoId = prod, AlmacenId = alm, Cantidad = 10m });
        r.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
}
