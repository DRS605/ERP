using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// B0-13: un precio con 4 decimales sale de la base de datos igual que entró, en la ficha del artículo,
/// su histórico, sus proveedores, la tarifa, el pedido de compra, el pedido de venta y la factura.
/// Antes la ficha, el histórico y el pedido de compra lo guardaban con 2 decimales sin avisar. Las líneas
/// de venta guardan 6: un precio por miles repartido entre sus unidades no cabe en 4.
/// </summary>
public sealed class PreciosCuatroDecimalesTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public PreciosCuatroDecimalesTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record ProveedorArticuloResp(Guid ProveedorId, decimal PrecioCompra);
    private sealed record ProductoResp(Guid Id, decimal PrecioUnitario, decimal PrecioCompra, decimal PrecioCompraPorUnidadCompra);
    private sealed record HistoricoResp(decimal PrecioVenta, decimal PrecioCompra);
    private sealed record PrecioHoyResp(decimal Precio, decimal Neto);

    private sealed record LineaTarifaResp(Guid ProductoId, PrecioHoyResp Hoy);
    private sealed record LineaCompraResp(decimal PrecioUnitario, decimal Importe);
    private sealed record PedidoCompraResp(Guid Id, decimal Total, List<LineaCompraResp> Lineas);
    private sealed record LineaVentaResp(decimal PrecioUnitario, decimal Base);
    private sealed record PedidoVentaResp(Guid Id, decimal Total, List<LineaVentaResp> Lineas);
    private sealed record LineaFacturaResp(decimal PrecioUnitario, decimal Base);
    private sealed record FacturaResp(Guid Id, decimal BaseImponible, List<LineaFacturaResp> Lineas);

    [Fact]
    public async Task La_ficha_el_historico_y_los_proveedores_guardan_cuatro_decimales()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var proveedor = (await (await c.PostAsJsonAsync("/proveedores", new { Nombre = "Tornillería Ebro SL" })).Content.ReadFromJsonAsync<IdResp>())!.Id;

        var alta = await c.PostAsJsonAsync("/productos", new
        {
            Nombre = "Tornillo M4", PrecioUnitario = 0.1234m, PrecioCompra = 0.0567m, CodigoIva = "IVA21", Tipo = "Bien", UnidadCompra = "caja", FactorCompra = 12m,
        });
        alta.StatusCode.Should().Be(HttpStatusCode.Created, await alta.Content.ReadAsStringAsync());
        var id = (await alta.Content.ReadFromJsonAsync<IdResp>())!.Id;

        var leido = await c.GetFromJsonAsync<ProductoResp>($"/productos/{id}");
        leido!.PrecioUnitario.Should().Be(0.1234m);
        leido.PrecioCompra.Should().Be(0.0567m);
        leido.PrecioCompraPorUnidadCompra.Should().Be(0.6804m); // 0,0567 × 12

        (await c.PutAsJsonAsync($"/productos/{id}", new
        {
            Nombre = "Tornillo M4", PrecioUnitario = 1.2345m, PrecioCompra = 0.0089m, CodigoIva = "IVA21", Tipo = "Bien", UnidadCompra = "caja", FactorCompra = 12m,
        })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await c.PutAsJsonAsync($"/productos/{id}/proveedores", new
        {
            Proveedores = new[] { new { ProveedorId = proveedor, PrecioCompra = 0.0875m, PlazoEntregaDias = 3, CantidadMinima = 0m } },
        })).StatusCode.Should().Be(HttpStatusCode.OK);

        leido = await c.GetFromJsonAsync<ProductoResp>($"/productos/{id}");
        leido!.PrecioUnitario.Should().Be(1.2345m);
        leido.PrecioCompra.Should().Be(0.0089m);
        (await c.GetFromJsonAsync<List<ProveedorArticuloResp>>($"/productos/{id}/proveedores"))!.Single().PrecioCompra.Should().Be(0.0875m);

        var historico = await c.GetFromJsonAsync<List<HistoricoResp>>($"/productos/{id}/precios");
        historico![0].Should().Be(new HistoricoResp(1.2345m, 0.0089m));
        historico[1].Should().Be(new HistoricoResp(0.1234m, 0.0567m));
    }

    [Fact]
    public async Task La_tarifa_guarda_cuatro_decimales_y_su_neto_tambien()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var producto = (await (await c.PostAsJsonAsync("/productos", new { Nombre = "Tornillo M4", PrecioUnitario = 0.2m, CodigoIva = "IVA21" })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        var tarifa = (await (await c.PostAsJsonAsync("/tarifas", new { Nombre = "Mayorista" })).Content.ReadFromJsonAsync<IdResp>())!.Id;

        (await c.PutAsJsonAsync($"/tarifas/{tarifa}/precios", new { ProductoId = producto, Precio = 0.1234m, DescuentoPorcentaje = 10m }))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        var hoy = (await c.GetFromJsonAsync<List<LineaTarifaResp>>($"/tarifas/{tarifa}/precios"))!.Single().Hoy;
        hoy.Precio.Should().Be(0.1234m);
        hoy.Neto.Should().Be(0.1111m); // 0,11106 (antes 0,11)
    }

    [Fact]
    public async Task Los_pedidos_y_la_factura_guardan_el_precio_con_sus_decimales()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var proveedor = (await (await c.PostAsJsonAsync("/proveedores", new { Nombre = "Tornillería Ebro SL" })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        var cliente = (await (await c.PostAsJsonAsync("/clientes", new { Nombre = "Ferretería Turia SL", NifFiscal = "B12345674" })).Content.ReadFromJsonAsync<IdResp>())!.Id;

        var compra = (await (await c.PostAsJsonAsync("/compras/pedidos", new
        {
            ProveedorId = proveedor,
            Lineas = new[] { new { Descripcion = "Tornillo M4", Cantidad = 1000m, PrecioUnitario = 0.0567m } },
        })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        var compraLeida = await c.GetFromJsonAsync<PedidoCompraResp>($"/compras/pedidos/{compra}");
        compraLeida!.Lineas.Single().PrecioUnitario.Should().Be(0.0567m); // antes 0,06
        compraLeida.Lineas.Single().Importe.Should().Be(56.70m);
        compraLeida.Total.Should().Be(56.70m);

        var venta = (await (await c.PostAsJsonAsync("/pedidos-venta", new
        {
            ClienteId = cliente,
            Lineas = new[] { new { Descripcion = "Tornillo M4", Cantidad = 1000m, PrecioUnitario = 0.1234m, CodigoIva = "IVA21" } },
        })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        var ventaLeida = await c.GetFromJsonAsync<PedidoVentaResp>($"/pedidos-venta/{venta}");
        ventaLeida!.Lineas.Single().PrecioUnitario.Should().Be(0.1234m); // antes 0,12
        ventaLeida.Lineas.Single().Base.Should().Be(123.40m);

        var emitida = await c.PostAsJsonAsync("/facturas", new
        {
            ClienteId = cliente,
            Lineas = new[] { new { Descripcion = "Tornillo M4", Cantidad = 1000m, PrecioUnitario = 0.1234567m, CodigoIva = "IVA21" } },
        });
        emitida.StatusCode.Should().Be(HttpStatusCode.Created, await emitida.Content.ReadAsStringAsync());
        var factura = (await emitida.Content.ReadFromJsonAsync<FacturaResp>())!;
        var facturaLeida = await c.GetFromJsonAsync<FacturaResp>($"/facturas/{factura.Id}");

        // Un séptimo decimal se redondea a 6 antes de calcular: lo emitido y lo guardado coinciden.
        factura.Lineas.Single().PrecioUnitario.Should().Be(0.123457m);
        factura.BaseImponible.Should().Be(123.46m);
        facturaLeida!.Lineas.Single().PrecioUnitario.Should().Be(0.123457m);
        facturaLeida.BaseImponible.Should().Be(123.46m);
    }
}
