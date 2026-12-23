using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Pruebas del ciclo de venta: pedido → albarán de entrega → factura.</summary>
public sealed class VentasCicloEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public VentasCicloEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record LineaPedidoResp(Guid Id, string Descripcion, decimal Cantidad, decimal CantidadServida, decimal CantidadFacturada, decimal PendienteServir);
    private sealed record PedidoResp(Guid Id, string Estado, string NumeroCompleto, string ClienteNombre, decimal Total, bool ServidoCompleto, Guid? FacturaId, List<LineaPedidoResp> Lineas);
    private sealed record AlbaranResp(Guid Id, string NumeroCompleto, List<System.Text.Json.JsonElement> Lineas);
    private sealed record FacturaResp(Guid Id, string NumeroCompleto, decimal Total);

    private static async Task<Guid> CrearClienteAsync(HttpClient c, string nombre = "Cliente Ventas SL") =>
        (await (await c.PostAsJsonAsync("/clientes", new { Nombre = nombre, NifFiscal = "B12345674" })).Content.ReadFromJsonAsync<IdResp>())!.Id;

    private static async Task<PedidoResp> CrearPedidoAsync(HttpClient c, Guid clienteId)
    {
        var r = await c.PostAsJsonAsync("/pedidos-venta", new
        {
            ClienteId = clienteId,
            Lineas = new[]
            {
                new { Descripcion = "Servicio A", Cantidad = 2m, PrecioUnitario = 500m, CodigoIva = "IVA21", PorcentajeDescuento = 0m },
                new { Descripcion = "Servicio B", Cantidad = 1m, PrecioUnitario = 200m, CodigoIva = "IVA21", PorcentajeDescuento = 0m },
            },
        });
        r.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await r.Content.ReadFromJsonAsync<PedidoResp>())!;
    }

    [Fact]
    public async Task Crear_pedido_calcula_el_total_y_arranca_en_borrador()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = await CrearClienteAsync(cliente);
        var pedido = await CrearPedidoAsync(cliente, clienteId);

        pedido.Estado.Should().Be("Borrador");
        pedido.Total.Should().Be(1200m); // 2·500 + 1·200
        pedido.Lineas.Should().HaveCount(2);
    }

    [Fact]
    public async Task No_se_puede_facturar_un_pedido_sin_confirmar()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = await CrearClienteAsync(cliente);
        var pedido = await CrearPedidoAsync(cliente, clienteId);

        var r = await cliente.PostAsJsonAsync($"/pedidos-venta/{pedido.Id}/facturar", new { });
        r.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task El_albaran_actualiza_lo_servido_del_pedido()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = await CrearClienteAsync(cliente);
        var pedido = await CrearPedidoAsync(cliente, clienteId);
        (await cliente.PostAsync($"/pedidos-venta/{pedido.Id}/confirmar", null)).StatusCode.Should().Be(HttpStatusCode.OK);

        var lineaA = pedido.Lineas.Single(l => l.Descripcion == "Servicio A");
        var entrega = await cliente.PostAsJsonAsync($"/pedidos-venta/{pedido.Id}/entregar", new
        {
            Lineas = new[] { new { LineaPedidoId = lineaA.Id, Cantidad = 1m } },
        });
        entrega.StatusCode.Should().Be(HttpStatusCode.OK);

        var recargado = await cliente.GetFromJsonAsync<PedidoResp>($"/pedidos-venta/{pedido.Id}");
        recargado!.Estado.Should().Be("Servido");
        recargado.Lineas.Single(l => l.Id == lineaA.Id).CantidadServida.Should().Be(1m);
        recargado.ServidoCompleto.Should().BeFalse();

        var albaranes = await cliente.GetFromJsonAsync<List<AlbaranResp>>($"/pedidos-venta/{pedido.Id}/albaranes");
        albaranes!.Should().HaveCount(1);
    }

    [Fact]
    public async Task No_se_puede_entregar_mas_de_lo_pedido()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = await CrearClienteAsync(cliente);
        var pedido = await CrearPedidoAsync(cliente, clienteId);
        await cliente.PostAsync($"/pedidos-venta/{pedido.Id}/confirmar", null);

        var lineaB = pedido.Lineas.Single(l => l.Descripcion == "Servicio B"); // cantidad 1
        var r = await cliente.PostAsJsonAsync($"/pedidos-venta/{pedido.Id}/entregar", new
        {
            Lineas = new[] { new { LineaPedidoId = lineaB.Id, Cantidad = 5m } },
        });
        r.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Facturar_un_pedido_confirmado_genera_una_factura_real_y_lo_enlaza()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = await CrearClienteAsync(cliente);
        var pedido = await CrearPedidoAsync(cliente, clienteId);
        await cliente.PostAsync($"/pedidos-venta/{pedido.Id}/confirmar", null);

        var facturar = await cliente.PostAsJsonAsync($"/pedidos-venta/{pedido.Id}/facturar", new { });
        facturar.StatusCode.Should().Be(HttpStatusCode.Created);
        var factura = (await facturar.Content.ReadFromJsonAsync<FacturaResp>())!;
        factura.Total.Should().Be(1452m); // 1200 base + 21% IVA

        // La factura existe en el listado de facturas y el pedido queda enlazado y facturado.
        var recargado = await cliente.GetFromJsonAsync<PedidoResp>($"/pedidos-venta/{pedido.Id}");
        recargado!.Estado.Should().Be("Facturado");
        recargado.FacturaId.Should().Be(factura.Id);

        // No se puede facturar dos veces.
        (await cliente.PostAsJsonAsync($"/pedidos-venta/{pedido.Id}/facturar", new { })).StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    private sealed record ProductoIdResp(Guid Id);
    private sealed record AlmacenResp(Guid Id, string Codigo, string Nombre);
    private sealed record DispAlmResp(Guid AlmacenId, decimal Fisico, decimal Reservado, decimal Disponible);
    private sealed record DisponibilidadResp(Guid ProductoId, decimal FisicoTotal, decimal ReservadoTotal, decimal DisponibleTotal, List<DispAlmResp> PorAlmacen);
    private sealed record ReservaResp(Guid Id, Guid AlmacenId, decimal Cantidad, string OrigenTipo, Guid? OrigenId, string? Referencia, string Estado);
    private sealed record ReservasResp(List<ReservaResp> Reservas);

    private static async Task<(Guid ProductoId, Guid AlmacenId, PedidoResp Pedido)> CrearPedidoConStockAsync(HttpClient c, decimal stock, decimal pedido)
    {
        var clienteId = await CrearClienteAsync(c);
        var prod = (await (await c.PostAsJsonAsync("/productos", new { Nombre = "Artículo reservable", PrecioUnitario = 10m, CodigoIva = "IVA21" })).Content.ReadFromJsonAsync<ProductoIdResp>())!;
        var alm = (await (await c.PostAsJsonAsync("/inventario/almacenes", new { Codigo = "ENG", Nombre = "Enganche" })).Content.ReadFromJsonAsync<AlmacenResp>())!;
        await c.PostAsJsonAsync("/inventario/entrada", new { ProductoId = prod.Id, AlmacenId = alm.Id, Cantidad = stock });

        var r = await c.PostAsJsonAsync("/pedidos-venta", new
        {
            ClienteId = clienteId,
            Lineas = new[] { new { ProductoId = prod.Id, Descripcion = "Artículo reservable", Cantidad = pedido, PrecioUnitario = 10m, CodigoIva = "IVA21", PorcentajeDescuento = 0m } },
        });
        r.StatusCode.Should().Be(HttpStatusCode.Created);
        return (prod.Id, alm.Id, (await r.Content.ReadFromJsonAsync<PedidoResp>())!);
    }

    [Fact]
    public async Task Confirmar_un_pedido_reserva_el_stock_de_sus_articulos()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (prodId, _, pedido) = await CrearPedidoConStockAsync(cliente, stock: 10m, pedido: 4m);

        // Antes de confirmar no hay reserva alguna.
        (await cliente.GetFromJsonAsync<DisponibilidadResp>($"/inventario/disponibilidad/{prodId}"))!.DisponibleTotal.Should().Be(10m);

        (await cliente.PostAsync($"/pedidos-venta/{pedido.Id}/confirmar", null)).StatusCode.Should().Be(HttpStatusCode.OK);

        // El disponible baja en la cantidad del pedido y la reserva queda enganchada al pedido.
        var disp = await cliente.GetFromJsonAsync<DisponibilidadResp>($"/inventario/disponibilidad/{prodId}");
        disp!.ReservadoTotal.Should().Be(4m);
        disp.DisponibleTotal.Should().Be(6m);

        var reservas = (await cliente.GetFromJsonAsync<ReservasResp>($"/inventario/reservas?estado=Activa&productoId={prodId}"))!.Reservas;
        var reserva = reservas!.Single();
        reserva.OrigenTipo.Should().Be("PedidoVenta");
        reserva.OrigenId.Should().Be(pedido.Id);
        reserva.Referencia.Should().Be(pedido.NumeroCompleto);
        reserva.Cantidad.Should().Be(4m);
    }

    [Fact]
    public async Task Cancelar_un_pedido_libera_su_reserva_de_stock()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (prodId, _, pedido) = await CrearPedidoConStockAsync(cliente, stock: 10m, pedido: 4m);
        await cliente.PostAsync($"/pedidos-venta/{pedido.Id}/confirmar", null);
        (await cliente.GetFromJsonAsync<DisponibilidadResp>($"/inventario/disponibilidad/{prodId}"))!.DisponibleTotal.Should().Be(6m);

        (await cliente.PostAsync($"/pedidos-venta/{pedido.Id}/cancelar", null)).StatusCode.Should().Be(HttpStatusCode.OK);

        // Al cancelar, el stock vuelve a estar disponible y no quedan reservas activas.
        var disp = await cliente.GetFromJsonAsync<DisponibilidadResp>($"/inventario/disponibilidad/{prodId}");
        disp!.ReservadoTotal.Should().Be(0m);
        disp.DisponibleTotal.Should().Be(10m);
        (await cliente.GetFromJsonAsync<ReservasResp>($"/inventario/reservas?estado=Activa&productoId={prodId}"))!.Reservas.Should().BeEmpty();
    }

    [Fact]
    public async Task Facturar_un_pedido_libera_la_reserva_porque_la_factura_da_salida_real()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (prodId, _, pedido) = await CrearPedidoConStockAsync(cliente, stock: 10m, pedido: 4m);
        await cliente.PostAsync($"/pedidos-venta/{pedido.Id}/confirmar", null);

        (await cliente.PostAsJsonAsync($"/pedidos-venta/{pedido.Id}/facturar", new { })).StatusCode.Should().Be(HttpStatusCode.Created);

        // Al facturar, la reserva soft se libera (la factura es ya la salida real): el disponible NO queda
        // restado dos veces, sino que coincide con el físico y no quedan reservas activas del pedido.
        var disp = await cliente.GetFromJsonAsync<DisponibilidadResp>($"/inventario/disponibilidad/{prodId}");
        disp!.ReservadoTotal.Should().Be(0m);
        disp.DisponibleTotal.Should().Be(disp.FisicoTotal);
        (await cliente.GetFromJsonAsync<ReservasResp>($"/inventario/reservas?estado=Activa&productoId={prodId}"))!.Reservas.Should().BeEmpty();
    }

    [Fact]
    public async Task El_albaran_da_salida_real_de_stock_y_consume_la_reserva()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (prodId, _, pedido) = await CrearPedidoConStockAsync(cliente, stock: 10m, pedido: 4m);
        await cliente.PostAsync($"/pedidos-venta/{pedido.Id}/confirmar", null);
        var lineaId = pedido.Lineas.Single().Id;

        // Físico 10, reservado 4, disponible 6 tras confirmar.
        var d0 = await cliente.GetFromJsonAsync<DisponibilidadResp>($"/inventario/disponibilidad/{prodId}");
        (d0!.FisicoTotal, d0.ReservadoTotal, d0.DisponibleTotal).Should().Be((10m, 4m, 6m));

        // Entrega parcial de 1: el físico baja a 9 y la reserva viva se reduce a 3 (disponible sigue en 6).
        (await cliente.PostAsJsonAsync($"/pedidos-venta/{pedido.Id}/entregar", new
        {
            Lineas = new[] { new { LineaPedidoId = lineaId, Cantidad = 1m } },
        })).StatusCode.Should().Be(HttpStatusCode.OK);
        var d1 = await cliente.GetFromJsonAsync<DisponibilidadResp>($"/inventario/disponibilidad/{prodId}");
        d1!.FisicoTotal.Should().Be(9m);
        d1.ReservadoTotal.Should().Be(3m);
        d1.DisponibleTotal.Should().Be(6m);

        // Entrega del resto (3): físico 6, sin reservas vivas y pedido servido por completo.
        (await cliente.PostAsJsonAsync($"/pedidos-venta/{pedido.Id}/entregar", new
        {
            Lineas = new[] { new { LineaPedidoId = lineaId, Cantidad = 3m } },
        })).StatusCode.Should().Be(HttpStatusCode.OK);
        var d2 = await cliente.GetFromJsonAsync<DisponibilidadResp>($"/inventario/disponibilidad/{prodId}");
        d2!.FisicoTotal.Should().Be(6m);
        d2.ReservadoTotal.Should().Be(0m);
        d2.DisponibleTotal.Should().Be(6m);

        var recargado = await cliente.GetFromJsonAsync<PedidoResp>($"/pedidos-venta/{pedido.Id}");
        recargado!.ServidoCompleto.Should().BeTrue();
        (await cliente.GetFromJsonAsync<ReservasResp>($"/inventario/reservas?estado=Activa&productoId={prodId}"))!.Reservas.Should().BeEmpty();
    }

    [Fact]
    public async Task Se_puede_crear_un_pedido_desde_un_presupuesto()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = await CrearClienteAsync(cliente);

        var presu = await (await cliente.PostAsJsonAsync("/presupuestos", new
        {
            ClienteId = clienteId,
            Validez = "2026-12-31",
            Lineas = new[] { new { Descripcion = "Consultoría", Cantidad = 10m, PrecioUnitario = 100m, CodigoIva = "IVA21", PorcentajeDescuento = 0m } },
        })).Content.ReadFromJsonAsync<IdResp>();

        var r = await cliente.PostAsJsonAsync("/pedidos-venta/desde-presupuesto", new { PresupuestoId = presu!.Id });
        r.StatusCode.Should().Be(HttpStatusCode.Created);
        var pedido = (await r.Content.ReadFromJsonAsync<PedidoResp>())!;
        pedido.Total.Should().Be(1000m);
        pedido.Lineas.Should().ContainSingle(l => l.Descripcion == "Consultoría");
    }
}
