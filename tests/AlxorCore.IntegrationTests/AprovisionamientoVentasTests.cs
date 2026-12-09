using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Compra bajo demanda: necesidades de compra calculadas desde los pedidos de venta y generación de encargos.</summary>
public sealed class AprovisionamientoVentasTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public AprovisionamientoVentasTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record AlmacenResp(Guid Id);
    private sealed record NecesidadResp(Guid ProductoId, string Descripcion, decimal DemandaVenta, decimal Fisico,
        decimal PendienteRecibir, decimal AComprar, Guid? ProveedorHabitualId, string? ProveedorNombre, decimal PrecioCompra);
    private sealed record LineaPedidoCompraResp(Guid? ProductoId, string Descripcion, decimal Cantidad, decimal PrecioUnitario);
    private sealed record PedidoCompraResp(Guid Id, string Estado, string NumeroCompleto, string ProveedorTexto, decimal Total, List<LineaPedidoCompraResp> Lineas);
    private sealed record EncargosResp(List<PedidoCompraResp> Pedidos, List<NecesidadResp> SinProveedor);

    [Fact]
    public async Task Necesidades_de_compra_salen_de_la_demanda_de_venta_menos_stock_y_pedidos()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var proveedor = (await (await cliente.PostAsJsonAsync("/proveedores", new { Nombre = "Suministros Centro SL" })).Content.ReadFromJsonAsync<IdResp>())!;
        var cliComprador = (await (await cliente.PostAsJsonAsync("/clientes", new { Nombre = "Cliente Final SL", NifFiscal = "B12345674" })).Content.ReadFromJsonAsync<IdResp>())!;
        var prod = (await (await cliente.PostAsJsonAsync("/productos", new { Nombre = "Caja de 12", PrecioUnitario = 10m, PrecioCompra = 2m, ProveedorHabitualId = proveedor.Id, CodigoIva = "IVA21" })).Content.ReadFromJsonAsync<IdResp>())!;

        // 5 en stock físico.
        var alm = (await (await cliente.PostAsJsonAsync("/inventario/almacenes", new { Codigo = "AP", Nombre = "Aprov" })).Content.ReadFromJsonAsync<AlmacenResp>())!;
        await cliente.PostAsJsonAsync("/inventario/entrada", new { ProductoId = prod.Id, AlmacenId = alm.Id, Cantidad = 5m });

        // Pedido de venta de 12 confirmado → demanda pendiente 12.
        var pv = (await (await cliente.PostAsJsonAsync("/pedidos-venta", new
        {
            ClienteId = cliComprador.Id,
            Lineas = new[] { new { ProductoId = prod.Id, Descripcion = "Caja de 12", Cantidad = 12m, PrecioUnitario = 10m, CodigoIva = "IVA21", PorcentajeDescuento = 0m } },
        })).Content.ReadFromJsonAsync<IdResp>())!;
        (await cliente.PostAsync($"/pedidos-venta/{pv.Id}/confirmar", null)).StatusCode.Should().Be(HttpStatusCode.OK);

        // A comprar = 12 − 5 físico − 0 pedido = 7, con el proveedor habitual del artículo.
        var nec = await cliente.GetFromJsonAsync<List<NecesidadResp>>("/compras/necesidades-venta");
        var n = nec!.Single(x => x.ProductoId == prod.Id);
        n.DemandaVenta.Should().Be(12m);
        n.Fisico.Should().Be(5m);
        n.PendienteRecibir.Should().Be(0m);
        n.AComprar.Should().Be(7m);
        n.ProveedorHabitualId.Should().Be(proveedor.Id);
        n.ProveedorNombre.Should().Be("Suministros Centro SL");

        // Generar encargos: un pedido de compra al proveedor habitual con 7 unidades al precio de compra.
        var gen = (await (await cliente.PostAsJsonAsync("/compras/necesidades-venta/generar", new { })).Content.ReadFromJsonAsync<EncargosResp>())!;
        gen.SinProveedor.Should().BeEmpty();
        gen.Pedidos.Should().HaveCount(1);
        var ped = gen.Pedidos.Single();
        ped.Estado.Should().Be("Borrador");
        ped.ProveedorTexto.Should().Be("Suministros Centro SL");
        var linea = ped.Lineas.Single(l => l.ProductoId == prod.Id);
        linea.Cantidad.Should().Be(7m);
        linea.PrecioUnitario.Should().Be(2m);
        ped.Total.Should().Be(14m); // 7 × 2

        // Una vez pedido (confirmado), ese artículo ya no aparece como necesidad: 12 − 5 − 7 = 0.
        (await cliente.PostAsync($"/compras/pedidos/{ped.Id}/confirmar", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        var nec2 = await cliente.GetFromJsonAsync<List<NecesidadResp>>("/compras/necesidades-venta");
        nec2!.Should().NotContain(x => x.ProductoId == prod.Id);
    }

    [Fact]
    public async Task Los_articulos_sin_proveedor_habitual_no_se_encargan_y_se_informan_aparte()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cli = (await (await cliente.PostAsJsonAsync("/clientes", new { Nombre = "Otro Cliente SL", NifFiscal = "B12345674" })).Content.ReadFromJsonAsync<IdResp>())!;
        // Artículo SIN proveedor habitual.
        var prod = (await (await cliente.PostAsJsonAsync("/productos", new { Nombre = "Pieza suelta", PrecioUnitario = 5m, PrecioCompra = 1m, CodigoIva = "IVA21" })).Content.ReadFromJsonAsync<IdResp>())!;

        var pv = (await (await cliente.PostAsJsonAsync("/pedidos-venta", new
        {
            ClienteId = cli.Id,
            Lineas = new[] { new { ProductoId = prod.Id, Descripcion = "Pieza suelta", Cantidad = 3m, PrecioUnitario = 5m, CodigoIva = "IVA21", PorcentajeDescuento = 0m } },
        })).Content.ReadFromJsonAsync<IdResp>())!;
        await cliente.PostAsync($"/pedidos-venta/{pv.Id}/confirmar", null);

        var gen = (await (await cliente.PostAsJsonAsync("/compras/necesidades-venta/generar", new { })).Content.ReadFromJsonAsync<EncargosResp>())!;
        gen.Pedidos.Should().BeEmpty();
        gen.SinProveedor.Should().ContainSingle(n => n.ProductoId == prod.Id && n.AComprar == 3m);
    }
}
