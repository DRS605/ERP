using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Npgsql;
using UglyToad.PdfPig;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>AL5: las reservas con su lote, su fecha y su entrega, y la consulta de existencias con lo que va a entrar y a salir.</summary>
public sealed class ReservasTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public ReservasTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record ErrorResp(string Codigo, string Title);
    private sealed record MotivoResp(Guid Id, string Codigo);
    private sealed record LineaPedidoResp(Guid Id, Guid? ProductoId, decimal Cantidad);
    private sealed record PedidoResp(Guid Id, string NumeroCompleto, List<LineaPedidoResp> Lineas);
    private sealed record ReservaResp(Guid Id, Guid AlmacenId, string AlmacenNombre, string? Ubicacion, string? Lote, Guid? LoteId, decimal Cantidad, decimal Servido, decimal SinCubrir, string Estado, string OrigenTipo,
        string? Referencia, string? Cliente, string? Usuario, DateOnly? VenceEl, Guid? DocumentoId, string? Codigo, string? ResueltaPorNombre, string? Observaciones);
    private sealed record ListaReservasResp(List<ReservaResp> Reservas, bool HayMas);
    private sealed record ExistenciaResp(string AlmacenNombre, decimal Cantidad, string? Lote);
    private sealed record DispAlmacenResp(Guid AlmacenId, decimal Fisico, decimal Reservado, decimal Disponible, List<HuecoResp> Huecos);
    private sealed record HuecoResp(string? Lote, decimal Cantidad, decimal Apartado);
    private sealed record DisponibilidadResp(decimal FisicoTotal, decimal ReservadoTotal, decimal DisponibleTotal, List<DispAlmacenResp> PorAlmacen);
    private sealed record LineaDocumentoResp(string? Lote, decimal Cantidad);
    private sealed record DocumentoResp(Guid Id, string Tipo, string Estado, string? Numero, string Motivo, string? Persona, string? Referencia, string? Observaciones, List<LineaDocumentoResp> Lineas);
    private sealed record RepartoResp(int Pedidos);
    private sealed record RenglonResp(string? Codigo, string Articulo, string? Almacen, string? Ubicacion, string? Lote, string? Estado, decimal Fisico, decimal Reservado, decimal NoServible, decimal Disponible, decimal PorServir,
        decimal PorRecibir, decimal EnTraspaso, decimal Previsto, decimal? Minimo, decimal? Coste, decimal? Valor);
    private sealed record ExistenciasResp(List<string> Filtros, List<RenglonResp> Filas, decimal Valor);
    private sealed record PrevistoResp(string Clase, string Numero, string? Tercero, string? Almacen, decimal Cantidad, decimal Reservado, decimal Queda);
    private sealed record PrevisionResp(decimal Servible, decimal ReservadoAMano, decimal PorServir, decimal PorRecibir, decimal EnTraspaso, decimal Previsto, List<PrevistoResp> Documentos);

    private sealed record Escena(HttpClient C, Guid General, Guid Tienda, Guid Cliente, Guid Zumo);

    /// <summary>10 zumos del lote V, que caduca antes, y 10 del N, todos en el general.</summary>
    private async Task<Escena> PrepararAsync()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await c.PutAsJsonAsync("/empresas/actual/metodo-valoracion", new { MetodoValoracion = "Pmp" })).IsSuccessStatusCode.Should().BeTrue();
        var general = await CrearAsync(c, "/inventario/almacenes", new { Codigo = "GEN", Nombre = "General" });
        var tienda = await CrearAsync(c, "/inventario/almacenes", new { Codigo = "TIE", Nombre = "Tienda" });
        var cliente = await CrearAsync(c, "/clientes", new { Nombre = "Bar Paco", NifFiscal = Ayudas.GenerarNif() });
        var zumo = await ArticuloAsync(c, "Zumo", "Lote");
        await EntrarAsync(c, zumo, general, 10m, "V", Ayudas.Hoy.AddDays(20));
        await EntrarAsync(c, zumo, general, 10m, "N", Ayudas.Hoy.AddDays(200));
        return new Escena(c, general, tienda, cliente, zumo);
    }

    private static Task<Guid> ArticuloAsync(HttpClient c, string nombre, string seguimiento = "Ninguno") => CrearAsync(c, "/productos", new
    {
        Referencia = nombre.ToUpperInvariant(), Nombre = nombre, PrecioUnitario = 5m, PrecioCompra = 2m, CodigoIva = "IVA10", Tipo = "Bien", ControlarStock = true, Seguimiento = seguimiento,
    });

    private static async Task<Guid> CrearAsync(HttpClient c, string ruta, object cuerpo) => (await LeerAsync<IdResp>(c.PostAsJsonAsync(ruta, cuerpo))).Id;

    private static async Task<T> LeerAsync<T>(Task<HttpResponseMessage> peticion)
    {
        var r = await peticion;
        r.IsSuccessStatusCode.Should().BeTrue("{0}", await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task BienAsync(Task<HttpResponseMessage> peticion)
    {
        var r = await peticion;
        r.IsSuccessStatusCode.Should().BeTrue("{0}", await r.Content.ReadAsStringAsync());
    }

    private static async Task<ErrorResp> ErrorAsync(Task<HttpResponseMessage> peticion, HttpStatusCode estado = HttpStatusCode.BadRequest)
    {
        var r = await peticion;
        r.StatusCode.Should().Be(estado, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<ErrorResp>())!;
    }

    private static Task EntrarAsync(HttpClient c, Guid producto, Guid almacen, decimal cantidad, string? lote = null, DateOnly? caducidad = null) =>
        BienAsync(c.PostAsJsonAsync("/inventario/entrada", new { ProductoId = producto, AlmacenId = almacen, Cantidad = cantidad, CosteUnitario = 2m, Lote = lote, Caducidad = caducidad }));

    private static async Task<PedidoResp> PedidoAsync(HttpClient c, Guid cliente, Guid producto, decimal cantidad, Guid? almacen = null)
    {
        var pedido = await LeerAsync<PedidoResp>(c.PostAsJsonAsync("/pedidos-venta", new
        {
            ClienteId = cliente, AlmacenId = almacen, Lineas = new[] { new { ProductoId = producto, Descripcion = "Zumo", Cantidad = cantidad, PrecioUnitario = 5m, CodigoIva = "IVA10" } },
        }));
        await BienAsync(c.PostAsync($"/pedidos-venta/{pedido.Id}/confirmar", null));
        return pedido;
    }

    private static async Task<List<ReservaResp>> ReservasAsync(HttpClient c, string filtro = "estado=Pendiente") => (await c.GetFromJsonAsync<ListaReservasResp>($"/inventario/reservas?{filtro}"))!.Reservas;

    private static async Task<DisponibilidadResp> DisponibleAsync(HttpClient c, Guid producto) => (await c.GetFromJsonAsync<DisponibilidadResp>($"/inventario/disponibilidad/{producto}"))!;

    private static async Task<List<(string Almacen, string? Lote, decimal Cantidad)>> StockAsync(HttpClient c, Guid producto) =>
        (await c.GetFromJsonAsync<List<ExistenciaResp>>($"/inventario/stock/producto/{producto}"))!.Where(e => e.Cantidad != 0m)
            .Select(e => (e.AlmacenNombre, e.Lote, e.Cantidad)).OrderBy(e => e.AlmacenNombre, StringComparer.Ordinal).ThenBy(e => e.Lote, StringComparer.Ordinal).ToList();

    [Fact]
    public async Task A_un_pedido_se_le_da_un_lote_que_nadie_mas_se_lleva_y_sale_con_su_albaran()
    {
        var (c, general, _, cliente, zumo) = await PrepararAsync();
        var pedido = await PedidoAsync(c, cliente, zumo, 9m);
        var reserva = (await ReservasAsync(c)).Single();
        (reserva.Cantidad, reserva.Lote, reserva.Referencia, reserva.Cliente, reserva.Codigo).Should().Be((9m, null, pedido.NumeroCompleto, "Bar Paco", "ZUMO"));
        reserva.Usuario.Should().NotBeNull();

        // Se le dan 7 del que antes caduca; los otros 2 siguen reservados aparte, de lo que haya.
        await BienAsync(c.PutAsJsonAsync($"/inventario/reservas/{reserva.Id}", new { AlmacenId = general, Lote = "V", Cantidad = 7m, DejarResto = true }));
        (await ReservasAsync(c)).Select(r => (r.Lote, r.Cantidad, r.Referencia)).Should().BeEquivalentTo([("V", 7m, pedido.NumeroCompleto), ((string?)null, 2m, pedido.NumeroCompleto)]);
        var hay = (await DisponibleAsync(c, zumo)).PorAlmacen.Single(a => a.AlmacenId == general);
        (hay.Fisico, hay.Reservado, hay.Disponible).Should().Be((20m, 9m, 11m));
        hay.Huecos.Select(h => (h.Lote, h.Apartado)).Should().BeEquivalentTo([("V", 7m), ("N", 0m)]);

        // Una salida corriente cogería primero el V: coge los 3 que están libres y sigue por el otro.
        var merma = (await c.GetFromJsonAsync<List<MotivoResp>>("/inventario/motivos"))!.Single(m => m.Codigo == "MERMA").Id;
        (await LeerAsync<DocumentoResp>(c.PostAsJsonAsync("/inventario/documentos", new { Tipo = "Salida", AlmacenId = general, MotivoId = merma, Lineas = new[] { new { ProductoId = zumo, Cantidad = 5m } }, Registrar = true })))
            .Lineas.Should().Equal(new LineaDocumentoResp("V", 3m), new LineaDocumentoResp("N", 2m));
        (await StockAsync(c, zumo)).Should().Equal(("General", "N", 8m), ("General", "V", 7m));

        // Del lote ya no queda nada que prometer a otro, y a mano no se puede servir: saldría dos veces.
        (await ErrorAsync(c.PostAsJsonAsync("/inventario/reservas", new { ProductoId = zumo, AlmacenId = general, Lote = "V", Cantidad = 1m }))).Title.Should().Be("Del lote «V» solo hay 0 sin reservar.");
        (await ErrorAsync(c.PostAsync($"/inventario/reservas/{reserva.Id}/servir", null), HttpStatusCode.Conflict)).Codigo.Should().Be("reserva.de_pedido");
        (await ErrorAsync(c.PutAsJsonAsync($"/inventario/reservas/{reserva.Id}", new { AlmacenId = general, Lote = "V", Cantidad = 8m }))).Title.Should().Contain("solo hay 7");

        // Entrega parcial: primero lo que tiene lote.
        await BienAsync(c.PostAsJsonAsync($"/pedidos-venta/{pedido.Id}/entregar", new { Lineas = new[] { new { LineaPedidoId = pedido.Lineas[0].Id, Cantidad = 8m } } }));
        (await StockAsync(c, zumo)).Should().Equal(("General", "N", 7m));
        (await ReservasAsync(c)).Should().ContainSingle(r => r.Cantidad == 1m && r.Servido == 1m && r.Lote == null);
        (await ReservasAsync(c, "estado=Servida")).Should().ContainSingle(r => r.Servido == 7m && r.Lote == "V" && r.ResueltaPorNombre != null);
    }

    [Fact]
    public async Task Al_facturar_un_pedido_sin_albaran_sale_el_lote_que_tenia_reservado()
    {
        var (c, general, _, cliente, zumo) = await PrepararAsync();
        var pedido = await PedidoAsync(c, cliente, zumo, 4m);
        await BienAsync(c.PutAsJsonAsync($"/inventario/reservas/{(await ReservasAsync(c)).Single().Id}", new { AlmacenId = general, Lote = "N", Cantidad = 4m }));

        await BienAsync(c.PostAsJsonAsync($"/pedidos-venta/{pedido.Id}/facturar", new { }));
        (await StockAsync(c, zumo)).Should().Equal(("General", "N", 6m), ("General", "V", 10m));
        (await ReservasAsync(c)).Should().BeEmpty();
    }

    [Fact]
    public async Task Un_pedido_con_almacen_solo_reserva_del_suyo_y_se_le_reserva_cuando_llega()
    {
        var (c, general, tienda, cliente, zumo) = await PrepararAsync();
        var primero = await PedidoAsync(c, cliente, zumo, 4m, tienda);
        var segundo = await PedidoAsync(c, cliente, zumo, 4m, tienda);
        (await ReservasAsync(c)).Should().BeEmpty("en la tienda no hay nada, aunque en el general sí");

        await BienAsync(c.PostAsJsonAsync("/inventario/traspaso", new { ProductoId = zumo, AlmacenOrigenId = general, AlmacenDestinoId = tienda, Lote = "V", Cantidad = 5m }));
        (await LeerAsync<RepartoResp>(c.PostAsync("/inventario/reservas/pedidos", null))).Pedidos.Should().Be(2);
        (await ReservasAsync(c)).Select(r => (r.Referencia, r.AlmacenNombre, r.Cantidad)).Should().BeEquivalentTo([(primero.NumeroCompleto, "Tienda", 4m), (segundo.NumeroCompleto, "Tienda", 1m)]);
        (await LeerAsync<RepartoResp>(c.PostAsync("/inventario/reservas/pedidos", null))).Pedidos.Should().Be(0);

        // El albarán que dice otro almacén saca de ese, y la reserva se da por servida.
        await BienAsync(c.PostAsJsonAsync($"/pedidos-venta/{primero.Id}/entregar", new { AlmacenId = general, Lineas = new[] { new { LineaPedidoId = primero.Lineas[0].Id, Cantidad = 4m } } }));
        (await StockAsync(c, zumo)).Where(s => s.Almacen == "Tienda").Sum(s => s.Cantidad).Should().Be(5m);
        (await ReservasAsync(c)).Should().ContainSingle(r => r.Referencia == segundo.NumeroCompleto);
    }

    [Fact]
    public async Task Una_reserva_a_mano_vence_se_alarga_y_se_entrega_con_su_salida_de_almacen()
    {
        var (c, general, _, cliente, zumo) = await PrepararAsync();
        var motivos = (await c.GetFromJsonAsync<List<MotivoResp>>("/inventario/motivos"))!.ToDictionary(m => m.Codigo, m => m.Id);
        (await ErrorAsync(c.PostAsJsonAsync("/inventario/reservas", new { ProductoId = zumo, AlmacenId = general, Cantidad = 6m, VenceEl = Ayudas.Hoy.AddDays(-1) }))).Codigo.Should().Be("reserva.vencida");
        (await ErrorAsync(c.PostAsJsonAsync("/inventario/reservas", new { ProductoId = zumo, AlmacenId = general, Cantidad = 6m, ClienteId = Guid.NewGuid() }))).Codigo.Should().Be("reserva.cliente");
        (await ErrorAsync(c.PostAsJsonAsync("/inventario/reservas", new { ProductoId = zumo, AlmacenId = general, Cantidad = 6m, OrigenTipo = "PedidoVenta" }))).Codigo.Should().Be("reserva.de_pedido");
        var id = await CrearAsync(c, "/inventario/reservas", new { ProductoId = zumo, AlmacenId = general, Cantidad = 6m, Referencia = "Feria", VenceEl = Ayudas.Hoy.AddDays(5), ClienteId = cliente, Observaciones = "Stand 4" });
        (await DisponibleAsync(c, zumo)).DisponibleTotal.Should().Be(14m);

        // Pasa su día: deja de apartar, pero sigue en la lista hasta que se decide.
        await using (var conexion = new NpgsqlConnection(FabricaApiPruebas.Conexion))
        {
            await conexion.OpenAsync();
            await using var orden = new NpgsqlCommand("UPDATE inventario.reserva_stock SET vence_el = @ayer WHERE id = @id", conexion);
            orden.Parameters.AddWithValue("ayer", Ayudas.Hoy.AddDays(-1));
            orden.Parameters.AddWithValue("id", id);
            (await orden.ExecuteNonQueryAsync()).Should().Be(1);
        }

        (await DisponibleAsync(c, zumo)).DisponibleTotal.Should().Be(20m);
        (await ReservasAsync(c)).Should().ContainSingle(r => r.Estado == "Vencida" && r.Cliente == "Bar Paco" && r.Observaciones == "Stand 4");
        (await ReservasAsync(c, "estado=Vencida")).Should().ContainSingle();
        (await ReservasAsync(c, "estado=Activa")).Should().BeEmpty();

        // Alargarla vuelve a pedir la mercancía: si entretanto se ha prometido a otro, no se puede.
        await BienAsync(c.PostAsJsonAsync("/inventario/reservas", new { ProductoId = zumo, AlmacenId = general, Cantidad = 16m, Referencia = "Otro" }));
        object Alargada(decimal cantidad) => new { AlmacenId = general, Cantidad = cantidad, VenceEl = Ayudas.Hoy.AddDays(2), Referencia = "Feria", ClienteId = cliente };
        (await ErrorAsync(c.PutAsJsonAsync($"/inventario/reservas/{id}", Alargada(6m)))).Title.Should().Contain("disponible 4");
        await BienAsync(c.PutAsJsonAsync($"/inventario/reservas/{id}", Alargada(4m)));
        (await DisponibleAsync(c, zumo)).DisponibleTotal.Should().Be(0m);

        // Se entrega en dos veces, cada una con su documento.
        var muestra = await LeerAsync<DocumentoResp>(c.PostAsJsonAsync($"/inventario/reservas/{id}/servir", new { Cantidad = 3m, MotivoId = motivos["MUESTRA"], Persona = "Ana" }));
        (muestra.Tipo, muestra.Estado, muestra.Numero, muestra.Persona, muestra.Referencia, muestra.Observaciones).Should().Be(("Salida", "Registrado", $"SAL{Ayudas.Hoy.Year}/000001", "Ana", "Feria", "Reserva: Feria"));
        muestra.Lineas.Should().Equal(new LineaDocumentoResp("V", 3m));
        (await ErrorAsync(c.PostAsJsonAsync($"/inventario/reservas/{id}/servir", new { Cantidad = 2m }))).Title.Should().NotBeEmpty();
        (await ReservasAsync(c, "texto=feria")).Should().ContainSingle(r => r.Cantidad == 1m && r.Servido == 3m && r.DocumentoId == muestra.Id && r.Estado == "Activa");
        (await LeerAsync<DocumentoResp>(c.PostAsync($"/inventario/reservas/{id}/servir", null))).Motivo.Should().Be("Otro motivo");
        (await ReservasAsync(c, "estado=Servida")).Should().ContainSingle(r => r.Servido == 4m);
        (await DisponibleAsync(c, zumo)).FisicoTotal.Should().Be(16m);
    }

    [Fact]
    public async Task Se_liberan_varias_y_la_lista_dice_cuales_se_han_quedado_sin_mercancia()
    {
        var (c, general, _, _, zumo) = await PrepararAsync();
        var delLote = await CrearAsync(c, "/inventario/reservas", new { ProductoId = zumo, AlmacenId = general, Lote = "V", Cantidad = 8m, Referencia = "Uno" });
        var general2 = await CrearAsync(c, "/inventario/reservas", new { ProductoId = zumo, AlmacenId = general, Cantidad = 5m, Referencia = "Dos" });

        // Se rompe parte del lote: la reserva sigue, pero le faltan.
        await BienAsync(c.PostAsJsonAsync("/inventario/salida", new { ProductoId = zumo, AlmacenId = general, Lote = "V", Cantidad = 5m }));
        var lista = await ReservasAsync(c);
        lista.Select(r => (r.Referencia, r.SinCubrir)).Should().BeEquivalentTo([("Uno", 3m), ("Dos", 0m)]);
        lista.Single(r => r.Id == delLote).LoteId.Should().NotBeNull();

        var csv = await c.GetStringAsync("/inventario/reservas/lista.csv?estado=Pendiente");
        csv.Should().Contain("Reservada;Código;Artículo").And.Contain(";V;").And.Contain(";Faltan 3;");
        using (var pdf = PdfDocument.Open(await c.GetByteArrayAsync("/inventario/reservas/lista.pdf")))
        {
            pdf.GetPage(1).Text.Should().Contain("Reservas de existencias").And.Contain("Faltan 3");
        }

        (await ErrorAsync(c.PostAsJsonAsync("/inventario/reservas/liberar", new { Ids = new[] { delLote, Guid.NewGuid() } }), HttpStatusCode.NotFound)).Codigo.Should().Be("reserva.no_encontrada");
        (await ReservasAsync(c)).Should().HaveCount(2, "o todas o ninguna");
        await BienAsync(c.PostAsJsonAsync("/inventario/reservas/liberar", new { Ids = new[] { delLote, general2 } }));
        (await ReservasAsync(c)).Should().BeEmpty();
        (await ErrorAsync(c.PostAsync($"/inventario/reservas/{delLote}/liberar", null), HttpStatusCode.Conflict)).Codigo.Should().Be("reserva.no_activa");
    }

    [Fact]
    public async Task Las_existencias_dicen_lo_que_hay_lo_disponible_lo_que_vale_y_lo_que_va_a_quedar()
    {
        var (c, general, tienda, cliente, zumo) = await PrepararAsync();
        var caja = await ArticuloAsync(c, "Caja");
        await BienAsync(c.PutAsJsonAsync($"/productos/{caja}/niveles-stock", new { Minimo = 15m, Maximo = 40m }));
        await EntrarAsync(c, caja, general, 12m);
        await ArticuloAsync(c, "Agotado");
        await EntrarAsync(c, zumo, general, 4m, "C", Ayudas.Hoy.AddDays(-1));
        await PedidoAsync(c, cliente, caja, 20m);
        await BienAsync(c.PostAsJsonAsync("/inventario/reservas", new { ProductoId = zumo, AlmacenId = general, Lote = "V", Cantidad = 2m, Referencia = "Feria" }));
        var proveedor = await CrearAsync(c, "/proveedores", new { Nombre = "Cartonajes Sur", NifFiscal = Ayudas.GenerarNif() });
        var compra = await CrearAsync(c, "/compras/pedidos", new { ProveedorId = proveedor, AlmacenId = general, Lineas = new[] { new { ProductoId = caja, Descripcion = "Caja", Cantidad = 5m, PrecioUnitario = 2m } } });
        await BienAsync(c.PostAsync($"/compras/pedidos/{compra}/confirmar", null));
        var motivo = (await c.GetFromJsonAsync<List<MotivoResp>>("/inventario/motivos"))!.Single(m => m.Codigo == "TRASPASO").Id;
        await BienAsync(c.PostAsJsonAsync("/inventario/documentos", new
        {
            Tipo = "Traspaso", AlmacenId = general, AlmacenDestinoId = tienda, RecepcionAparte = true, MotivoId = motivo, Lineas = new[] { new { ProductoId = zumo, Cantidad = 3m, Lote = "N" } }, Registrar = true,
        }));

        async Task<ExistenciasResp> VerAsync(string filtro = "") => (await c.GetFromJsonAsync<ExistenciasResp>($"/inventario/existencias?{filtro}"))!;
        var todo = await VerAsync();
        todo.Filas.Select(f => f.Codigo).Should().Equal("CAJA", "ZUMO");
        var (cajas, zumos) = (todo.Filas[0], todo.Filas[1]);
        (cajas.Fisico, cajas.Reservado, cajas.Disponible, cajas.PorServir, cajas.PorRecibir, cajas.Previsto, cajas.Minimo, cajas.Valor).Should().Be((12m, 12m, 0m, 20m, 5m, -3m, 15m, 24m));
        (zumos.Fisico, zumos.Reservado, zumos.NoServible, zumos.Disponible, zumos.EnTraspaso, zumos.Previsto, zumos.Valor).Should().Be((24m, 2m, 7m, 15m, 3m, 18m, 48m));
        todo.Valor.Should().Be(72m);

        (await VerAsync("cuales=SinExistencias")).Filas.Should().ContainSingle(f => f.Codigo == "AGOTADO");
        (await VerAsync("cuales=Faltara")).Filas.Should().ContainSingle(f => f.Codigo == "CAJA");
        (await VerAsync("cuales=BajoMinimo")).Filas.Should().ContainSingle(f => f.Codigo == "CAJA");
        (await VerAsync("cuales=SinDisponible")).Filas.Should().ContainSingle(f => f.Codigo == "CAJA");
        (await VerAsync("detalle=Almacen&texto=zumo&cuales=Todas")).Filas.Select(f => (f.Almacen, f.Fisico, f.EnTraspaso)).Should().Equal(("En tránsito", 3m, 0m), ("General", 21m, 0m), ("Tienda", 0m, 3m));
        var enGeneral = await VerAsync($"almacenId={general}&texto=zumo");
        enGeneral.Filas.Should().ContainSingle(f => f.Almacen == "General" && f.Fisico == 21m);
        enGeneral.Filtros.Should().Equal("Almacén: General", "Contiene: zumo");
        (await VerAsync($"detalle=Sitio&almacenId={general}")).Filas.Select(f => (f.Lote, f.Fisico, f.Reservado, f.Disponible, f.Estado)).Should()
            .Equal((null, 12m, 0m, 0m, "Servible"), ("C", 4m, 0m, 0m, "Caducado"), ("V", 10m, 2m, 8m, "Servible"), ("N", 7m, 0m, 7m, "Servible"));
        (await VerAsync("detalle=Sitio&texto=n")).Filas.Should().ContainSingle(f => f.Lote == "N" && f.Almacen == "General").And.HaveCount(2);

        // Los documentos que lo mueven, y cómo va quedando.
        var prevision = (await c.GetFromJsonAsync<PrevisionResp>($"/inventario/prevision/{caja}"))!;
        (prevision.Servible, prevision.PorServir, prevision.PorRecibir, prevision.Previsto).Should().Be((12m, 20m, 5m, -3m));
        prevision.Documentos.Select(d => (d.Clase, d.Tercero, d.Almacen, d.Cantidad, d.Reservado, d.Queda)).Should().Equal(("PedidoCompra", "Cartonajes Sur", "General", 5m, 0m, 17m), ("PedidoVenta", "Bar Paco", null, -20m, 12m, -3m));
        var delZumo = (await c.GetFromJsonAsync<PrevisionResp>($"/inventario/prevision/{zumo}"))!;
        (delZumo.Servible, delZumo.ReservadoAMano, delZumo.EnTraspaso, delZumo.Previsto).Should().Be((17m, 2m, 3m, 18m));
        delZumo.Documentos.Should().ContainSingle(d => d.Clase == "Traspaso" && d.Tercero == "Desde General" && d.Almacen == "Tienda");

        var csv = await c.GetStringAsync("/inventario/existencias/lista.csv");
        csv.Should().Contain("Previsto;Mínimo;Coste;Valor").And.Contain("CAJA;Caja;;;12;ud;12;0;0;5;0;0;20;0;-3;15;2;24");
        (await c.GetStringAsync("/inventario/existencias/lista.csv?detalle=Sitio")).Should().Contain("Caducado");
        foreach (var detalle in new[] { "Articulo", "Almacen", "Sitio" })
        {
            using var pdf = PdfDocument.Open(await c.GetByteArrayAsync($"/inventario/existencias/lista.pdf?detalle={detalle}"));
            pdf.GetPage(1).Text.Should().Contain("Existencias").And.Contain("Zumo").And.Contain("72,00");
        }
    }
}
