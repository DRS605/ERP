using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// El ERP aprende del histórico de pedidos de compra y propone: los artículos que un proveedor suele
/// suministrar (con su último precio) y los proveedores a los que se suele comprar un artículo.
/// </summary>
public sealed class SugerenciasCompraTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public SugerenciasCompraTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record SugArticulo(Guid ProductoId, string Descripcion, int Veces, decimal UltimoPrecio);
    private sealed record SugProveedor(Guid ProveedorId, string ProveedorNombre, int Veces, decimal UltimoPrecio);

    private static async Task<Guid> ProductoAsync(HttpClient c, string nombre, string referencia) =>
        (await (await c.PostAsJsonAsync("/productos", new { Nombre = nombre, Referencia = referencia, PrecioUnitario = 1m, CodigoIva = "IVA21", Tipo = "Bien" })).Content.ReadFromJsonAsync<IdResp>())!.Id;

    private static Task Pedido(HttpClient c, Guid proveedorId, Guid productoId, decimal precio, string fecha) =>
        c.PostAsJsonAsync("/compras/pedidos", new
        {
            ProveedorId = proveedorId,
            Fecha = fecha,
            Lineas = new[] { new { Descripcion = "línea", Cantidad = 1m, PrecioUnitario = precio, ProductoId = productoId } },
        });

    [Fact]
    public async Task Propone_los_articulos_habituales_de_un_proveedor_con_su_ultimo_precio()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var prov = (await (await cliente.PostAsJsonAsync("/proveedores", new { Nombre = "Suministros Ebro SL", NifFiscal = "B12345674" })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        var tornillo = await ProductoAsync(cliente, "Tornillo M8", "TOR-8");
        var tuerca = await ProductoAsync(cliente, "Tuerca M8", "TUE-8");

        // Dos pedidos del tornillo (el último a 2,50) y uno de la tuerca.
        await Pedido(cliente, prov, tornillo, 2.00m, "2026-01-10");
        await Pedido(cliente, prov, tornillo, 2.50m, "2026-03-10");
        await Pedido(cliente, prov, tuerca, 0.80m, "2026-02-01");

        var sug = await cliente.GetFromJsonAsync<List<SugArticulo>>($"/compras/sugerencias/proveedor/{prov}/articulos");

        sug!.Should().HaveCountGreaterThanOrEqualTo(2);
        sug[0].ProductoId.Should().Be(tornillo);          // el más frecuente primero
        sug[0].Veces.Should().Be(2);
        sug[0].UltimoPrecio.Should().Be(2.50m);           // aprende el último precio
        sug.Should().Contain(s => s.ProductoId == tuerca && s.Veces == 1);
    }

    [Fact]
    public async Task Propone_el_proveedor_habitual_de_un_articulo()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var prov = (await (await cliente.PostAsJsonAsync("/proveedores", new { Nombre = "Gráficas Duero SL", NifFiscal = "B12345674" })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        var papel = await ProductoAsync(cliente, "Papel A4", "PAP-A4");

        await Pedido(cliente, prov, papel, 3.10m, "2026-01-05");
        await Pedido(cliente, prov, papel, 3.30m, "2026-04-05");

        var sug = await cliente.GetFromJsonAsync<List<SugProveedor>>($"/compras/sugerencias/articulo/{papel}/proveedores");

        sug!.Should().ContainSingle(s => s.ProveedorId == prov);
        sug.Single(s => s.ProveedorId == prov).Veces.Should().Be(2);
        sug.Single(s => s.ProveedorId == prov).UltimoPrecio.Should().Be(3.30m);
        sug.Single(s => s.ProveedorId == prov).ProveedorNombre.Should().Contain("Duero");
    }
}
