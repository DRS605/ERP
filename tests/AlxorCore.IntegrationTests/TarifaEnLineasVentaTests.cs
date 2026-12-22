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

    private sealed record LineaResp(string Descripcion, decimal Cantidad, decimal PrecioUnitario, decimal PorcentajeDescuento, decimal Base);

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
    public async Task El_descuento_de_la_tarifa_va_en_la_linea_y_no_mezclado_en_el_precio()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var producto = await CrearProducto(cli, "Artículo Y", 100m);
        var tarifa = (await (await cli.PostAsJsonAsync("/tarifas", new { Nombre = "Con descuento" })).Content.ReadFromJsonAsync<TarifaResp>())!.Id;
        await cli.PutAsJsonAsync($"/tarifas/{tarifa}/precios", new { ProductoId = producto, Precio = 100m, DescuentoPorcentaje = 10m });
        var clienteId = (await (await cli.PostAsJsonAsync("/clientes", new { Nombre = "Cliente dto", NifFiscal = "B12345609", TarifaId = tarifa })).Content.ReadFromJsonAsync<IdResp>())!.Id;

        var factura = (await (await cli.PostAsJsonAsync("/facturas", new { ClienteId = clienteId, Lineas = new[] { new { ProductoId = producto, Cantidad = 1m } } })).Content.ReadFromJsonAsync<FacturaResp>())!;

        factura.Lineas[0].Should().Match<LineaResp>(l => l.PrecioUnitario == 100m && l.PorcentajeDescuento == 10m && l.Base == 90m);
    }

    [Fact]
    public async Task Sin_tarifa_la_linea_sin_precio_usa_el_catalogo()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var producto = await CrearProducto(cli, "Artículo Z", 100m);
        var clienteId = (await (await cli.PostAsJsonAsync("/clientes", new { Nombre = "Cliente sin tarifa", NifFiscal = "B12345641" })).Content.ReadFromJsonAsync<IdResp>())!.Id;

        var factura = (await (await cli.PostAsJsonAsync("/facturas", new { ClienteId = clienteId, Lineas = new[] { new { ProductoId = producto, Cantidad = 1m } } })).Content.ReadFromJsonAsync<FacturaResp>())!;

        factura.Lineas[0].PrecioUnitario.Should().Be(100m);
    }

    [Fact]
    public async Task Sin_tarifa_propia_se_aplica_la_tarifa_por_defecto_del_grupo()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var producto = await CrearProducto(cli, "Artículo D", 100m);
        var defecto = (await (await cli.PostAsJsonAsync("/tarifas", new { Nombre = "PVP", EsDefecto = true })).Content.ReadFromJsonAsync<TarifaResp>())!.Id;
        await cli.PutAsJsonAsync($"/tarifas/{defecto}/precios", new { ProductoId = producto, Precio = 80m });
        // Cliente sin tarifa asignada.
        var clienteId = (await (await cli.PostAsJsonAsync("/clientes", new { Nombre = "Cliente sin tarifa propia", NifFiscal = "B12345633" })).Content.ReadFromJsonAsync<IdResp>())!.Id;

        var factura = (await (await cli.PostAsJsonAsync("/facturas", new { ClienteId = clienteId, Lineas = new[] { new { ProductoId = producto, Cantidad = 1m } } })).Content.ReadFromJsonAsync<FacturaResp>())!;

        factura.Lineas[0].PrecioUnitario.Should().Be(80m);
    }

    [Fact]
    public async Task Si_la_tarifa_del_cliente_no_tiene_el_producto_cae_a_la_tarifa_por_defecto()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var producto = await CrearProducto(cli, "Artículo DD", 100m);
        var defecto = (await (await cli.PostAsJsonAsync("/tarifas", new { Nombre = "General", EsDefecto = true })).Content.ReadFromJsonAsync<TarifaResp>())!.Id;
        await cli.PutAsJsonAsync($"/tarifas/{defecto}/precios", new { ProductoId = producto, Precio = 85m });
        // La tarifa del cliente existe pero NO contiene este producto.
        var propia = (await (await cli.PostAsJsonAsync("/tarifas", new { Nombre = "Cliente VIP" })).Content.ReadFromJsonAsync<TarifaResp>())!.Id;
        var clienteId = (await (await cli.PostAsJsonAsync("/clientes", new { Nombre = "Cliente VIP SL", NifFiscal = "B12345666", TarifaId = propia })).Content.ReadFromJsonAsync<IdResp>())!.Id;

        var factura = (await (await cli.PostAsJsonAsync("/facturas", new { ClienteId = clienteId, Lineas = new[] { new { ProductoId = producto, Cantidad = 1m } } })).Content.ReadFromJsonAsync<FacturaResp>())!;

        factura.Lineas[0].PrecioUnitario.Should().Be(85m);
    }

    [Fact]
    public async Task Un_precio_explicito_tiene_prioridad_sobre_la_tarifa()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var producto = await CrearProducto(cli, "Artículo W", 100m);
        var tarifa = (await (await cli.PostAsJsonAsync("/tarifas", new { Nombre = "Tarifa W" })).Content.ReadFromJsonAsync<TarifaResp>())!.Id;
        await cli.PutAsJsonAsync($"/tarifas/{tarifa}/precios", new { ProductoId = producto, Precio = 70m });
        var clienteId = (await (await cli.PostAsJsonAsync("/clientes", new { Nombre = "Cliente W", NifFiscal = "B12345658", TarifaId = tarifa })).Content.ReadFromJsonAsync<IdResp>())!.Id;

        var factura = (await (await cli.PostAsJsonAsync("/facturas", new { ClienteId = clienteId, Lineas = new[] { new { ProductoId = producto, Cantidad = 1m, PrecioUnitario = 55m } } })).Content.ReadFromJsonAsync<FacturaResp>())!;

        factura.Lineas[0].PrecioUnitario.Should().Be(55m);
    }

    [Fact]
    public async Task Antes_que_la_tarifa_va_el_precio_especial_del_cliente_y_la_tarifa_puede_ser_la_de_la_empresa()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var pactado = await CrearProducto(cli, "Con precio pactado", 100m);
        var otro = await CrearProducto(cli, "Sin precio pactado", 100m);
        var ficha = (await (await cli.PostAsJsonAsync("/tarifas", new { Nombre = "La de su ficha" })).Content.ReadFromJsonAsync<TarifaResp>())!.Id;
        await cli.PutAsJsonAsync($"/tarifas/{ficha}/precios", new { Precios = new[] { new { Descuento = 5m } } });
        var empresa = (await (await cli.PostAsJsonAsync("/tarifas", new { Nombre = "La de esta empresa" })).Content.ReadFromJsonAsync<TarifaResp>())!.Id;
        await cli.PutAsJsonAsync($"/tarifas/{empresa}/precios", new { Precios = new[] { new { Descuento = 20m } } });
        var clienteId = (await (await cli.PostAsJsonAsync("/clientes", new { Nombre = "Con acuerdo SL", NifFiscal = "B12345674", TarifaId = ficha })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        (await cli.PutAsJsonAsync($"/clientes/{clienteId}/condiciones", new { TarifaId = empresa })).IsSuccessStatusCode.Should().BeTrue();
        (await cli.PutAsJsonAsync("/precios-especiales/precios", new { ClienteId = clienteId, ProductoId = pactado, Precio = 62.5m })).IsSuccessStatusCode.Should().BeTrue();

        var factura = (await (await cli.PostAsJsonAsync("/facturas", new
        {
            ClienteId = clienteId,
            Lineas = new[] { new { ProductoId = pactado, Cantidad = 1m }, new { ProductoId = otro, Cantidad = 2m } },
        })).Content.ReadFromJsonAsync<FacturaResp>())!;

        factura.Lineas.Select(l => (l.Cantidad, l.PrecioUnitario, l.PorcentajeDescuento)).Should().BeEquivalentTo(new[] { (1m, 62.5m, 0m), (2m, 100m, 20m) });
    }

    [Fact]
    public async Task Cada_linea_toma_el_tramo_de_su_cantidad_y_el_dia_de_la_factura()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var producto = await CrearProducto(cli, "Con tramos", 10m);
        var tarifa = (await (await cli.PostAsJsonAsync("/tarifas", new { Nombre = "Por cantidad" })).Content.ReadFromJsonAsync<TarifaResp>())!.Id;
        var hoy = DateOnly.FromDateTime(DateTime.UtcNow);
        await cli.PutAsJsonAsync($"/tarifas/{tarifa}/precios", new
        {
            ProductoId = producto,
            Precios = new object[] { new { Precio = 9m }, new { Precio = 7m, CantidadDesde = 100m }, new { Precio = 1m, Desde = hoy.AddDays(30) } },
        });
        var clienteId = (await (await cli.PostAsJsonAsync("/clientes", new { Nombre = "Por cantidad SL", NifFiscal = "B12345674", TarifaId = tarifa })).Content.ReadFromJsonAsync<IdResp>())!.Id;

        var factura = (await (await cli.PostAsJsonAsync("/facturas", new
        {
            ClienteId = clienteId,
            Lineas = new[] { new { ProductoId = producto, Cantidad = 5m }, new { ProductoId = producto, Cantidad = 100m } },
        })).Content.ReadFromJsonAsync<FacturaResp>())!;

        factura.Lineas.Select(l => (l.Cantidad, l.PrecioUnitario)).Should().BeEquivalentTo(new[] { (5m, 9m), (100m, 7m) });
    }
}
