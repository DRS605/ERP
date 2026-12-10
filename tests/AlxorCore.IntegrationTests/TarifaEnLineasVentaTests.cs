using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Pruebas de integración de la <b>tarifa aplicada a las líneas de venta</b>: al emitir una factura con
/// una línea de artículo sin precio, el precio sale de la tarifa del cliente; si no tiene tarifa (o el
/// artículo no está en ella), sale del catálogo.
/// </summary>
public sealed class TarifaEnLineasVentaTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public TarifaEnLineasVentaTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);

    private sealed record TarifaResp(Guid Id);

    private sealed record LineaResp(string Descripcion, decimal Cantidad, decimal PrecioUnitario);

    private sealed record FacturaResp(Guid Id, List<LineaResp> Lineas);

    private static async Task<Guid> CrearProducto(HttpClient cli, string nombre, decimal precioCatalogo) =>
        (await (await cli.PostAsJsonAsync("/productos", new { Nombre = nombre, PrecioUnitario = precioCatalogo, PrecioCompra = 0m, CodigoIva = "IVA21" })).Content.ReadFromJsonAsync<IdResp>())!.Id;

    [Fact]
    public async Task La_linea_sin_precio_usa_la_tarifa_del_cliente()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var producto = await CrearProducto(cli, "Artículo X", 100m);
        var tarifa = (await (await cli.PostAsJsonAsync("/tarifas", new { Nombre = "Mayorista" })).Content.ReadFromJsonAsync<TarifaResp>())!.Id;
        await cli.PutAsJsonAsync($"/tarifas/{tarifa}/precios", new { ProductoId = producto, Precio = 70m });
        var clienteId = (await (await cli.PostAsJsonAsync("/clientes", new { Nombre = "Mayorista García SL", NifFiscal = "B12345674", TarifaId = tarifa })).Content.ReadFromJsonAsync<IdResp>())!.Id;

        var factura = (await (await cli.PostAsJsonAsync("/facturas", new { ClienteId = clienteId, Lineas = new[] { new { ProductoId = producto, Cantidad = 1m } } })).Content.ReadFromJsonAsync<FacturaResp>())!;

        factura.Lineas.Should().ContainSingle();
        factura.Lineas[0].PrecioUnitario.Should().Be(70m);
    }

    [Fact]
    public async Task La_tarifa_con_descuento_aplica_el_precio_neto()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var producto = await CrearProducto(cli, "Artículo Y", 100m);
        var tarifa = (await (await cli.PostAsJsonAsync("/tarifas", new { Nombre = "Con descuento" })).Content.ReadFromJsonAsync<TarifaResp>())!.Id;
        await cli.PutAsJsonAsync($"/tarifas/{tarifa}/precios", new { ProductoId = producto, Precio = 100m, DescuentoPorcentaje = 10m });
        var clienteId = (await (await cli.PostAsJsonAsync("/clientes", new { Nombre = "Cliente dto", NifFiscal = "B12345675", TarifaId = tarifa })).Content.ReadFromJsonAsync<IdResp>())!.Id;

        var factura = (await (await cli.PostAsJsonAsync("/facturas", new { ClienteId = clienteId, Lineas = new[] { new { ProductoId = producto, Cantidad = 1m } } })).Content.ReadFromJsonAsync<FacturaResp>())!;

        factura.Lineas[0].PrecioUnitario.Should().Be(90m);
    }

    [Fact]
    public async Task Sin_tarifa_la_linea_sin_precio_usa_el_catalogo()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var producto = await CrearProducto(cli, "Artículo Z", 100m);
        var clienteId = (await (await cli.PostAsJsonAsync("/clientes", new { Nombre = "Cliente sin tarifa", NifFiscal = "B12345661" })).Content.ReadFromJsonAsync<IdResp>())!.Id;

        var factura = (await (await cli.PostAsJsonAsync("/facturas", new { ClienteId = clienteId, Lineas = new[] { new { ProductoId = producto, Cantidad = 1m } } })).Content.ReadFromJsonAsync<FacturaResp>())!;

        factura.Lineas[0].PrecioUnitario.Should().Be(100m);
    }

    [Fact]
    public async Task Un_precio_explicito_tiene_prioridad_sobre_la_tarifa()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var producto = await CrearProducto(cli, "Artículo W", 100m);
        var tarifa = (await (await cli.PostAsJsonAsync("/tarifas", new { Nombre = "Tarifa W" })).Content.ReadFromJsonAsync<TarifaResp>())!.Id;
        await cli.PutAsJsonAsync($"/tarifas/{tarifa}/precios", new { ProductoId = producto, Precio = 70m });
        var clienteId = (await (await cli.PostAsJsonAsync("/clientes", new { Nombre = "Cliente W", NifFiscal = "B12345646", TarifaId = tarifa })).Content.ReadFromJsonAsync<IdResp>())!.Id;

        var factura = (await (await cli.PostAsJsonAsync("/facturas", new { ClienteId = clienteId, Lineas = new[] { new { ProductoId = producto, Cantidad = 1m, PrecioUnitario = 55m } } })).Content.ReadFromJsonAsync<FacturaResp>())!;

        factura.Lineas[0].PrecioUnitario.Should().Be(55m);
    }
}
