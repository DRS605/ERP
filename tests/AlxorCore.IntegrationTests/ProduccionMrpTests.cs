using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>MRP ligero: disponibilidad de componentes de una orden y su demanda alimentando las compras.</summary>
public sealed class ProduccionMrpTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public ProduccionMrpTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record AlmacenResp(Guid Id);
    private sealed record DispCompResp(Guid ComponenteId, string Nombre, decimal Necesaria, decimal Fisico, decimal Falta);
    private sealed record DispOrdenResp(Guid OrdenId, bool Completa, List<DispCompResp> Componentes);
    private sealed record NecesidadResp(Guid ProductoId, decimal Cantidad, decimal Produccion, Guid? ProveedorHabitualId);

    private static async Task<(Guid Componente, Guid Conjunto, Guid Almacen)> CrearCompuestoAsync(HttpClient c, Guid? proveedor = null)
    {
        var a = (await (await c.PostAsJsonAsync("/productos", new { Nombre = "Pieza A", PrecioUnitario = 5m, PrecioCompra = 2m, ProveedorHabitualId = proveedor, CodigoIva = "IVA21" })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        var conj = (await (await c.PostAsJsonAsync("/productos", new { Nombre = "Conjunto", PrecioUnitario = 20m, CodigoIva = "IVA21" })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        (await c.PutAsJsonAsync($"/productos/{conj}/composicion", new { Componentes = new[] { new { ComponenteId = a, Cantidad = 2m } } })).EnsureSuccessStatusCode();
        var alm = (await (await c.PostAsJsonAsync("/inventario/almacenes", new { Codigo = "MRP", Nombre = "Fab" })).Content.ReadFromJsonAsync<AlmacenResp>())!.Id;
        return (a, conj, alm);
    }

    [Fact]
    public async Task La_disponibilidad_de_la_orden_muestra_lo_que_falta_de_cada_componente()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (a, conj, alm) = await CrearCompuestoAsync(cliente);
        await cliente.PostAsJsonAsync("/inventario/entrada", new { ProductoId = a, AlmacenId = alm, Cantidad = 3m });

        // Orden de 5 conjuntos → necesita 10 de A; hay 3 → faltan 7.
        var orden = (await (await cliente.PostAsJsonAsync("/produccion/ordenes", new { ProductoId = conj, Cantidad = 5m, AlmacenId = alm })).Content.ReadFromJsonAsync<IdResp>())!.Id;

        var d1 = await cliente.GetFromJsonAsync<DispOrdenResp>($"/produccion/ordenes/{orden}/disponibilidad");
        var comp = d1!.Componentes.Single(x => x.ComponenteId == a);
        comp.Necesaria.Should().Be(10m);
        comp.Fisico.Should().Be(3m);
        comp.Falta.Should().Be(7m);
        d1.Completa.Should().BeFalse();

        // Entra el resto (7 más → 10): ya no falta nada.
        await cliente.PostAsJsonAsync("/inventario/entrada", new { ProductoId = a, AlmacenId = alm, Cantidad = 7m });
        var d2 = await cliente.GetFromJsonAsync<DispOrdenResp>($"/produccion/ordenes/{orden}/disponibilidad");
        d2!.Componentes.Single(x => x.ComponenteId == a).Falta.Should().Be(0m);
        d2.Completa.Should().BeTrue();
    }

    [Fact]
    public async Task La_demanda_de_produccion_genera_necesidades_de_compra_de_componentes()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var proveedor = (await (await cliente.PostAsJsonAsync("/proveedores", new { Nombre = "Suministros Fab SL" })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        var (a, conj, alm) = await CrearCompuestoAsync(cliente, proveedor);

        // Orden de 4 conjuntos, sin stock de componentes → necesidad de comprar 8 de A.
        await cliente.PostAsJsonAsync("/produccion/ordenes", new { ProductoId = conj, Cantidad = 4m, AlmacenId = alm });

        var nec = await cliente.GetFromJsonAsync<List<NecesidadResp>>("/compras/reposicion");
        var n = nec!.Single(x => x.ProductoId == a);
        (n.Cantidad, n.Produccion).Should().Be((8m, 8m));
        n.ProveedorHabitualId.Should().Be(proveedor);
    }
}
