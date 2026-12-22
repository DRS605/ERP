using System.Net;
using System.Net.Http.Json;
using System.Text;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// A7a: las reglas de lote de la ficha del artículo (trazabilidad, vida útil, días mínimos al servir y orden de salida)
/// aplicadas en la recepción de compras, la venta, la fabricación y las importaciones.
/// </summary>
public sealed class LotesArticuloTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public LotesArticuloTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record ErrorResp(string Codigo, string Detail);
    private sealed record ArticuloResp(Guid Id, string Nombre, string Referencia, decimal Stock, string Seguimiento, int? VidaUtilDias, int? DiasMinimosVida, string SalidaLotes);
    private sealed record ExistenciaResp(Guid AlmacenId, decimal Cantidad, string? Lote);
    private sealed record CaducidadResp(Guid? LoteId, string Lote, DateOnly? Caducidad, decimal Stock, bool Caducado, bool Servible, int? DiasMinimosVida, string? Origen, string? LoteProveedor, string? Observaciones);
    private sealed record FefoResp(string Lote, bool Servible);
    private sealed record LoteResp(string Codigo, decimal Cantidad, DateOnly? Caducidad);
    private sealed record LineaPedidoResp(Guid Id);
    private sealed record PedidoResp(Guid Id, List<LineaPedidoResp> Lineas);
    private sealed record PorRecibirResp(Guid LineaPedidoId, decimal Pendiente, decimal FactorUnidad, string Trazabilidad, int? VidaUtilDias, int? DiasMinimosVida, string? UnidadStock);
    private sealed record LineaAlbaranResp(Guid LineaPedidoId, decimal Cantidad, List<LoteResp> Lotes);
    private sealed record AlbaranResp(Guid Id, string NumeroCompleto, string? AlmacenNombre, List<LineaAlbaranResp> Lineas, List<string>? Avisos);
    private sealed record OrdenResp(Guid Id, string NumeroCompleto, string Estado, List<LoteResp> Lotes);
    private sealed record ComponenteResp(Guid ComponenteId, decimal Necesaria, decimal Fisico, decimal Falta);
    private sealed record DisponibilidadResp(bool Completa, List<ComponenteResp> Componentes, string Trazabilidad, string? LotePropuesto, int? VidaUtilDias);
    private sealed record ImportacionResp(int Total, int Correctas, int Errores, bool Aplicado, List<string> Mensajes);

    private static DateOnly Hoy => Ayudas.Hoy;

    private static async Task<T> LeerAsync<T>(Task<HttpResponseMessage> peticion)
    {
        var r = await peticion;
        r.IsSuccessStatusCode.Should().BeTrue(await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task<ErrorResp> ErrorAsync(Task<HttpResponseMessage> peticion, HttpStatusCode estado = HttpStatusCode.BadRequest)
    {
        var r = await peticion;
        r.StatusCode.Should().Be(estado, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<ErrorResp>())!;
    }

    private static Task<ArticuloResp> ArticuloAsync(HttpClient c, string nombre, string seguimiento = "Lote", int? vidaUtil = null, int? diasMinimos = null, string? salida = null) =>
        LeerAsync<ArticuloResp>(c.PostAsJsonAsync("/productos", new
        {
            Referencia = nombre, Nombre = nombre, PrecioUnitario = 2m, PrecioCompra = 1m, CodigoIva = "IVA10", Tipo = "Bien", ControlarStock = true,
            Seguimiento = seguimiento, VidaUtilDias = vidaUtil, DiasMinimosVida = diasMinimos, SalidaLotes = salida,
        }));

    private static async Task<Guid> AlmacenAsync(HttpClient c, string codigo) =>
        (await LeerAsync<IdResp>(c.PostAsJsonAsync("/inventario/almacenes", new { Codigo = codigo, Nombre = codigo }))).Id;

    private static async Task EntrarAsync(HttpClient c, Guid articulo, Guid almacen, decimal cantidad, string lote, DateOnly? caducidad = null, DateOnly? fecha = null) =>
        await LeerAsync<object>(c.PostAsJsonAsync("/inventario/entrada", new { ProductoId = articulo, AlmacenId = almacen, Cantidad = cantidad, Lote = lote, Caducidad = caducidad, Fecha = fecha }));

    private static async Task<List<(string? Lote, decimal Cantidad)>> StockAsync(HttpClient c, Guid articulo) =>
        (await c.GetFromJsonAsync<List<ExistenciaResp>>($"/inventario/stock/producto/{articulo}"))!.Where(e => e.Cantidad != 0m).OrderBy(e => e.Lote, StringComparer.Ordinal)
            .Select(e => (e.Lote, e.Cantidad)).ToList();

    private static async Task<PedidoResp> PedidoAsync(HttpClient c, params (Guid Articulo, decimal Cantidad)[] lineas)
    {
        var pedido = await LeerAsync<PedidoResp>(c.PostAsJsonAsync("/compras/pedidos", new
        {
            ProveedorTexto = "Cooperativa",
            Lineas = lineas.Select(l => new { ProductoId = l.Articulo, Descripcion = "Género", l.Cantidad, PrecioUnitario = 1m, CodigoIva = "IVA10" }),
        }));
        (await c.PostAsync($"/compras/pedidos/{pedido.Id}/confirmar", null)).EnsureSuccessStatusCode();
        return pedido;
    }

    [Fact]
    public async Task Las_reglas_de_lote_se_guardan_en_la_ficha_y_un_cambio_parcial_no_las_borra()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var zumo = await ArticuloAsync(c, "ZUMO", vidaUtil: 90, diasMinimos: 30, salida: "Antiguedad");
        (zumo.VidaUtilDias, zumo.DiasMinimosVida, zumo.SalidaLotes).Should().Be((90, 30, "Antiguedad"));

        await LeerAsync<ArticuloResp>(c.PutAsJsonAsync($"/productos/{zumo.Id}", new { Nombre = "Zumo de naranja", PrecioUnitario = 3m }));
        var leido = await c.GetFromJsonAsync<ArticuloResp>($"/productos/{zumo.Id}");
        (leido!.Seguimiento, leido.VidaUtilDias, leido.DiasMinimosVida, leido.SalidaLotes).Should().Be(("Lote", 90, 30, "Antiguedad"));

        (await ErrorAsync(c.PutAsJsonAsync($"/productos/{zumo.Id}", new { DiasMinimosVida = 90 }))).Codigo.Should().Be("lote.dias_minimos_no_validos");

        var suelto = await LeerAsync<ArticuloResp>(c.PutAsJsonAsync($"/productos/{zumo.Id}", new { Seguimiento = "Ninguno" }));
        (suelto.VidaUtilDias, suelto.DiasMinimosVida, suelto.SalidaLotes).Should().Be((null, null, "Caducidad"));
    }

    [Fact]
    public async Task El_stock_inicial_de_un_articulo_por_lote_entra_con_su_lote_o_no_se_da_de_alta()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        object Alta(string? lote) => new
        {
            Referencia = "YOGUR", Nombre = "Yogur", PrecioUnitario = 1m, CodigoIva = "IVA10", Tipo = "Bien", ControlarStock = true, Seguimiento = "Lote", VidaUtilDias = 28,
            StockInicial = 12m, LoteInicial = lote,
        };

        (await ErrorAsync(c.PostAsJsonAsync("/productos", Alta(null)))).Codigo.Should().Be("producto.stock_inicial_sin_lote");
        var yogur = await LeerAsync<ArticuloResp>(c.PostAsJsonAsync("/productos", Alta("Y-1")));

        yogur.Stock.Should().Be(12m);
        (await StockAsync(c, yogur.Id)).Should().Equal(("Y-1", 12m));
        (await c.GetFromJsonAsync<List<CaducidadResp>>("/inventario/caducidades?dias=30"))!.Single(l => l.Lote == "Y-1").Caducidad.Should().Be(Hoy.AddDays(28));
    }

    [Fact]
    public async Task Al_recibir_una_linea_en_dos_lotes_cada_uno_entra_con_su_cantidad_y_su_caducidad()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var almacen = await AlmacenAsync(c, "REC");
        var zumo = await ArticuloAsync(c, "ZUMO", vidaUtil: 90, diasMinimos: 30);
        var bascula = await ArticuloAsync(c, "BASCULA", "Serie");
        var pedido = await PedidoAsync(c, (zumo.Id, 10m), (bascula.Id, 2m));

        var porRecibir = await c.GetFromJsonAsync<List<PorRecibirResp>>($"/compras/pedidos/{pedido.Id}/por-recibir");
        var lineaZumo = porRecibir!.Single(l => l.Trazabilidad == "Lote");
        var lineaBascula = porRecibir!.Single(l => l.Trazabilidad == "Serie");
        (lineaZumo.Pendiente, lineaZumo.VidaUtilDias, lineaZumo.DiasMinimosVida).Should().Be((10m, 90, 30));

        object Recepcion(object zumos, params string[] series) => new
        {
            AlmacenId = almacen, Referencia = "ALB-77",
            Lineas = new object[]
            {
                new { lineaZumo.LineaPedidoId, Cantidad = 10m, Lotes = zumos },
                new { lineaBascula.LineaPedidoId, Cantidad = 2m, Lotes = series.Select(s => new { Codigo = s }) },
            },
        };
        object[] zumos = [new { Codigo = "Z-1", Cantidad = 6m, Caducidad = Hoy.AddDays(45), LoteProveedor = "COOP-77" }, new { Codigo = "Z-2", Cantidad = 4m }];

        // Lo que no se puede dar entrada se dice antes de guardar el albarán.
        (await ErrorAsync(c.PostAsJsonAsync($"/compras/pedidos/{pedido.Id}/recibir", Recepcion(Array.Empty<object>(), "S1", "S2")))).Codigo.Should().Be("inventario.lote_obligatorio");
        (await ErrorAsync(c.PostAsJsonAsync($"/compras/pedidos/{pedido.Id}/recibir", Recepcion(zumos, "S1")))).Codigo.Should().Be("inventario.series_no_cuadran");
        (await c.GetFromJsonAsync<List<PorRecibirResp>>($"/compras/pedidos/{pedido.Id}/por-recibir"))!.Should().HaveCount(2, "no se ha recibido nada");
        (await StockAsync(c, zumo.Id)).Should().BeEmpty();

        var albaran = await LeerAsync<AlbaranResp>(c.PostAsJsonAsync($"/compras/pedidos/{pedido.Id}/recibir", Recepcion(zumos, "S1", "S2")));

        albaran.Avisos.Should().BeNullOrEmpty();
        albaran.AlmacenNombre.Should().Be("REC");
        albaran.Lineas.Single(l => l.LineaPedidoId == lineaZumo.LineaPedidoId).Lotes.Should().Equal(new LoteResp("Z-1", 6m, Hoy.AddDays(45)), new LoteResp("Z-2", 4m, Hoy.AddDays(90)));
        albaran.Lineas.Single(l => l.LineaPedidoId == lineaBascula.LineaPedidoId).Lotes.Select(l => l.Codigo).Should().Equal("S1", "S2");
        (await StockAsync(c, zumo.Id)).Should().Equal(("Z-1", 6m), ("Z-2", 4m));
        (await StockAsync(c, bascula.Id)).Should().Equal(("S1", 1m), ("S2", 1m));

        var ficha = (await c.GetFromJsonAsync<List<CaducidadResp>>("/inventario/caducidades?dias=60"))!.Single(l => l.Lote == "Z-1");
        (ficha.LoteProveedor, ficha.Servible, ficha.DiasMinimosVida).Should().Be(("COOP-77", true, 30));
        ficha.Origen.Should().Be($"Cooperativa · albarán {albaran.NumeroCompleto} · su albarán ALB-77");
        (await c.GetFromJsonAsync<List<PorRecibirResp>>($"/compras/pedidos/{pedido.Id}/por-recibir"))!.Should().BeEmpty();
    }

    [Fact]
    public async Task Una_venta_no_sirve_los_lotes_con_menos_vida_de_la_que_pide_el_articulo()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var almacen = await AlmacenAsync(c, "VEN");
        var zumo = await ArticuloAsync(c, "ZUMO", diasMinimos: 30);
        await EntrarAsync(c, zumo.Id, almacen, 5m, "CORTO", Hoy.AddDays(10));
        await EntrarAsync(c, zumo.Id, almacen, 5m, "LARGO", Hoy.AddDays(60));

        (await c.GetFromJsonAsync<List<FefoResp>>($"/inventario/fefo/{zumo.Id}"))!.Should().Equal(new FefoResp("LARGO", true), new FefoResp("CORTO", false));

        var cliente = (await LeerAsync<IdResp>(c.PostAsJsonAsync("/clientes", new { Nombre = "Cafetería", Nif = Ayudas.GenerarNif() }))).Id;
        await LeerAsync<IdResp>(c.PostAsJsonAsync("/facturas", new
        {
            ClienteId = cliente,
            Lineas = new[] { new { Descripcion = "Zumo", Cantidad = 3m, PrecioUnitario = 2m, CodigoIva = "IVA10", ProductoId = zumo.Id } },
        }));

        (await StockAsync(c, zumo.Id)).Should().Equal(("CORTO", 5m), ("LARGO", 2m));

        // Aparece en Caducidades aunque falten más días que los del aviso: ya no se puede servir.
        var avisos = await c.GetFromJsonAsync<List<CaducidadResp>>("/inventario/caducidades?dias=5");
        avisos!.Single(l => l.Lote == "CORTO").Servible.Should().BeFalse();
    }

    [Fact]
    public async Task Corregir_la_caducidad_de_un_lote_cambia_lo_que_se_puede_servir()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var almacen = await AlmacenAsync(c, "COR");
        var zumo = await ArticuloAsync(c, "ZUMO", diasMinimos: 30);
        await EntrarAsync(c, zumo.Id, almacen, 5m, "Z-1", Hoy.AddDays(10));
        (await ErrorAsync(c.PostAsJsonAsync("/inventario/entrada", new { ProductoId = zumo.Id, AlmacenId = almacen, Cantidad = 1m, Lote = "Z-1", Caducidad = Hoy.AddDays(100) }), HttpStatusCode.Conflict))
            .Codigo.Should().Be("lote.otra_caducidad");

        var lote = (await c.GetFromJsonAsync<List<CaducidadResp>>("/inventario/caducidades?dias=30"))!.Single();
        await LeerAsync<object>(c.PutAsJsonAsync($"/inventario/lotes/{lote.LoteId}", new { Caducidad = Hoy.AddDays(100), Observaciones = "Errata del albarán" }));

        (await c.GetFromJsonAsync<List<FefoResp>>($"/inventario/fefo/{zumo.Id}"))!.Should().Equal(new FefoResp("Z-1", true));
        var corregido = (await c.GetFromJsonAsync<List<CaducidadResp>>("/inventario/caducidades?dias=120"))!.Single();
        (corregido.Caducidad, corregido.Observaciones).Should().Be((Hoy.AddDays(100), "Errata del albarán"));

        (await ErrorAsync(c.PutAsJsonAsync($"/inventario/lotes/{lote.LoteId}", new { Caducidad = Hoy, FechaFabricacion = Hoy.AddDays(1) }))).Codigo.Should().Be("lote.fechas_no_validas");
        (await ErrorAsync(c.PutAsJsonAsync($"/inventario/lotes/{Guid.NewGuid()}", new { Caducidad = Hoy }), HttpStatusCode.NotFound)).Codigo.Should().Be("lote.no_encontrado");
    }

    [Fact]
    public async Task Una_orden_de_fabricacion_gasta_sus_componentes_por_lote_y_da_lote_a_lo_que_fabrica()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var fabrica = await AlmacenAsync(c, "FAB");
        var otro = await AlmacenAsync(c, "OTRO");
        var naranja = await ArticuloAsync(c, "NARANJA");
        var zumo = await ArticuloAsync(c, "ZUMO", vidaUtil: 60);
        (await c.PutAsJsonAsync($"/productos/{zumo.Id}/composicion", new { Componentes = new[] { new { ComponenteId = naranja.Id, Cantidad = 2m } } })).EnsureSuccessStatusCode();
        await EntrarAsync(c, naranja.Id, fabrica, 6m, "N-TARDE", Hoy.AddDays(20));
        await EntrarAsync(c, naranja.Id, fabrica, 6m, "N-PRONTO", Hoy.AddDays(3));
        await EntrarAsync(c, naranja.Id, fabrica, 50m, "N-CADUCADO", Hoy.AddDays(-1));
        await EntrarAsync(c, naranja.Id, otro, 50m, "N-OTRO", Hoy.AddDays(30));

        // Lo caducado y lo de otro almacén no cuentan: hay 12 y una orden de 10 zumos necesita 20.
        var grande = await LeerAsync<OrdenResp>(c.PostAsJsonAsync("/produccion/ordenes", new { ProductoId = zumo.Id, Cantidad = 10m, AlmacenId = fabrica }));
        var falta = await c.GetFromJsonAsync<DisponibilidadResp>($"/produccion/ordenes/{grande.Id}/disponibilidad");
        (falta!.Completa, falta.Componentes.Single().Fisico, falta.Componentes.Single().Falta, falta.Trazabilidad, falta.LotePropuesto, falta.VidaUtilDias)
            .Should().Be((false, 12m, 8m, "Lote", grande.NumeroCompleto, 60));
        (await c.PostAsync($"/produccion/ordenes/{grande.Id}/terminar", null)).IsSuccessStatusCode.Should().BeFalse();
        (await StockAsync(c, zumo.Id)).Should().BeEmpty();

        var orden = await LeerAsync<OrdenResp>(c.PostAsJsonAsync("/produccion/ordenes", new { ProductoId = zumo.Id, Cantidad = 4m, AlmacenId = fabrica }));
        var terminada = await LeerAsync<OrdenResp>(c.PostAsync($"/produccion/ordenes/{orden.Id}/terminar", null));
        orden.NumeroCompleto.Should().Be($"OF{Hoy.Year}/0002");
        terminada.Lotes.Should().Equal(new LoteResp(orden.NumeroCompleto, 4m, Hoy.AddDays(60)));
        (await StockAsync(c, zumo.Id)).Should().Equal((orden.NumeroCompleto, 4m));
        (await StockAsync(c, naranja.Id)).Should().Equal(("N-CADUCADO", 50m), ("N-OTRO", 50m), ("N-TARDE", 4m));

        // Con lotes propios, en dos tandas.
        var dos = await LeerAsync<OrdenResp>(c.PostAsJsonAsync("/produccion/ordenes", new { ProductoId = zumo.Id, Cantidad = 2m, AlmacenId = fabrica }));
        (await ErrorAsync(c.PostAsJsonAsync($"/produccion/ordenes/{dos.Id}/terminar", new { Lotes = new[] { new { Codigo = "T1", Cantidad = 1m }, new { Codigo = "T2", Cantidad = 3m } } })))
            .Codigo.Should().Be("inventario.lotes_no_cuadran");
        (await ErrorAsync(c.PostAsJsonAsync($"/produccion/ordenes/{dos.Id}/terminar", new { Fecha = Hoy.AddDays(1) }))).Codigo.Should().Be("orden.fecha_futura");
        await LeerAsync<OrdenResp>(c.PostAsJsonAsync($"/produccion/ordenes/{dos.Id}/terminar",
            new { Fecha = Hoy.AddDays(-2), Lotes = new object[] { new { Codigo = "T1", Cantidad = 1m }, new { Codigo = "T2", Cantidad = 1m, Caducidad = Hoy.AddDays(9) } } }));
        var leida = (await c.GetFromJsonAsync<List<OrdenResp>>("/produccion/ordenes"))!.Single(o => o.Id == dos.Id);
        leida.Lotes.Should().Equal(new LoteResp("T1", 1m, Hoy.AddDays(58)), new LoteResp("T2", 1m, Hoy.AddDays(9)));
    }

    // Como los guarda Excel en español: en Latin-1, no en UTF-8.
    private static string Base64(string csv) => Convert.ToBase64String(Encoding.Latin1.GetBytes(csv));

    [Fact]
    public async Task Las_importaciones_leen_el_lote_y_dicen_lo_que_no_ha_podido_entrar()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var articulos = await LeerAsync<ImportadosResp>(c.PostAsJsonAsync("/productos/importar", new
        {
            Previsualizar = false,
            Contenido = "nombre;referencia;precio;coste;tipo;trazabilidad;vida util;dias minimos;salida de lotes\nYogur;YOG;1;0,5;bien;lote;28;7;fifo\nNata;NATA;2;1;bien;lote;;;\n",
        }));
        articulos.Errores.Should().BeEmpty();
        articulos.Importadas.Should().Be(2);
        var lista = (await c.GetFromJsonAsync<List<ArticuloResp>>("/productos"))!;
        var yogur = lista.Single(p => p.Referencia == "YOG");
        (yogur.Seguimiento, yogur.VidaUtilDias, yogur.DiasMinimosVida, yogur.SalidaLotes).Should().Be(("Lote", 28, 7, "Antiguedad"));
        var nata = lista.Single(p => p.Referencia == "NATA");
        foreach (var id in new[] { yogur.Id, nata.Id })
        {
            await LeerAsync<ArticuloResp>(c.PutAsJsonAsync($"/productos/{id}", new { ControlarStock = true, Seguimiento = "Lote" }));
        }

        var caduca = Hoy.AddDays(20);
        var factura = await LeerAsync<ImportacionResp>(c.PostAsJsonAsync("/importar/factura-proveedor", new
        {
            Previsualizar = false, ProveedorTexto = "Lácteos", Fecha = Hoy.ToString("yyyy-MM-dd"),
            ContenidoBase64 = Base64($"ean;descripcion;cantidad;coste;iva;lote;caducidad\nYOG;Yogur;10;0,5;10;Y-1;{caduca:dd/MM/yyyy}\nNATA;Nata;4;1;10;;\nNATA;Nata;1;1;10;N-9;no se\nPI;Piña en almíbar;2;1;10;;\n"),
        }));
        factura.Mensajes.Should().Contain(m => m.Contains("«Nata» no ha entrado en el almacén"));
        factura.Mensajes.Should().Contain("Fila 4: la caducidad no es una fecha válida.");
        (await c.GetFromJsonAsync<List<ArticuloResp>>("/productos"))!.Single(p => p.Referencia == "PI").Nombre.Should().Be("Piña en almíbar");
        (await StockAsync(c, yogur.Id)).Should().Equal(("Y-1", 10m));
        (await StockAsync(c, nata.Id)).Should().BeEmpty();

        // Existencias iniciales por lote: cada fila fija las del suyo.
        var stock = await LeerAsync<ImportacionResp>(c.PostAsJsonAsync("/importar/stock", new
        {
            Previsualizar = false,
            ContenidoBase64 = Base64($"referencia;cantidad;lote;caducidad\nYOG;8;Y-1;\nYOG;5;Y-2;{caduca:yyyy-MM-dd}\nNATA;3;;\n"),
        }));
        (stock.Correctas, stock.Errores).Should().Be((2, 1));
        stock.Mensajes.Should().Contain("Fila 4: «Nata» va por lotes: falta el lote.");
        (await StockAsync(c, yogur.Id)).Should().Equal(("Y-1", 8m), ("Y-2", 5m));
    }

    private sealed record ErrorFilaResp(int Fila, string Mensaje);

    private sealed record ImportadosResp(int Importadas, List<ErrorFilaResp> Errores);
}
