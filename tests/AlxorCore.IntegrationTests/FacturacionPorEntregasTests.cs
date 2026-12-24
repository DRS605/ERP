using System.Net;
using System.Net.Http.Json;
using AlxorCore.Facturacion.Infraestructura.Persistencia.Migraciones;
using FluentAssertions;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Npgsql;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// B0-10: se factura lo entregado o recibido (no lo pedido), un pedido se factura en varias veces, un
/// presupuesto se acepta una sola vez y anular una factura o un gasto libera el pedido, el presupuesto o
/// el proyecto de origen.
/// </summary>
public sealed class FacturacionPorEntregasTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public FacturacionPorEntregasTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record ProblemaResp(string? Codigo, string? Detail);
    private sealed record LineaPedidoResp(Guid Id, decimal Cantidad, decimal CantidadServida, decimal CantidadFacturada);
    private sealed record PedidoResp(Guid Id, string Estado, Guid? FacturaId, List<Guid> FacturaIds, bool HayQueFacturar, List<LineaPedidoResp> Lineas, List<IdResp>? Presupuestos = null);
    private sealed record LineaFacturaResp(string Descripcion, decimal Cantidad, decimal Base);
    private sealed record FacturaResp(Guid Id, string NumeroCompleto, decimal BaseImponible, decimal Total, List<LineaFacturaResp> Lineas);
    private sealed record PresupuestoResp(Guid Id, string Estado, string Situacion, Guid? FacturaId);
    private sealed record ProyectoResp(Guid Id, Guid? FacturaId, decimal ImporteFacturado);
    private sealed record ProductoResp(Guid Id, decimal Stock);
    private sealed record DisponibilidadResp(decimal FisicoTotal, decimal ReservadoTotal, decimal DisponibleTotal);
    private sealed record LineaCompraResp(Guid Id, decimal Cantidad, decimal CantidadRecibida, decimal CantidadFacturada);
    private sealed record PedidoCompraResp(Guid Id, string Estado, List<Guid> GastoIds, bool HayQueFacturar, List<LineaCompraResp> Lineas);
    private sealed record GastoResp(Guid Id, decimal BaseImponible, string Estado);

    private static async Task<Guid> ClienteAsync(HttpClient c) =>
        (await (await c.PostAsJsonAsync("/clientes", new { Nombre = "Frutas del Turia SL", NifFiscal = "B12345674" })).Content.ReadFromJsonAsync<IdResp>())!.Id;

    private static async Task<Guid> ArticuloAsync(HttpClient c, decimal stockInicial) =>
        (await (await c.PostAsJsonAsync("/productos", new
        {
            Nombre = "Naranja", PrecioUnitario = 2m, CodigoIva = "IVA4", Tipo = "Bien", ControlarStock = true, StockInicial = stockInicial,
        })).Content.ReadFromJsonAsync<IdResp>())!.Id;

    private static async Task<PedidoResp> PedidoConfirmadoAsync(HttpClient c, Guid? productoId, decimal cantidad, object[]? cargos = null)
    {
        var resp = await c.PostAsJsonAsync("/pedidos-venta", new
        {
            ClienteId = await ClienteAsync(c),
            Lineas = new[] { new { ProductoId = productoId, Descripcion = "Naranja", Cantidad = cantidad, PrecioUnitario = 10m, CodigoIva = "IVA21" } },
            Cargos = cargos,
        });
        resp.StatusCode.Should().Be(HttpStatusCode.Created, await resp.Content.ReadAsStringAsync());
        var pedido = (await resp.Content.ReadFromJsonAsync<PedidoResp>())!;
        (await c.PostAsync($"/pedidos-venta/{pedido.Id}/confirmar", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        return pedido;
    }

    private static async Task EntregarAsync(HttpClient c, PedidoResp pedido, decimal cantidad) =>
        (await c.PostAsJsonAsync($"/pedidos-venta/{pedido.Id}/entregar", new
        {
            Lineas = new[] { new { LineaPedidoId = pedido.Lineas.Single().Id, Cantidad = cantidad } },
        })).StatusCode.Should().Be(HttpStatusCode.OK);

    private static async Task<FacturaResp> FacturarPedidoAsync(HttpClient c, Guid pedidoId)
    {
        var resp = await c.PostAsJsonAsync($"/pedidos-venta/{pedidoId}/facturar", new { });
        resp.StatusCode.Should().Be(HttpStatusCode.Created, await resp.Content.ReadAsStringAsync());
        return (await resp.Content.ReadFromJsonAsync<FacturaResp>())!;
    }

    private static async Task AnularAsync(HttpClient c, Guid facturaId) =>
        (await c.PostAsJsonAsync($"/facturas/{facturaId}/anular", new { Motivo = "Error" })).StatusCode.Should().Be(HttpStatusCode.OK);

    private static Task<PedidoResp?> PedidoAsync(HttpClient c, Guid id) => c.GetFromJsonAsync<PedidoResp>($"/pedidos-venta/{id}");

    [Fact]
    public async Task Se_factura_lo_entregado_y_el_pedido_se_factura_en_varias_veces()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var pedido = await PedidoConfirmadoAsync(c, null, 10m);

        await EntregarAsync(c, pedido, 4m);
        var primera = await FacturarPedidoAsync(c, pedido.Id);
        primera.BaseImponible.Should().Be(40m, "solo lo entregado: 4 × 10, no los 10 pedidos");

        var tras = (await PedidoAsync(c, pedido.Id))!;
        tras.Estado.Should().Be("Servido");
        tras.HayQueFacturar.Should().BeFalse();
        tras.Lineas.Single().CantidadFacturada.Should().Be(4m);

        // Sin nuevo albarán no hay nada que facturar.
        var otra = await c.PostAsJsonAsync($"/pedidos-venta/{pedido.Id}/facturar", new { });
        otra.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await otra.Content.ReadAsStringAsync()).Should().Contain("Entrega el resto con un albarán");

        await EntregarAsync(c, pedido, 6m);
        (await PedidoAsync(c, pedido.Id))!.HayQueFacturar.Should().BeTrue();
        var segunda = await FacturarPedidoAsync(c, pedido.Id);
        segunda.BaseImponible.Should().Be(60m);

        var final = (await PedidoAsync(c, pedido.Id))!;
        final.Estado.Should().Be("Facturado");
        final.FacturaIds.Should().Equal(primera.Id, segunda.Id);
        final.FacturaId.Should().Be(segunda.Id);
    }

    [Fact]
    public async Task Los_portes_van_solo_en_la_primera_factura_y_los_porcentuales_en_cada_una()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var pedido = await PedidoConfirmadoAsync(c, null, 10m, new object[]
        {
            new { Concepto = "Portes", Valor = 15m, CodigoIva = "IVA21", Porcentaje = false, EsAbono = false },
            new { Concepto = "Descuento comercial", Valor = 10m, CodigoIva = "IVA21", Porcentaje = true, EsAbono = true },
        });

        await EntregarAsync(c, pedido, 4m);
        var primera = await FacturarPedidoAsync(c, pedido.Id);
        primera.BaseImponible.Should().Be(40m + 15m - 4m);

        await EntregarAsync(c, pedido, 6m);
        var segunda = await FacturarPedidoAsync(c, pedido.Id);
        segunda.BaseImponible.Should().Be(60m - 6m, "los portes ya se facturaron");
        segunda.Lineas.Should().NotContain(l => l.Descripcion.Contains("Portes"));
    }

    [Fact]
    public async Task Anular_una_factura_del_pedido_lo_deja_pendiente_de_facturar_otra_vez()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var producto = await ArticuloAsync(c, 10m);
        var pedido = await PedidoConfirmadoAsync(c, producto, 10m);
        await EntregarAsync(c, pedido, 4m);
        var factura = await FacturarPedidoAsync(c, pedido.Id);

        await AnularAsync(c, factura.Id);

        var tras = (await PedidoAsync(c, pedido.Id))!;
        tras.Estado.Should().Be("Servido");
        tras.FacturaIds.Should().BeEmpty();
        tras.Lineas.Single().Should().Match<LineaPedidoResp>(l => l.CantidadServida == 4m && l.CantidadFacturada == 0m);
        tras.HayQueFacturar.Should().BeTrue();
        (await c.GetFromJsonAsync<ProductoResp>($"/productos/{producto}"))!.Stock.Should().Be(6m, "la factura no movió stock: lo sacó el albarán");

        (await FacturarPedidoAsync(c, pedido.Id)).BaseImponible.Should().Be(40m);
    }

    [Fact]
    public async Task Una_venta_directa_anulada_devuelve_el_stock_y_vuelve_a_reservarlo()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var producto = await ArticuloAsync(c, 10m);
        var pedido = await PedidoConfirmadoAsync(c, producto, 3m);
        (await c.GetFromJsonAsync<DisponibilidadResp>($"/inventario/disponibilidad/{producto}"))!.ReservadoTotal.Should().Be(3m);

        var factura = await FacturarPedidoAsync(c, pedido.Id);
        (await PedidoAsync(c, pedido.Id))!.Lineas.Single().CantidadServida.Should().Be(3m, "en la venta directa la mercancía sale con la factura");
        var disp = (await c.GetFromJsonAsync<DisponibilidadResp>($"/inventario/disponibilidad/{producto}"))!;
        disp.FisicoTotal.Should().Be(7m);
        disp.ReservadoTotal.Should().Be(0m);

        await AnularAsync(c, factura.Id);

        var tras = (await PedidoAsync(c, pedido.Id))!;
        tras.Estado.Should().Be("Confirmado");
        tras.Lineas.Single().Should().Match<LineaPedidoResp>(l => l.CantidadServida == 0m && l.CantidadFacturada == 0m);
        disp = (await c.GetFromJsonAsync<DisponibilidadResp>($"/inventario/disponibilidad/{producto}"))!;
        disp.FisicoTotal.Should().Be(10m);
        disp.ReservadoTotal.Should().Be(3m, "el pedido vuelve a tener su mercancía apartada");
    }

    [Fact]
    public async Task Un_presupuesto_se_convierte_una_sola_vez_y_cancelar_el_pedido_lo_reabre()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var presupuesto = await PresupuestoAsync(c);

        var pedido = await c.PostAsJsonAsync("/pedidos-venta/desde-presupuesto", new { PresupuestoId = presupuesto });
        pedido.StatusCode.Should().Be(HttpStatusCode.Created);
        var pedidoId = (await pedido.Content.ReadFromJsonAsync<IdResp>())!.Id;
        var leido = (await c.GetFromJsonAsync<PresupuestoResp>($"/presupuestos/{presupuesto}"))!;
        leido.Estado.Should().Be("Aceptado");
        leido.Situacion.Should().Be("EnPedido");

        (await c.PostAsJsonAsync("/pedidos-venta/desde-presupuesto", new { PresupuestoId = presupuesto })).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await c.PostAsJsonAsync($"/presupuestos/{presupuesto}/aceptar", new { })).StatusCode.Should().Be(HttpStatusCode.Conflict);

        (await c.PostAsync($"/pedidos-venta/{pedidoId}/cancelar", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await c.GetFromJsonAsync<PresupuestoResp>($"/presupuestos/{presupuesto}"))!.Estado.Should().Be("Borrador");
        (await c.PostAsJsonAsync("/pedidos-venta/desde-presupuesto", new { PresupuestoId = presupuesto })).StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Anular_la_factura_de_un_presupuesto_lo_reabre()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var presupuesto = await PresupuestoAsync(c);
        var aceptar = await c.PostAsJsonAsync($"/presupuestos/{presupuesto}/aceptar", new { });
        aceptar.StatusCode.Should().Be(HttpStatusCode.Created, await aceptar.Content.ReadAsStringAsync());
        var factura = (await aceptar.Content.ReadFromJsonAsync<FacturaResp>())!;

        await AnularAsync(c, factura.Id);

        var leido = (await c.GetFromJsonAsync<PresupuestoResp>($"/presupuestos/{presupuesto}"))!;
        leido.Estado.Should().Be("Borrador");
        leido.FacturaId.Should().BeNull();
        (await c.PostAsJsonAsync($"/presupuestos/{presupuesto}/aceptar", new { })).StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Anular_la_factura_de_un_proyecto_lo_deja_sin_facturar()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var proyecto = (await (await c.PostAsJsonAsync("/proyectos", new { Nombre = "Obra", Presupuesto = 5000m, ClienteId = cliente, ClienteNombre = "Frutas del Turia SL" }))
            .Content.ReadFromJsonAsync<IdResp>())!.Id;
        await c.PostAsJsonAsync($"/proyectos/{proyecto}/gasto", new { Concepto = "Subcontrata", Importe = 1000m });
        var factura = (await (await c.PostAsJsonAsync($"/proyectos/{proyecto}/facturar", new { PorcentajeMargen = 0m })).Content.ReadFromJsonAsync<FacturaResp>())!;

        await AnularAsync(c, factura.Id);

        var leido = (await c.GetFromJsonAsync<ProyectoResp>($"/proyectos/{proyecto}"))!;
        leido.FacturaId.Should().BeNull();
        leido.ImporteFacturado.Should().Be(0m);
        (await c.PostAsJsonAsync($"/proyectos/{proyecto}/facturar", new { PorcentajeMargen = 0m })).StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task La_compra_factura_lo_recibido_y_anular_el_gasto_lo_libera()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var proveedor = (await (await c.PostAsJsonAsync("/proveedores", new { Nombre = "Cítricos Levante" })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        var pedido = (await (await c.PostAsJsonAsync("/compras/pedidos", new
        {
            ProveedorId = proveedor,
            Lineas = new[] { new { Descripcion = "Naranja", Cantidad = 10m, PrecioUnitario = 3m } },
        })).Content.ReadFromJsonAsync<PedidoCompraResp>())!;
        await c.PostAsync($"/compras/pedidos/{pedido.Id}/confirmar", null);
        var linea = pedido.Lineas.Single().Id;

        async Task RecibirAsync(decimal cantidad) =>
            (await c.PostAsJsonAsync($"/compras/pedidos/{pedido.Id}/recibir", new { Lineas = new[] { new { LineaPedidoId = linea, Cantidad = cantidad } } }))
                .StatusCode.Should().Be(HttpStatusCode.Created);
        async Task<PedidoCompraResp> FacturarAsync()
        {
            var r = await c.PostAsJsonAsync($"/compras/pedidos/{pedido.Id}/facturar", new { CodigoIva = "IVA21", PorcentajeIrpf = 0m });
            r.StatusCode.Should().Be(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());
            return (await r.Content.ReadFromJsonAsync<PedidoCompraResp>())!;
        }

        await RecibirAsync(4m);
        var tras1 = await FacturarAsync();
        tras1.Estado.Should().Be("Recibido");
        var gasto1 = tras1.GastoIds.Single();
        (await c.GetFromJsonAsync<GastoResp>($"/gastos/{gasto1}"))!.BaseImponible.Should().Be(12m, "solo lo recibido: 4 × 3");
        (await c.PostAsJsonAsync($"/compras/pedidos/{pedido.Id}/facturar", new { CodigoIva = "IVA21" })).StatusCode.Should().Be(HttpStatusCode.Conflict);

        await RecibirAsync(6m);
        var tras2 = await FacturarAsync();
        tras2.Estado.Should().Be("Facturado");
        (await c.GetFromJsonAsync<GastoResp>($"/gastos/{tras2.GastoIds[1]}"))!.BaseImponible.Should().Be(18m);

        (await c.PostAsync($"/gastos/{gasto1}/anular", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        var liberado = (await c.GetFromJsonAsync<PedidoCompraResp>($"/compras/pedidos/{pedido.Id}"))!;
        liberado.Estado.Should().Be("Recibido");
        liberado.GastoIds.Should().Equal(tras2.GastoIds[1]);
        liberado.Lineas.Single().CantidadFacturada.Should().Be(6m);
        liberado.HayQueFacturar.Should().BeTrue();
    }

    [Fact]
    public async Task Las_migraciones_liberan_lo_facturado_con_facturas_anuladas_y_enlazan_los_pedidos_con_sus_presupuestos()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var vigente = await PedidoConfirmadoAsync(c, null, 5m);
        var facturaVigente = await FacturarPedidoAsync(c, vigente.Id);
        var anulado = await PedidoConfirmadoAsync(c, null, 2m);
        var facturaAnulada = await FacturarPedidoAsync(c, anulado.Id);
        await AnularAsync(c, facturaAnulada.Id);
        var presupuesto = await PresupuestoAsync(c);
        var desdePresupuesto = (await (await c.PostAsJsonAsync("/pedidos-venta/desde-presupuesto", new { PresupuestoId = presupuesto }))
            .Content.ReadFromJsonAsync<IdResp>())!.Id;

        // Estado de antes de B0-10: sin anotaciones por factura, el pedido de la factura anulada seguía
        // «Facturado», lo facturado sin albarán no contaba como servido y el presupuesto seguía en borrador.
        // Cada pedido guardaba solo de qué presupuesto venía, y cada presupuesto en qué pedido acabó.
        await EjecutarSqlAsync($"""
            ALTER TABLE facturacion.pedido_venta ADD COLUMN presupuesto_origen_id uuid;
            ALTER TABLE facturacion.presupuesto ADD COLUMN pedido_venta_id uuid;
            DELETE FROM facturacion.facturacion_pedido_venta WHERE pedido_venta_id IN ('{vigente.Id}', '{anulado.Id}');
            UPDATE facturacion.pedido_venta SET estado = 'Facturado', factura_id = '{facturaAnulada.Id}', factura_cargos_id = NULL WHERE id = '{anulado.Id}';
            UPDATE facturacion.pedido_venta SET factura_cargos_id = NULL WHERE id = '{vigente.Id}';
            UPDATE facturacion.linea_pedido_venta SET cantidad_facturada = cantidad, cantidad_servida = 0 WHERE pedido_venta_id IN ('{vigente.Id}', '{anulado.Id}');
            UPDATE facturacion.pedido_venta SET presupuesto_origen_id = '{presupuesto}' WHERE id = '{desdePresupuesto}';
            UPDATE facturacion.linea_pedido_venta SET presupuesto_id = NULL, linea_presupuesto_id = NULL, cantidad_presupuesto = 0 WHERE pedido_venta_id = '{desdePresupuesto}';
            UPDATE facturacion.presupuesto SET estado = 'Borrador', pedido_cargos_id = NULL WHERE id = '{presupuesto}';
            UPDATE facturacion.linea_presupuesto SET cantidad_pedida = 0 WHERE presupuesto_id = '{presupuesto}';
            """);
        try
        {
            foreach (var sql in new Migration[] { new FacturacionPorEntregasYPresupuestoUnico(), new PresupuestoPorPartes() }.Select(m => string.Concat(m.UpOperations.OfType<SqlOperation>().Select(o => o.Sql))))
            {
                await EjecutarSqlAsync(sql);
                await EjecutarSqlAsync(sql); // Idempotente.
            }
        }
        finally
        {
            await EjecutarSqlAsync("ALTER TABLE facturacion.pedido_venta DROP COLUMN presupuesto_origen_id; ALTER TABLE facturacion.presupuesto DROP COLUMN pedido_venta_id;");
        }

        var libre = (await PedidoAsync(c, anulado.Id))!;
        libre.Estado.Should().Be("Confirmado");
        libre.FacturaId.Should().BeNull();
        libre.HayQueFacturar.Should().BeTrue();

        var facturado = (await PedidoAsync(c, vigente.Id))!;
        facturado.Estado.Should().Be("Facturado");
        facturado.FacturaIds.Should().Equal(facturaVigente.Id);
        facturado.Lineas.Single().CantidadServida.Should().Be(5m);

        var p = (await c.GetFromJsonAsync<PresupuestoResp>($"/presupuestos/{presupuesto}"))!;
        p.Estado.Should().Be("Aceptado");
        p.Situacion.Should().Be("EnPedido");
        (await PedidoAsync(c, desdePresupuesto))!.Presupuestos!.Select(x => x.Id).Should().Equal(presupuesto);
        (await c.PostAsync($"/pedidos-venta/{desdePresupuesto}/cancelar", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await c.GetFromJsonAsync<PresupuestoResp>($"/presupuestos/{presupuesto}"))!.Situacion.Should().Be("Borrador", "cada línea ya sabe de cuál sale");

        // Y ahora anular la factura vigente sí deshace lo que facturó.
        await AnularAsync(c, facturaVigente.Id);
        (await PedidoAsync(c, vigente.Id))!.Estado.Should().Be("Confirmado");
    }

    private static async Task<Guid> PresupuestoAsync(HttpClient c)
    {
        var resp = await c.PostAsJsonAsync("/presupuestos", new
        {
            ClienteId = await ClienteAsync(c),
            Validez = "2026-12-31",
            Lineas = new[] { new { Descripcion = "Servicio", Cantidad = 1m, PrecioUnitario = 100m, CodigoIva = "IVA21", PorcentajeDescuento = 0m } },
        });
        resp.StatusCode.Should().Be(HttpStatusCode.Created, await resp.Content.ReadAsStringAsync());
        return (await resp.Content.ReadFromJsonAsync<IdResp>())!.Id;
    }

    private static async Task EjecutarSqlAsync(string sql)
    {
        await using var conexion = new NpgsqlConnection(FabricaApiPruebas.Conexion);
        await conexion.OpenAsync();
        await using var comando = new NpgsqlCommand(sql, conexion);
        await comando.ExecuteNonQueryAsync();
    }
}
