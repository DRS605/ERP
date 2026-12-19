using System.Net;
using System.Net.Http.Json;
using AlxorCore.Facturacion.Infraestructura.Persistencia.Migraciones;
using AlxorCore.Inventario.Infraestructura.Persistencia.Migraciones;
using FluentAssertions;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Npgsql;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// B0-9: un solo libro de existencias. El inventario por almacenes es el único stock; la ficha del
/// artículo lo lee y sus movimientos van al almacén por defecto; facturas, tickets y albaranes sacan por
/// FEFO; lo servido con albarán no vuelve a salir al facturar; anular devuelve al lote de donde salió;
/// y la migración traslada el stock simple anterior con su histórico.
/// </summary>
public sealed class LibroUnicoExistenciasTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public LibroUnicoExistenciasTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record ProductoResp(Guid Id, decimal Stock);
    private sealed record AlmacenResp(Guid Id, string Codigo, string Nombre);
    private sealed record UbicacionResp(Guid Id, Guid AlmacenId, string Codigo);
    private sealed record ExistenciaResp(Guid AlmacenId, string AlmacenNombre, Guid? UbicacionId, string? UbicacionCodigo, decimal Cantidad, string? Lote);
    private sealed record MovimientoResp(string Tipo, decimal Cantidad, string? Motivo, string? Referencia, string? Lote, Guid AlmacenId);
    private sealed record MovimientoStockResp(string Tipo, decimal Cantidad, decimal StockResultante, string? Motivo);
    private sealed record FacturaResp(Guid Id, string NumeroCompleto);
    private sealed record LineaPedidoResp(Guid Id);
    private sealed record PedidoResp(Guid Id, List<LineaPedidoResp> Lineas);

    private static async Task<Guid> ArticuloAsync(HttpClient c, decimal stockInicial = 0m, bool controlarStock = true, string nombre = "Naranja") =>
        (await (await c.PostAsJsonAsync("/productos", new
        {
            Nombre = nombre, PrecioUnitario = 2m, CodigoIva = "IVA4", Tipo = "Bien", ControlarStock = controlarStock, StockInicial = stockInicial,
        })).Content.ReadFromJsonAsync<IdResp>())!.Id;

    private static async Task<decimal> StockFichaAsync(HttpClient c, Guid productoId) =>
        (await c.GetFromJsonAsync<ProductoResp>($"/productos/{productoId}"))!.Stock;

    private static async Task<List<ExistenciaResp>> ExistenciasAsync(HttpClient c, Guid productoId) =>
        (await c.GetFromJsonAsync<List<ExistenciaResp>>($"/inventario/stock/producto/{productoId}"))!;

    private static async Task<List<MovimientoResp>> MovimientosAsync(HttpClient c, Guid productoId) =>
        (await c.GetFromJsonAsync<List<MovimientoResp>>($"/inventario/movimientos/producto/{productoId}"))!;

    private static async Task<Guid> ClienteAsync(HttpClient c) =>
        (await (await c.PostAsJsonAsync("/clientes", new { Nombre = "Frutas del Turia SL", NifFiscal = "B12345674" })).Content.ReadFromJsonAsync<IdResp>())!.Id;

    private static async Task<FacturaResp> FacturarAsync(HttpClient c, Guid productoId, decimal cantidad, Guid? almacenId = null)
    {
        var resp = await c.PostAsJsonAsync("/facturas", new
        {
            ClienteId = await ClienteAsync(c),
            AlmacenId = almacenId,
            Lineas = new[] { new { Cantidad = cantidad, ProductoId = productoId } },
        });
        resp.StatusCode.Should().Be(HttpStatusCode.Created, await resp.Content.ReadAsStringAsync());
        return (await resp.Content.ReadFromJsonAsync<FacturaResp>())!;
    }

    private static async Task<AlmacenResp> AlmacenAsync(HttpClient c, string codigo) =>
        (await (await c.PostAsJsonAsync("/inventario/almacenes", new { Codigo = codigo, Nombre = $"Almacén {codigo}" })).Content.ReadFromJsonAsync<AlmacenResp>())!;

    private static async Task<PedidoResp> PedidoConfirmadoAsync(HttpClient c, Guid productoId, decimal cantidad)
    {
        var pedido = (await (await c.PostAsJsonAsync("/pedidos-venta", new
        {
            ClienteId = await ClienteAsync(c),
            Lineas = new[] { new { ProductoId = productoId, Descripcion = "Naranja", Cantidad = cantidad, PrecioUnitario = 2m, CodigoIva = "IVA4" } },
        })).Content.ReadFromJsonAsync<PedidoResp>())!;
        (await c.PostAsync($"/pedidos-venta/{pedido.Id}/confirmar", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        return pedido;
    }

    private static async Task EntregarAsync(HttpClient c, PedidoResp pedido, decimal cantidad)
    {
        var resp = await c.PostAsJsonAsync($"/pedidos-venta/{pedido.Id}/entregar", new
        {
            Lineas = new[] { new { LineaPedidoId = pedido.Lineas.Single().Id, Cantidad = cantidad } },
        });
        resp.StatusCode.Should().Be(HttpStatusCode.OK, await resp.Content.ReadAsStringAsync());
    }

    private static async Task EjecutarSqlAsync(string sql)
    {
        await using var conexion = new NpgsqlConnection(FabricaApiPruebas.Conexion);
        await conexion.OpenAsync();
        await using var comando = new NpgsqlCommand(sql, conexion);
        await comando.ExecuteNonQueryAsync();
    }

    private static string SqlDe(Migration migracion) => string.Concat(migracion.UpOperations.OfType<SqlOperation>().Select(o => o.Sql));

    [Fact]
    public async Task El_stock_inicial_y_los_movimientos_de_la_ficha_van_al_almacen_por_defecto()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var producto = await ArticuloAsync(c, stockInicial: 10m);

        // Sin almacenes, la empresa estrena su «Almacén general» y el stock inicial vive allí.
        (await StockFichaAsync(c, producto)).Should().Be(10m);
        var general = (await c.GetFromJsonAsync<List<AlmacenResp>>("/inventario/almacenes"))!.Should().ContainSingle().Subject;
        general.Nombre.Should().Be("Almacén general");
        general.Codigo.Should().StartWith("GEN-");
        (await ExistenciasAsync(c, producto)).Should().ContainSingle().Which.Should().Match<ExistenciaResp>(e => e.AlmacenId == general.Id && e.Cantidad == 10m);

        // Lo que entra por el inventario lo ve la ficha: no hay un segundo libro.
        (await c.PostAsJsonAsync("/inventario/entrada", new { ProductoId = producto, AlmacenId = general.Id, Cantidad = 5m })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await StockFichaAsync(c, producto)).Should().Be(15m);

        // Los movimientos de la ficha van al inventario.
        var salida = await c.PostAsJsonAsync($"/productos/{producto}/stock", new { Tipo = "Salida", Cantidad = 3m, Motivo = "Rotura" });
        (await salida.Content.ReadFromJsonAsync<ProductoResp>())!.Stock.Should().Be(12m);
        var ajuste = await c.PostAsJsonAsync($"/productos/{producto}/stock", new { Tipo = "Ajuste", Cantidad = 20m });
        (await ajuste.Content.ReadFromJsonAsync<ProductoResp>())!.Stock.Should().Be(20m);
        (await ExistenciasAsync(c, producto)).Sum(e => e.Cantidad).Should().Be(20m);

        // El histórico de la ficha es el del inventario, con el stock tras cada movimiento.
        var historico = (await c.GetFromJsonAsync<List<MovimientoStockResp>>($"/productos/{producto}/stock"))!;
        historico.Select(m => (m.Tipo, m.Cantidad, m.StockResultante)).Should().Equal(
            ("Ajuste", 8m, 20m), ("Salida", -3m, 12m), ("Entrada", 5m, 15m), ("Entrada", 10m, 10m));
        historico[1].Motivo.Should().Be("Rotura");
        historico[3].Motivo.Should().Be("Stock inicial");
    }

    [Fact]
    public async Task La_factura_sale_por_FEFO_y_la_anulacion_devuelve_al_mismo_lote()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var producto = await ArticuloAsync(c);
        var almacen = await AlmacenAsync(c, "CAM");
        var hoy = DateOnly.FromDateTime(DateTime.UtcNow);
        await c.PostAsJsonAsync("/inventario/entrada", new { ProductoId = producto, AlmacenId = almacen.Id, Cantidad = 5m, Lote = "L-TARDE", Caducidad = hoy.AddDays(60) });
        await c.PostAsJsonAsync("/inventario/entrada", new { ProductoId = producto, AlmacenId = almacen.Id, Cantidad = 5m, Lote = "L-PRONTO", Caducidad = hoy.AddDays(10) });

        var factura = await FacturarAsync(c, producto, 6m, almacen.Id);

        var tras = await ExistenciasAsync(c, producto);
        tras.Single(e => e.Lote == "L-PRONTO").Cantidad.Should().Be(0m);
        tras.Single(e => e.Lote == "L-TARDE").Cantidad.Should().Be(4m);
        (await StockFichaAsync(c, producto)).Should().Be(4m);
        var ventas = (await MovimientosAsync(c, producto)).Where(m => m.Tipo == "Venta").ToList();
        ventas.Should().HaveCount(2).And.OnlyContain(m => m.Referencia == factura.NumeroCompleto);
        ventas.Sum(m => m.Cantidad).Should().Be(-6m);

        (await c.PostAsJsonAsync($"/facturas/{factura.Id}/anular", new { Motivo = "Error" })).StatusCode.Should().Be(HttpStatusCode.OK);

        var anulada = await ExistenciasAsync(c, producto);
        anulada.Single(e => e.Lote == "L-PRONTO").Cantidad.Should().Be(5m);
        anulada.Single(e => e.Lote == "L-TARDE").Cantidad.Should().Be(5m);
        anulada.Should().NotContain(e => e.Lote == null, "todo vuelve a su lote, nada a la existencia general");
        var devoluciones = (await MovimientosAsync(c, producto)).Where(m => m.Tipo == "DevolucionVenta").ToList();
        devoluciones.Should().HaveCount(2).And.OnlyContain(m => m.Motivo == $"Anulación de {factura.NumeroCompleto}");
    }

    [Fact]
    public async Task El_albaran_y_la_factura_del_pedido_sacan_la_mercancia_una_sola_vez()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var producto = await ArticuloAsync(c, stockInicial: 10m);
        var pedido = await PedidoConfirmadoAsync(c, producto, 4m);

        // El albarán es la salida física de lo entregado.
        await EntregarAsync(c, pedido, 3m);
        (await StockFichaAsync(c, producto)).Should().Be(7m);

        // La factura del pedido factura lo entregado (B0-10) y no lo vuelve a sacar del almacén.
        var resp = await c.PostAsJsonAsync($"/pedidos-venta/{pedido.Id}/facturar", new { });
        resp.StatusCode.Should().Be(HttpStatusCode.Created);
        var factura = (await resp.Content.ReadFromJsonAsync<FacturaResp>())!;
        (await StockFichaAsync(c, producto)).Should().Be(7m);

        // Anularla no devuelve nada: lo entregado con albarán sigue entregado.
        (await c.PostAsJsonAsync($"/facturas/{factura.Id}/anular", new { Motivo = "Error" })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await StockFichaAsync(c, producto)).Should().Be(7m);

        // Una venta directa (pedido sin albaranes) sí saca la mercancía con la factura, una sola vez.
        var directa = await PedidoConfirmadoAsync(c, producto, 2m);
        (await c.PostAsJsonAsync($"/pedidos-venta/{directa.Id}/facturar", new { })).StatusCode.Should().Be(HttpStatusCode.Created);
        (await StockFichaAsync(c, producto)).Should().Be(5m);
    }

    [Fact]
    public async Task El_albaran_saca_el_stock_de_la_ubicacion_y_el_lote_donde_esta()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var producto = await ArticuloAsync(c);
        var almacen = await AlmacenAsync(c, "UBI");
        var hueco = (await (await c.PostAsJsonAsync("/inventario/ubicaciones", new { AlmacenId = almacen.Id, Codigo = "A-01" })).Content.ReadFromJsonAsync<UbicacionResp>())!;
        await c.PostAsJsonAsync("/inventario/entrada", new { ProductoId = producto, AlmacenId = almacen.Id, UbicacionId = hueco.Id, Cantidad = 5m, Lote = "L1" });

        // La reserva del pedido no fija ubicación ni lote; antes la entrega no encontraba el stock y no lo descontaba.
        var pedido = await PedidoConfirmadoAsync(c, producto, 2m);
        await EntregarAsync(c, pedido, 2m);

        var existencias = await ExistenciasAsync(c, producto);
        existencias.Should().ContainSingle().Which.Should().Match<ExistenciaResp>(e => e.UbicacionId == hueco.Id && e.Lote == "L1" && e.Cantidad == 3m);
        (await MovimientosAsync(c, producto)).Should().Contain(m => m.Tipo == "Venta" && m.Cantidad == -2m && m.Lote == "L1" && m.Motivo == "Entrega (albarán)");
    }

    [Fact]
    public async Task Vender_sin_stock_no_bloquea_la_factura_y_deja_el_descuadre_a_la_vista()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var producto = await ArticuloAsync(c);
        var servicio = await ArticuloAsync(c, controlarStock: false, nombre: "Transporte");

        await FacturarAsync(c, producto, 2m);
        await FacturarAsync(c, servicio, 1m);

        (await StockFichaAsync(c, producto)).Should().Be(-2m);
        (await ExistenciasAsync(c, producto)).Should().ContainSingle().Which.Cantidad.Should().Be(-2m);
        (await ExistenciasAsync(c, servicio)).Should().BeEmpty("sin control de stock no hay movimientos");
    }

    [Fact]
    public async Task La_recepcion_de_compra_sin_almacen_entra_en_el_almacen_por_defecto()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var producto = await ArticuloAsync(c);
        var servicio = await ArticuloAsync(c, controlarStock: false, nombre: "Portes");
        var proveedor = (await (await c.PostAsJsonAsync("/proveedores", new { Nombre = "Cítricos Levante" })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        var pedido = (await (await c.PostAsJsonAsync("/compras/pedidos", new
        {
            ProveedorId = proveedor,
            Lineas = new[]
            {
                new { ProductoId = producto, Descripcion = "Naranja", Cantidad = 8m, PrecioUnitario = 1m },
                new { ProductoId = servicio, Descripcion = "Portes", Cantidad = 1m, PrecioUnitario = 20m },
            },
        })).Content.ReadFromJsonAsync<PedidoResp>())!;
        (await c.PostAsync($"/compras/pedidos/{pedido.Id}/confirmar", null)).StatusCode.Should().Be(HttpStatusCode.OK);

        var recibir = await c.PostAsJsonAsync($"/compras/pedidos/{pedido.Id}/recibir", new
        {
            Lineas = pedido.Lineas.Select(l => new { LineaPedidoId = l.Id, Cantidad = 1m }).ToArray(),
        });
        recibir.StatusCode.Should().Be(HttpStatusCode.Created, await recibir.Content.ReadAsStringAsync());

        (await StockFichaAsync(c, producto)).Should().Be(1m);
        (await ExistenciasAsync(c, producto)).Single().AlmacenNombre.Should().Be("Almacén general");
        (await ExistenciasAsync(c, servicio)).Should().BeEmpty();
    }

    [Fact]
    public async Task La_migracion_traslada_el_stock_simple_y_su_historico_al_inventario()
    {
        var (c, empresaId) = await Ayudas.ConEmpresaAsync(_fabrica);
        var simple = await ArticuloAsync(c, nombre: "Solo en la ficha");
        var mixto = await ArticuloAsync(c, nombre: "En los dos libros");
        var almacen = await AlmacenAsync(c, "MIX");
        await c.PostAsJsonAsync("/inventario/entrada", new { ProductoId = mixto, AlmacenId = almacen.Id, Cantidad = 7m });

        // Stock simple anterior al libro único: 10 de stock inicial, venta de 3 y entrada de 5 = 12.
        var ahora = DateTimeOffset.UtcNow;
        await EjecutarSqlAsync($"""
            INSERT INTO catalogo.existencia_simple (id, empresa_id, producto_id, cantidad, actualizado_en) VALUES
              ('{Guid.NewGuid()}', '{empresaId}', '{simple}', 12, now()),
              ('{Guid.NewGuid()}', '{empresaId}', '{mixto}', 4, now());
            INSERT INTO catalogo.movimiento_stock (id, empresa_id, producto_id, tipo, cantidad, stock_resultante, motivo, creado_en) VALUES
              ('{Guid.NewGuid()}', '{empresaId}', '{simple}', 'Entrada', 10, 10, 'Stock inicial', '{ahora.AddDays(-3):O}'),
              ('{Guid.NewGuid()}', '{empresaId}', '{simple}', 'Venta', -3, 7, 'Venta', '{ahora.AddDays(-2):O}'),
              ('{Guid.NewGuid()}', '{empresaId}', '{simple}', 'Entrada', 5, 12, 'Compra', '{ahora.AddDays(-1):O}');
            """);

        var sql = SqlDe(new UnificarLibroExistencias());
        await EjecutarSqlAsync(sql);
        await EjecutarSqlAsync(sql); // Idempotente: una segunda pasada no duplica nada.

        (await StockFichaAsync(c, simple)).Should().Be(12m);
        // Va al almacén por defecto de la empresa (el mismo que usaría la ficha): aquí ya tenía uno, no se crea otro.
        (await ExistenciasAsync(c, simple)).Should().ContainSingle().Which.AlmacenId.Should().Be(almacen.Id);
        (await c.GetFromJsonAsync<List<AlmacenResp>>("/inventario/almacenes"))!.Should().ContainSingle();
        var historico = (await c.GetFromJsonAsync<List<MovimientoStockResp>>($"/productos/{simple}/stock"))!;
        historico.Select(m => (m.Tipo, m.Cantidad, m.StockResultante, m.Motivo)).Should().Equal(
            ("Entrada", 5m, 12m, "Compra"), ("Venta", -3m, 7m, "Venta"), ("Entrada", 10m, 10m, "Stock inicial"));

        // En los dos libros manda el inventario por almacenes y queda anotada la cifra de la ficha.
        (await StockFichaAsync(c, mixto)).Should().Be(7m);
        var nota = (await c.GetFromJsonAsync<List<MovimientoStockResp>>($"/productos/{mixto}/stock"))!
            .Where(m => m.Motivo != null && m.Motivo.StartsWith("Unificación del stock", StringComparison.Ordinal)).Should().ContainSingle().Subject;
        nota.Cantidad.Should().Be(0m);
        nota.Motivo.Should().Contain("(7)").And.Contain("decía 4");
    }

    [Fact]
    public async Task La_migracion_marca_como_entregado_lo_que_las_facturas_antiguas_sirvieron_con_albaran()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var producto = await ArticuloAsync(c, stockInicial: 10m);
        var pedido = await PedidoConfirmadoAsync(c, producto, 4m);
        await EntregarAsync(c, pedido, 3m);
        var factura = (await (await c.PostAsJsonAsync($"/pedidos-venta/{pedido.Id}/facturar", new { })).Content.ReadFromJsonAsync<FacturaResp>())!;

        // Una factura de antes de B0-9 facturaba todo lo pedido (4) y no sabía qué se había entregado (3).
        await EjecutarSqlAsync($"UPDATE facturacion.linea_factura SET cantidad = 4, cantidad_entregada = 0 WHERE factura_id = '{factura.Id}';");
        await EjecutarSqlAsync(SqlDe(new LineaFacturaCantidadEntregada()));

        await using var conexion = new NpgsqlConnection(FabricaApiPruebas.Conexion);
        await conexion.OpenAsync();
        await using var consulta = new NpgsqlCommand($"SELECT cantidad_entregada FROM facturacion.linea_factura WHERE factura_id = '{factura.Id}'", conexion);
        ((decimal)(await consulta.ExecuteScalarAsync())!).Should().Be(3m);
    }
}
