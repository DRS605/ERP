using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// B0-14: lo que se sirve a un cliente (factura, ticket, albarán, picking) no sale de lotes caducados
/// por FEFO; una merma sí los da de baja. Y el recuento aplica lo contado menos la foto sobre el stock
/// de ahora, sin pisar lo movido después de abrirlo.
/// </summary>
public sealed class FefoCaducadosYRecuentoTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public FefoCaducadosYRecuentoTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private static DateOnly Hoy => DateOnly.FromDateTime(DateTime.UtcNow);

    private sealed record IdResp(Guid Id);
    private sealed record ExistenciaResp(Guid AlmacenId, Guid ProductoId, decimal Cantidad, string? Lote);
    private sealed record LineaPickingResp(string? Lote, DateOnly? Caducidad, decimal Cantidad);
    private sealed record PlanResp(decimal Solicitado, decimal Asignado, decimal Falta, decimal Caducado, List<LineaPickingResp> Lineas);
    private sealed record FefoResp(string Lote, DateOnly? Caducidad, decimal Stock, bool Caducado);
    private sealed record LineaRecuentoResp(Guid Id, decimal StockTeorico, decimal? StockActual, decimal Diferencia);
    private sealed record RecuentoResp(Guid Id, string Estado, List<LineaRecuentoResp>? Detalle);
    private sealed record ErrorResp(string? Detail, string? Title);

    private async Task<(HttpClient cli, Guid almacen, Guid prod)> ConLotesAsync(decimal caducado, decimal bueno)
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var almacen = (await (await cli.PostAsJsonAsync("/inventario/almacenes", new { Codigo = "FRIO", Nombre = "Cámara" })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        var prod = (await (await cli.PostAsJsonAsync("/productos", new
        {
            Nombre = "Yogur natural", PrecioUnitario = 1m, CodigoIva = "IVA10", Tipo = "Bien", ControlarStock = true, Seguimiento = "Lote",
        })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        (await cli.PostAsJsonAsync("/inventario/entrada", new { ProductoId = prod, AlmacenId = almacen, Cantidad = caducado, Lote = "L-VIEJO", Caducidad = Hoy.AddDays(-2) }))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        if (bueno > 0m)
        {
            (await cli.PostAsJsonAsync("/inventario/entrada", new { ProductoId = prod, AlmacenId = almacen, Cantidad = bueno, Lote = "L-NUEVO", Caducidad = Hoy.AddDays(20) }))
                .StatusCode.Should().Be(HttpStatusCode.OK);
        }

        return (cli, almacen, prod);
    }

    private static async Task<List<ExistenciaResp>> StockAsync(HttpClient cli, Guid almacen) =>
        (await cli.GetFromJsonAsync<List<ExistenciaResp>>($"/inventario/stock/almacen/{almacen}"))!;

    private static async Task FacturarAsync(HttpClient cli, Guid prod, decimal cantidad, Guid almacen)
    {
        var cliente = (await (await cli.PostAsJsonAsync("/clientes", new { Nombre = "Lácteos del Turia SL", NifFiscal = "B12345674" })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        var r = await cli.PostAsJsonAsync("/facturas", new
        {
            ClienteId = cliente,
            AlmacenId = almacen,
            Lineas = new[] { new { Cantidad = cantidad, ProductoId = prod } },
        });
        r.StatusCode.Should().Be(HttpStatusCode.Created, await r.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task La_factura_no_sirve_el_lote_caducado_aunque_sea_el_primero_en_caducar()
    {
        var (cli, almacen, prod) = await ConLotesAsync(caducado: 5m, bueno: 5m);

        await FacturarAsync(cli, prod, 4m, almacen);

        var stock = await StockAsync(cli, almacen);
        stock.Single(e => e.Lote == "L-VIEJO").Cantidad.Should().Be(5m, "lo caducado no se sirve");
        stock.Single(e => e.Lote == "L-NUEVO").Cantidad.Should().Be(1m);
    }

    [Fact]
    public async Task Con_solo_stock_caducado_la_factura_no_se_bloquea_y_el_descuadre_queda_en_el_stock_general()
    {
        var (cli, almacen, prod) = await ConLotesAsync(caducado: 5m, bueno: 0m);

        await FacturarAsync(cli, prod, 3m, almacen);

        var stock = await StockAsync(cli, almacen);
        stock.Single(e => e.Lote == "L-VIEJO").Cantidad.Should().Be(5m);
        stock.Single(e => e.Lote == null).Cantidad.Should().Be(-3m);
    }

    [Fact]
    public async Task La_merma_de_la_ficha_si_da_de_baja_el_lote_caducado()
    {
        var (cli, almacen, prod) = await ConLotesAsync(caducado: 5m, bueno: 5m);

        var r = await cli.PostAsJsonAsync($"/productos/{prod}/stock", new { Tipo = "Salida", Cantidad = 5m, Motivo = "Caducado a la basura" });
        r.IsSuccessStatusCode.Should().BeTrue(await r.Content.ReadAsStringAsync());

        var stock = await StockAsync(cli, almacen);
        stock.Single(e => e.Lote == "L-VIEJO").Cantidad.Should().Be(0m);
        stock.Single(e => e.Lote == "L-NUEVO").Cantidad.Should().Be(5m);
    }

    [Fact]
    public async Task El_picking_no_prepara_lotes_caducados_y_dice_cuanto_hay()
    {
        var (cli, almacen, prod) = await ConLotesAsync(caducado: 10m, bueno: 4m);

        var plan = (await cli.GetFromJsonAsync<PlanResp>($"/inventario/picking/plan?productoId={prod}&almacenId={almacen}&cantidad=6"))!;
        plan.Asignado.Should().Be(4m);
        plan.Falta.Should().Be(2m);
        plan.Caducado.Should().Be(10m);
        plan.Lineas.Should().ContainSingle().Which.Lote.Should().Be("L-NUEVO");

        var ejec = await cli.PostAsJsonAsync("/inventario/picking", new { ProductoId = prod, AlmacenId = almacen, Cantidad = 6m });
        ejec.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ejec.Content.ReadAsStringAsync()).Should().Contain("caducados");
        (await StockAsync(cli, almacen)).Sum(e => e.Cantidad).Should().Be(14m, "no se ha tocado nada");

        var cuatro = await cli.PostAsJsonAsync("/inventario/picking", new { ProductoId = prod, AlmacenId = almacen, Cantidad = 4m });
        cuatro.StatusCode.Should().Be(HttpStatusCode.OK, await cuatro.Content.ReadAsStringAsync());
        var stock = await StockAsync(cli, almacen);
        stock.Single(e => e.Lote == "L-VIEJO").Cantidad.Should().Be(10m);
        stock.Single(e => e.Lote == "L-NUEVO").Cantidad.Should().Be(0m);
    }

    [Fact]
    public async Task La_lista_fefo_marca_los_caducados_y_los_deja_al_final()
    {
        var (cli, _, prod) = await ConLotesAsync(caducado: 3m, bueno: 4m);

        var fefo = (await cli.GetFromJsonAsync<List<FefoResp>>($"/inventario/fefo/{prod}"))!;

        fefo.Select(f => (f.Lote, f.Caducado)).Should().Equal(("L-NUEVO", false), ("L-VIEJO", true));
    }

    [Fact]
    public async Task El_recuento_suma_la_diferencia_al_stock_de_ahora_sin_pisar_lo_movido_tras_la_foto()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var almacen = (await (await cli.PostAsJsonAsync("/inventario/almacenes", new { Codigo = "ALM1", Nombre = "Central" })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        var prod = (await (await cli.PostAsJsonAsync("/productos", new
        {
            Nombre = "Caja", PrecioUnitario = 2m, CodigoIva = "IVA21", Tipo = "Bien", ControlarStock = true,
        })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        await cli.PostAsJsonAsync("/inventario/entrada", new { ProductoId = prod, AlmacenId = almacen, Cantidad = 10m });

        // Foto: 10. Mientras se cuenta, salen 3 por un movimiento de almacén.
        var recuento = (await (await cli.PostAsJsonAsync("/inventario/recuentos", new { AlmacenId = almacen })).Content.ReadFromJsonAsync<RecuentoResp>())!;
        var linea = recuento.Detalle!.Single();
        linea.StockTeorico.Should().Be(10m);
        linea.StockActual.Should().Be(10m);
        (await cli.PostAsJsonAsync("/inventario/salida", new { ProductoId = prod, AlmacenId = almacen, Cantidad = 3m, Motivo = "Rotura" }))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        var abierto = (await cli.GetFromJsonAsync<RecuentoResp>($"/inventario/recuentos/{recuento.Id}"))!;
        abierto.Detalle!.Single().StockActual.Should().Be(7m, "la hoja avisa de lo movido desde la foto");

        // Se contaron 9 frente a la foto de 10: falta 1. El stock queda en 7 − 1 = 6, no en 9.
        await cli.PutAsJsonAsync($"/inventario/recuentos/{recuento.Id}/conteo", new { Lineas = new[] { new { LineaId = linea.Id, Cantidad = 9m } } });
        (await cli.PostAsync($"/inventario/recuentos/{recuento.Id}/aplicar", null)).StatusCode.Should().Be(HttpStatusCode.OK);

        (await StockAsync(cli, almacen)).Single(e => e.ProductoId == prod).Cantidad.Should().Be(6m);
        var aplicado = (await cli.GetFromJsonAsync<RecuentoResp>($"/inventario/recuentos/{recuento.Id}"))!;
        aplicado.Estado.Should().Be("Aplicado");
        aplicado.Detalle!.Single().StockActual.Should().BeNull("cerrado, ya no se compara");
    }
}
