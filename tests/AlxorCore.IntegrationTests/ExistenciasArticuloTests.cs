using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// A7b1: dónde se guarda cada artículo en cada almacén (él, su familia, un proveedor), lo que hay en cada ubicación y lote,
/// y las salidas y traspasos que cogen solos de donde toca.
/// </summary>
public sealed class ExistenciasArticuloTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public ExistenciasArticuloTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record ErrorResp(string Codigo, string Title);
    private sealed record ReglaResp(Guid? ProductoId, Guid? FamiliaId, Guid AlmacenId, string AlmacenNombre, Guid? ProveedorId, Guid UbicacionId, string UbicacionCodigo);
    private sealed record ReglasResp(List<ReglaResp> Propias, List<ReglaResp> Heredadas);
    private sealed record HuecoResp(Guid? UbicacionId, string? Ubicacion, string? Lote, DateOnly? Caducidad, DateOnly? Entrada, decimal Cantidad, string Estado);
    private sealed record AlmacenResp(Guid AlmacenId, string AlmacenNombre, decimal Fisico, decimal Disponible, decimal NoServible, List<HuecoResp> Huecos);
    private sealed record DisponibilidadResp(decimal FisicoTotal, List<AlmacenResp> PorAlmacen);
    private sealed record MovimientoResp(string Tipo, decimal Cantidad, decimal StockResultante, string? Motivo, DateOnly? Dia, string? Almacen, string? Ubicacion, string? Lote, string? Referencia, decimal? Coste);
    private sealed record LineaPedidoResp(Guid Id);
    private sealed record PedidoResp(Guid Id, List<LineaPedidoResp> Lineas);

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

    private static async Task<Guid> FamiliaAsync(HttpClient c, string nombre, Guid? padre = null) =>
        (await LeerAsync<IdResp>(c.PostAsJsonAsync("/familias", new { Nombre = nombre, PadreId = padre }))).Id;

    private static async Task<Guid> ArticuloAsync(HttpClient c, string nombre, Guid? familia = null, string seguimiento = "Ninguno") =>
        (await LeerAsync<IdResp>(c.PostAsJsonAsync("/productos", new
        {
            Referencia = nombre, Nombre = nombre, PrecioUnitario = 2m, CodigoIva = "IVA10", Tipo = "Bien", ControlarStock = true, Seguimiento = seguimiento, FamiliaId = familia,
        }))).Id;

    private static async Task<Guid> AlmacenAsync(HttpClient c, string codigo) =>
        (await LeerAsync<IdResp>(c.PostAsJsonAsync("/inventario/almacenes", new { Codigo = codigo, Nombre = codigo }))).Id;

    private static async Task<Guid> UbicacionAsync(HttpClient c, Guid almacen, string codigo) =>
        (await LeerAsync<IdResp>(c.PostAsJsonAsync("/inventario/ubicaciones", new { AlmacenId = almacen, Codigo = codigo }))).Id;

    private static Task<ReglasResp> PonerAsync(HttpClient c, string de, Guid id, params (Guid Almacen, Guid Ubicacion, Guid? Proveedor)[] reglas) =>
        LeerAsync<ReglasResp>(PutAsync(c, de, id, reglas));

    private static Task<HttpResponseMessage> PutAsync(HttpClient c, string de, Guid id, params (Guid Almacen, Guid Ubicacion, Guid? Proveedor)[] reglas) =>
        c.PutAsJsonAsync($"/inventario/ubicaciones-defecto/{de}/{id}", new { Reglas = reglas.Select(r => new { AlmacenId = r.Almacen, UbicacionId = r.Ubicacion, ProveedorId = r.Proveedor }) });

    private static async Task EntrarAsync(HttpClient c, Guid articulo, Guid almacen, decimal cantidad, string? lote = null, DateOnly? caducidad = null, Guid? ubicacion = null, Guid? proveedor = null) =>
        await LeerAsync<object>(c.PostAsJsonAsync("/inventario/entrada", new
        {
            ProductoId = articulo, AlmacenId = almacen, Cantidad = cantidad, Lote = lote, Caducidad = caducidad, UbicacionId = ubicacion, ProveedorId = proveedor,
        }));

    /// <summary>Lo que hay en un almacén, en el orden en que sale.</summary>
    private static async Task<List<HuecoResp>> HuecosAsync(HttpClient c, Guid articulo, Guid almacen) =>
        (await c.GetFromJsonAsync<DisponibilidadResp>($"/inventario/disponibilidad/{articulo}"))!.PorAlmacen.SingleOrDefault(a => a.AlmacenId == almacen)?.Huecos ?? [];

    private static async Task<List<(string? Ubicacion, string? Lote, decimal Cantidad)>> SitiosAsync(HttpClient c, Guid articulo, Guid almacen) =>
        (await HuecosAsync(c, articulo, almacen)).Select(h => (h.Ubicacion, h.Lote, h.Cantidad)).ToList();

    [Fact]
    public async Task Un_articulo_se_guarda_donde_dice_el_o_su_familia_y_cada_entrada_lo_respeta()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (central, tienda) = (await AlmacenAsync(c, "CENTRAL"), await AlmacenAsync(c, "TIENDA"));
        var (a1, b1, muelle, lineal) = (await UbicacionAsync(c, central, "A-1"), await UbicacionAsync(c, central, "B-1"), await UbicacionAsync(c, central, "MUELLE"), await UbicacionAsync(c, tienda, "LINEAL"));
        var bebidas = await FamiliaAsync(c, "Bebidas");
        var zumos = await FamiliaAsync(c, "Zumos", bebidas);
        var naranja = await ArticuloAsync(c, "NARANJA", zumos);
        var pina = await ArticuloAsync(c, "PINA", zumos);
        var proveedor = Guid.NewGuid();

        await PonerAsync(c, "familias", bebidas, (central, a1, null), (central, muelle, proveedor), (tienda, lineal, null));
        var deZumos = await c.GetFromJsonAsync<ReglasResp>($"/inventario/ubicaciones-defecto/familias/{zumos}");
        deZumos!.Propias.Should().BeEmpty();
        deZumos.Heredadas.Should().HaveCount(3).And.OnlyContain(r => r.FamiliaId == bebidas);

        // El artículo pone la suya en el almacén central: lo de la familia allí ya no le toca, ni siquiera lo del proveedor.
        var deNaranja = await PonerAsync(c, "productos", naranja, (central, b1, null));
        deNaranja.Propias.Should().ContainSingle(r => r.ProductoId == naranja && r.UbicacionCodigo == "B-1" && r.AlmacenNombre == "CENTRAL");
        deNaranja.Heredadas.Should().ContainSingle().Which.AlmacenId.Should().Be(tienda);

        await EntrarAsync(c, naranja, central, 10m);
        await EntrarAsync(c, naranja, central, 1m, proveedor: proveedor);
        await EntrarAsync(c, pina, central, 20m);
        await EntrarAsync(c, pina, central, 5m, proveedor: proveedor);
        await EntrarAsync(c, pina, central, 3m, ubicacion: b1);
        (await SitiosAsync(c, naranja, central)).Should().Equal(("B-1", null, 11m));
        (await SitiosAsync(c, pina, central)).Should().BeEquivalentTo(new (string?, string?, decimal)[] { ("A-1", null, 20m), ("MUELLE", null, 5m), ("B-1", null, 3m) });

        // Un traspaso a otro almacén, sin decir dónde, va a la suya de allí.
        (await c.PostAsJsonAsync("/inventario/traspaso", new { ProductoId = pina, AlmacenOrigenId = central, AlmacenDestinoId = tienda, Cantidad = 8m, UbicacionOrigenId = a1 })).EnsureSuccessStatusCode();
        (await SitiosAsync(c, pina, tienda)).Should().Equal(("LINEAL", null, 8m));

        // Quitar las reglas del artículo deja otra vez las de la familia.
        var sinSuyas = await PonerAsync(c, "productos", naranja);
        sinSuyas.Propias.Should().BeEmpty();
        sinSuyas.Heredadas.Should().HaveCount(3);
    }

    [Fact]
    public async Task Lo_que_se_recibe_de_un_pedido_va_a_la_ubicacion_de_la_familia()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var central = await AlmacenAsync(c, "CENTRAL");
        var camara = await UbicacionAsync(c, central, "CAMARA");
        var fruta = await FamiliaAsync(c, "Fruta");
        var pera = await ArticuloAsync(c, "PERA", fruta);
        await PonerAsync(c, "familias", fruta, (central, camara, null));

        var pedido = await LeerAsync<PedidoResp>(c.PostAsJsonAsync("/compras/pedidos", new
        {
            ProveedorTexto = "Cooperativa", Lineas = new[] { new { ProductoId = pera, Descripcion = "Pera", Cantidad = 40m, PrecioUnitario = 1m, CodigoIva = "IVA10" } },
        }));
        (await c.PostAsync($"/compras/pedidos/{pedido.Id}/confirmar", null)).EnsureSuccessStatusCode();
        await LeerAsync<object>(c.PostAsJsonAsync($"/compras/pedidos/{pedido.Id}/recibir", new { AlmacenId = central, Lineas = new[] { new { LineaPedidoId = pedido.Lineas[0].Id, Cantidad = 40m } } }));

        (await SitiosAsync(c, pera, central)).Should().Equal(("CAMARA", null, 40m));
    }

    [Fact]
    public async Task Una_regla_tiene_que_ser_de_una_ubicacion_de_su_almacen_y_no_repetirse()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (central, tienda) = (await AlmacenAsync(c, "CENTRAL"), await AlmacenAsync(c, "TIENDA"));
        var (a1, lineal) = (await UbicacionAsync(c, central, "A-1"), await UbicacionAsync(c, tienda, "LINEAL"));
        var familia = await FamiliaAsync(c, "Fruta");
        var pera = await ArticuloAsync(c, "PERA", familia);

        var otro = await ErrorAsync(PutAsync(c, "productos", pera, (central, lineal, null)));
        otro.Codigo.Should().Be("ubicacion_defecto.otro_almacen");
        otro.Title.Should().Be("La ubicación LINEAL no es del almacén CENTRAL.");
        (await ErrorAsync(PutAsync(c, "familias", familia, (central, a1, null), (central, a1, null)))).Codigo.Should().Be("ubicacion_defecto.repetida");
        (await ErrorAsync(PutAsync(c, "productos", pera, (Guid.NewGuid(), a1, null)), HttpStatusCode.NotFound)).Codigo.Should().Be("almacen.no_encontrado");
        (await ErrorAsync(PutAsync(c, "productos", Guid.NewGuid(), (central, a1, null)), HttpStatusCode.NotFound)).Codigo.Should().Be("producto.no_encontrado");
        (await ErrorAsync(PutAsync(c, "familias", Guid.NewGuid(), (central, a1, null)), HttpStatusCode.NotFound)).Codigo.Should().Be("familia.no_encontrada");
        (await c.GetFromJsonAsync<ReglasResp>($"/inventario/ubicaciones-defecto/productos/{pera}"))!.Propias.Should().BeEmpty("nada de eso se ha guardado");
    }

    [Fact]
    public async Task Una_salida_y_un_traspaso_automaticos_cogen_de_donde_toca_y_dejan_lo_caducado()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (central, tienda) = (await AlmacenAsync(c, "CENTRAL"), await AlmacenAsync(c, "TIENDA"));
        var (a1, a2) = (await UbicacionAsync(c, central, "A-1"), await UbicacionAsync(c, central, "A-2"));
        var yogur = await ArticuloAsync(c, "YOGUR", seguimiento: "Lote");
        await EntrarAsync(c, yogur, central, 10m, "TARDE", Hoy.AddDays(40), a1);
        await EntrarAsync(c, yogur, central, 6m, "PRONTO", Hoy.AddDays(10), a2);
        await EntrarAsync(c, yogur, central, 4m, "PRONTO", ubicacion: a1);
        await EntrarAsync(c, yogur, central, 5m, "CADUCADO", Hoy.AddDays(-1), a1);

        var huecos = await HuecosAsync(c, yogur, central);
        huecos.Select(h => h.Lote).Should().Equal("PRONTO", "PRONTO", "TARDE", "CADUCADO");
        huecos.Select(h => h.Estado).Should().Equal("Servible", "Servible", "Servible", "Caducado");
        huecos[2].Should().Be(new HuecoResp(a1, "A-1", "TARDE", Hoy.AddDays(40), Hoy, 10m, "Servible"));

        await LeerAsync<object>(c.PostAsJsonAsync("/inventario/salida", new { ProductoId = yogur, AlmacenId = central, Cantidad = 8m, Repartir = true, Motivo = "Muestras" }));
        (await SitiosAsync(c, yogur, central)).Where(s => s.Lote == "PRONTO").Sum(s => s.Cantidad).Should().Be(2m);

        // Lo traspasado conserva su lote, con lo que quede de cada uno.
        (await c.PostAsJsonAsync("/inventario/traspaso", new { ProductoId = yogur, AlmacenOrigenId = central, AlmacenDestinoId = tienda, Cantidad = 7m, Repartir = true, Motivo = "Reponer tienda", Referencia = "T-1" })).EnsureSuccessStatusCode();
        (await SitiosAsync(c, yogur, tienda)).Should().Equal((null, "PRONTO", 2m), (null, "TARDE", 5m));

        // Lo caducado no cuenta: quedan 5 del que caduca tarde.
        var falta = await ErrorAsync(c.PostAsJsonAsync("/inventario/salida", new { ProductoId = yogur, AlmacenId = central, Cantidad = 6m, Repartir = true }));
        falta.Codigo.Should().Be("existencia.insuficiente");
        (await SitiosAsync(c, yogur, central)).Should().Equal(("A-1", "TARDE", 5m), ("A-1", "CADUCADO", 5m));

        var movimientos = (await c.GetFromJsonAsync<List<MovimientoResp>>($"/productos/{yogur}/stock"))!;
        movimientos.Should().NotContain(m => m.Tipo.StartsWith("Traspaso"), "el stock de la empresa no cambia");
        movimientos.Where(m => m.Tipo == "Salida").Should().OnlyContain(m => m.Lote == "PRONTO" && m.Almacen == "CENTRAL" && m.Motivo == "Muestras" && m.Dia == Hoy).And.HaveCountGreaterThan(0);
        movimientos.Should().Contain(m => m.Tipo == "Entrada" && m.Lote == "TARDE" && m.Ubicacion == "A-1" && m.Cantidad == 10m);

        // Con los traspasos se ve a dónde fue cada lote, y el stock de la empresa sigue igual tras ellos.
        var conTraspasos = (await c.GetFromJsonAsync<List<MovimientoResp>>($"/productos/{yogur}/stock?traspasos=true"))!;
        conTraspasos.Where(m => m.Tipo == "TraspasoEntrada").Select(m => (m.Almacen, m.Lote, m.Cantidad, m.Motivo, m.Referencia, m.StockResultante)).Should()
            .BeEquivalentTo([("TIENDA", "PRONTO", 2m, "Reponer tienda", "T-1", 17m), ("TIENDA", "TARDE", 5m, "Reponer tienda", "T-1", 17m)]);
        conTraspasos.Where(m => !m.Tipo.StartsWith("Traspaso")).Should().Equal(movimientos);
    }

    [Fact]
    public async Task Un_traspaso_al_mismo_sitio_no_se_admite_y_entre_ubicaciones_si()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var central = await AlmacenAsync(c, "CENTRAL");
        var (a1, a2) = (await UbicacionAsync(c, central, "A-1"), await UbicacionAsync(c, central, "A-2"));
        var pera = await ArticuloAsync(c, "PERA");
        await PonerAsync(c, "productos", pera, (central, a1, null));
        await EntrarAsync(c, pera, central, 10m);
        object Traspaso(Guid? origen, Guid? destino, bool repartir = false) => new
        {
            ProductoId = pera, AlmacenOrigenId = central, AlmacenDestinoId = central, Cantidad = 4m, UbicacionOrigenId = origen, UbicacionDestinoId = destino, Repartir = repartir,
        };

        (await ErrorAsync(c.PostAsJsonAsync("/inventario/traspaso", Traspaso(a1, a1)))).Codigo.Should().Be("inventario.mismo_sitio");
        (await ErrorAsync(c.PostAsJsonAsync("/inventario/traspaso", Traspaso(null, a1, repartir: true)))).Codigo.Should().Be("inventario.mismo_sitio");
        (await SitiosAsync(c, pera, central)).Should().Equal(("A-1", null, 10m));

        (await c.PostAsJsonAsync("/inventario/traspaso", Traspaso(a1, a2))).EnsureSuccessStatusCode();
        (await SitiosAsync(c, pera, central)).Should().BeEquivalentTo(new (string?, string?, decimal)[] { ("A-1", null, 6m), ("A-2", null, 4m) });
    }

    [Fact]
    public async Task Al_eliminar_un_articulo_o_una_familia_sin_usar_se_van_sus_ubicaciones()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var central = await AlmacenAsync(c, "CENTRAL");
        var a1 = await UbicacionAsync(c, central, "A-1");
        var familia = await FamiliaAsync(c, "Fruta");
        var pera = await ArticuloAsync(c, "PERA");
        await PonerAsync(c, "productos", pera, (central, a1, null));
        await PonerAsync(c, "familias", familia, (central, a1, null));

        (await c.DeleteAsync($"/productos/{pera}")).EnsureSuccessStatusCode();
        (await c.DeleteAsync($"/familias/{familia}")).EnsureSuccessStatusCode();

        (await c.GetFromJsonAsync<List<ReglaResp>>($"/inventario/ubicacion-defecto/producto/{pera}")).Should().BeEmpty();
        (await c.GetFromJsonAsync<ReglasResp>($"/inventario/ubicaciones-defecto/familias/{familia}"))!.Propias.Should().BeEmpty();
    }
}
