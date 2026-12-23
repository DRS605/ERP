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
    private sealed record NecesidadResp(Guid ProductoId, string Nombre, string Motivo, decimal Ventas, decimal Fisico,
        decimal PorRecibir, decimal Cantidad, Guid? ProveedorHabitualId, string? ProveedorNombre, decimal PrecioCompra);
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
        var nec = await cliente.GetFromJsonAsync<List<NecesidadResp>>("/compras/reposicion");
        var n = nec!.Single(x => x.ProductoId == prod.Id);
        n.Motivo.Should().Be("SinCubrir");
        n.Ventas.Should().Be(12m);
        n.Fisico.Should().Be(5m);
        n.PorRecibir.Should().Be(0m);
        n.Cantidad.Should().Be(7m);
        n.ProveedorHabitualId.Should().Be(proveedor.Id);
        n.ProveedorNombre.Should().Be("Suministros Centro SL");

        // Generar encargos: un pedido de compra al proveedor habitual con 7 unidades al precio de compra.
        var gen = (await (await cliente.PostAsJsonAsync("/compras/reposicion/generar", new { })).Content.ReadFromJsonAsync<EncargosResp>())!;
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
        var nec2 = await cliente.GetFromJsonAsync<List<NecesidadResp>>("/compras/reposicion");
        nec2!.Should().NotContain(x => x.ProductoId == prod.Id);
    }

    private sealed record LineaCompraFull(Guid Id, Guid? ProductoId, decimal Cantidad);
    private sealed record PedidoCompraFull(Guid Id, string Estado, List<LineaCompraFull> Lineas);
    private sealed record DispAlmResp(Guid AlmacenId, decimal Fisico, decimal Reservado, decimal Disponible);
    private sealed record DisponibilidadResp(Guid ProductoId, decimal FisicoTotal, decimal ReservadoTotal, decimal DisponibleTotal, List<DispAlmResp> PorAlmacen);
    private sealed record ReservaResp(Guid Id, decimal Cantidad, string OrigenTipo, Guid? OrigenId, string Estado);
    private sealed record ReservasResp(List<ReservaResp> Reservas);

    [Fact]
    public async Task Recibir_el_encargo_reserva_el_stock_al_pedido_de_venta_que_lo_origino()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var proveedor = (await (await cliente.PostAsJsonAsync("/proveedores", new { Nombre = "Mayorista Norte SL" })).Content.ReadFromJsonAsync<IdResp>())!;
        var comprador = (await (await cliente.PostAsJsonAsync("/clientes", new { Nombre = "Tienda SL", NifFiscal = "B12345674" })).Content.ReadFromJsonAsync<IdResp>())!;
        var prod = (await (await cliente.PostAsJsonAsync("/productos", new { Nombre = "Bobina", PrecioUnitario = 10m, PrecioCompra = 2m, ProveedorHabitualId = proveedor.Id, CodigoIva = "IVA21" })).Content.ReadFromJsonAsync<IdResp>())!;
        var alm = (await (await cliente.PostAsJsonAsync("/inventario/almacenes", new { Codigo = "AS", Nombre = "Asig" })).Content.ReadFromJsonAsync<AlmacenResp>())!;
        await cliente.PostAsJsonAsync("/inventario/entrada", new { ProductoId = prod.Id, AlmacenId = alm.Id, Cantidad = 5m });

        // Pedido de venta de 12: al confirmar reserva los 5 que hay; quedan 7 sin cubrir.
        var pv = (await (await cliente.PostAsJsonAsync("/pedidos-venta", new
        {
            ClienteId = comprador.Id,
            Lineas = new[] { new { ProductoId = prod.Id, Descripcion = "Bobina", Cantidad = 12m, PrecioUnitario = 10m, CodigoIva = "IVA21", PorcentajeDescuento = 0m } },
        })).Content.ReadFromJsonAsync<IdResp>())!;
        await cliente.PostAsync($"/pedidos-venta/{pv.Id}/confirmar", null);
        var d0 = await cliente.GetFromJsonAsync<DisponibilidadResp>($"/inventario/disponibilidad/{prod.Id}");
        (d0!.FisicoTotal, d0.ReservadoTotal, d0.DisponibleTotal).Should().Be((5m, 5m, 0m));

        // Generar el encargo (7) y confirmarlo.
        var gen = (await (await cliente.PostAsJsonAsync("/compras/reposicion/generar", new { })).Content.ReadFromJsonAsync<EncargosResp>())!;
        var pedidoCompraId = gen.Pedidos.Single().Id;
        var pc = (await cliente.GetFromJsonAsync<PedidoCompraFull>($"/compras/pedidos/{pedidoCompraId}"))!;
        var lineaCompra = pc.Lineas.Single(l => l.ProductoId == prod.Id);
        lineaCompra.Cantidad.Should().Be(7m);
        (await cliente.PostAsync($"/compras/pedidos/{pedidoCompraId}/confirmar", null)).StatusCode.Should().Be(HttpStatusCode.OK);

        // Recibir el encargo en el almacén: entra el stock y se asigna (reserva) al pedido de venta que lo originó.
        var recibir = await cliente.PostAsJsonAsync($"/compras/pedidos/{pedidoCompraId}/recibir", new
        {
            AlmacenId = alm.Id,
            Lineas = new[] { new { LineaPedidoId = lineaCompra.Id, Cantidad = 7m } },
        });
        recibir.StatusCode.Should().Be(HttpStatusCode.Created);

        // Físico 12, todo reservado (5 + 7) para el pedido de venta; disponible 0.
        var d1 = await cliente.GetFromJsonAsync<DisponibilidadResp>($"/inventario/disponibilidad/{prod.Id}");
        d1!.FisicoTotal.Should().Be(12m);
        d1.ReservadoTotal.Should().Be(12m);
        d1.DisponibleTotal.Should().Be(0m);

        var reservas = (await cliente.GetFromJsonAsync<ReservasResp>($"/inventario/reservas?estado=Activa&productoId={prod.Id}"))!.Reservas;
        reservas!.Where(r => r.OrigenTipo == "PedidoVenta" && r.OrigenId == pv.Id).Sum(r => r.Cantidad).Should().Be(12m);
    }

    [Fact]
    public async Task Los_articulos_sin_proveedor_habitual_no_se_encargan_y_se_informan_aparte()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cli = (await (await cliente.PostAsJsonAsync("/clientes", new { Nombre = "Otro Cliente SL", NifFiscal = "B12345674" })).Content.ReadFromJsonAsync<IdResp>())!;
        // Artículo SIN proveedor habitual.
        var prod = (await (await cliente.PostAsJsonAsync("/productos", new { Nombre = "Pieza suelta", Tipo = "Bien", PrecioUnitario = 5m, PrecioCompra = 1m, CodigoIva = "IVA21" })).Content.ReadFromJsonAsync<IdResp>())!;

        var pv = (await (await cliente.PostAsJsonAsync("/pedidos-venta", new
        {
            ClienteId = cli.Id,
            Lineas = new[] { new { ProductoId = prod.Id, Descripcion = "Pieza suelta", Cantidad = 3m, PrecioUnitario = 5m, CodigoIva = "IVA21", PorcentajeDescuento = 0m } },
        })).Content.ReadFromJsonAsync<IdResp>())!;
        await cliente.PostAsync($"/pedidos-venta/{pv.Id}/confirmar", null);

        var gen = (await (await cliente.PostAsJsonAsync("/compras/reposicion/generar", new { })).Content.ReadFromJsonAsync<EncargosResp>())!;
        gen.Pedidos.Should().BeEmpty();
        gen.SinProveedor.Should().ContainSingle(n => n.ProductoId == prod.Id && n.Cantidad == 3m);
    }
}
