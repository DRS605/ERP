using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Una sola reposición: cada almacén con sus niveles, comprando o con un traspaso, y lo que falta para servir (A7b2).</summary>
public sealed class ReposicionPorAlmacenTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public ReposicionPorAlmacenTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record OtroResp(Guid AlmacenId, string Nombre, decimal Libre);
    private sealed record FilaResp(Guid ProductoId, Guid? AlmacenId, string? AlmacenNombre, string Motivo, decimal Fisico, decimal Ventas, decimal ParaTraspasar, decimal PorRecibir, decimal YaPropuesto,
        decimal Previsto, decimal Minimo, decimal Cantidad, decimal EnBorrador, string Reponer, Guid? AlmacenOrigenId, decimal CantidadTraspaso, List<OtroResp> OtrosAlmacenes, bool SePuedeFabricar,
        Guid? AlmacenFabricacionId, Guid? AlmacenEntregaId, Guid? ProveedorId);
    private sealed record LineaResp(Guid ProductoId, decimal Cantidad);
    private sealed record PedidoResp(Guid Id, string ProveedorTexto, Guid? AlmacenId, string? AlmacenNombre, List<LineaResp> Lineas);
    private sealed record EncargosResp(List<PedidoResp> Pedidos, List<FilaResp> SinProveedor, List<string> Errores);
    private sealed record NivelResp(Guid ProductoId, Guid? AlmacenId, string Estado, decimal Fisico, decimal Previsto, decimal Minimo, decimal Maximo, decimal Falta, decimal Exceso, decimal ValorExceso, string? SeTraeDe);

    private static async Task<Guid> CrearAsync(HttpClient c, string ruta, object cuerpo) => (await LeerAsync<IdResp>(await c.PostAsJsonAsync(ruta, cuerpo))).Id;

    private static async Task<T> LeerAsync<T>(HttpResponseMessage r)
    {
        r.IsSuccessStatusCode.Should().BeTrue(await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task<List<FilaResp>> ReposicionAsync(HttpClient c) => (await c.GetFromJsonAsync<List<FilaResp>>("/compras/reposicion"))!;

    /// <summary>Un artículo a 2 € de un proveedor, con 40 unidades en el general y 5 en la tienda.</summary>
    private async Task<(HttpClient C, Guid Articulo, Guid General, Guid Tienda, Guid Proveedor)> PrepararAsync()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var general = await CrearAsync(c, "/inventario/almacenes", new { Codigo = "GEN", Nombre = "General" });
        var tienda = await CrearAsync(c, "/inventario/almacenes", new { Codigo = "TIE", Nombre = "Tienda" });
        var proveedor = await CrearAsync(c, "/proveedores", new { Nombre = "Mayorista SL" });
        var articulo = await CrearAsync(c, "/productos", new { Nombre = "Zumo", Tipo = "Bien", PrecioUnitario = 4m, PrecioCompra = 2m, CodigoIva = "IVA10", ControlarStock = true, ProveedorHabitualId = proveedor });
        (await c.PostAsJsonAsync("/inventario/entrada", new { ProductoId = articulo, AlmacenId = general, Cantidad = 40m })).EnsureSuccessStatusCode();
        (await c.PostAsJsonAsync("/inventario/entrada", new { ProductoId = articulo, AlmacenId = tienda, Cantidad = 5m })).EnsureSuccessStatusCode();
        return (c, articulo, general, tienda, proveedor);
    }

    private static async Task PonerNivelesAsync(HttpClient c, Guid articulo, params object[] niveles)
    {
        var r = await c.PutAsJsonAsync($"/inventario/niveles-stock/productos/{articulo}", new { Niveles = niveles });
        r.StatusCode.Should().Be(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task La_tienda_se_surte_del_general_y_el_general_compra_tambien_lo_que_le_van_a_pedir()
    {
        var (c, articulo, general, tienda, proveedor) = await PrepararAsync();
        await PonerNivelesAsync(c, articulo,
            new { AlmacenId = tienda, Minimo = 10m, Maximo = 48m, Multiplo = 6m, Reponer = "Traspaso", AlmacenOrigenId = general },
            new { AlmacenId = general, Minimo = 30m, Maximo = 60m });

        // La tienda necesita 42 (5 + 42 = 47) y en el general hay 40 libres: el resto llegará con la compra, que ya lo tiene en cuenta.
        var filas = await ReposicionAsync(c);
        filas.Should().HaveCount(2);
        var deTienda = filas.Single(f => f.AlmacenId == tienda);
        (deTienda.Motivo, deTienda.Reponer, deTienda.AlmacenOrigenId, deTienda.Cantidad, deTienda.CantidadTraspaso).Should().Be(("BajoMinimo", "Traspaso", general, 42m, 40m));
        deTienda.OtrosAlmacenes.Should().Equal(new OtroResp(general, "General", 40m));
        var deGeneral = filas.Single(f => f.AlmacenId == general);
        (deGeneral.Motivo, deGeneral.Reponer, deGeneral.ParaTraspasar, deGeneral.Previsto, deGeneral.Cantidad, deGeneral.ProveedorId).Should().Be(("ParaTraspasar", "Compra", 42m, -2m, 62m, proveedor));

        // Sin elegir nada solo se piden las compras; el pedido va al almacén que lo necesita.
        var encargos = await LeerAsync<EncargosResp>(await c.PostAsJsonAsync("/compras/reposicion/generar", new { }));
        var pedido = encargos.Pedidos.Single();
        (pedido.ProveedorTexto, pedido.AlmacenId, pedido.AlmacenNombre).Should().Be(("Mayorista SL", general, "General"));
        pedido.Lineas.Should().Equal(new LineaResp(articulo, 62m));

        // Mientras es un borrador se sigue proponiendo, pero no se vuelve a pedir solo.
        (await ReposicionAsync(c)).Single(f => f.AlmacenId == general).EnBorrador.Should().Be(62m);
        (await LeerAsync<EncargosResp>(await c.PostAsJsonAsync("/compras/reposicion/generar", new { }))).Pedidos.Should().BeEmpty();
        (await c.PostAsync($"/compras/pedidos/{pedido.Id}/confirmar", null)).EnsureSuccessStatusCode();
        (await ReposicionAsync(c)).Should().ContainSingle().Which.AlmacenId.Should().Be(tienda);

        // Hecho el traspaso de lo que hay, a la tienda no le falta nada.
        (await c.PostAsJsonAsync("/inventario/traspaso", new { ProductoId = articulo, Cantidad = 40m, AlmacenOrigenId = general, AlmacenDestinoId = tienda, Repartir = true })).EnsureSuccessStatusCode();
        (await ReposicionAsync(c)).Should().BeEmpty();
    }

    [Fact]
    public async Task Lo_que_se_compra_para_un_almacen_cuenta_en_el_total_y_no_se_pide_dos_veces()
    {
        var (c, articulo, _, tienda, _) = await PrepararAsync();
        await PonerNivelesAsync(c, articulo, new { Minimo = 100m, Maximo = 120m }, new { AlmacenId = tienda, Minimo = 10m, Maximo = 30m });

        var filas = await ReposicionAsync(c);
        filas.Single(f => f.AlmacenId == tienda).Cantidad.Should().Be(25m);
        var empresa = filas.Single(f => f.AlmacenId is null);
        (empresa.Fisico, empresa.YaPropuesto, empresa.Previsto, empresa.Cantidad).Should().Be((45m, 25m, 70m, 50m));

        // Cada uno se puede encargar por separado, y el mismo dos veces no.
        (await c.PostAsJsonAsync("/compras/reposicion/generar", new { Encargos = new[] { new { ProductoId = articulo, AlmacenId = tienda }, new { ProductoId = articulo, AlmacenId = tienda } } }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var hecho = await LeerAsync<EncargosResp>(await c.PostAsJsonAsync("/compras/reposicion/generar", new { Encargos = new[] { new { ProductoId = articulo, AlmacenId = (Guid?)tienda } } }));
        hecho.Pedidos.Single().Lineas.Should().Equal(new LineaResp(articulo, 25m));
        (await LeerAsync<EncargosResp>(await c.PostAsJsonAsync("/compras/reposicion/generar", new { }))).Pedidos.Single().AlmacenId.Should().BeNull();
    }

    [Fact]
    public async Task Los_pedidos_de_venta_y_los_niveles_se_reponen_de_una_vez_y_con_el_proveedor_del_nivel()
    {
        var (c, articulo, _, _, habitual) = await PrepararAsync();
        var otro = await CrearAsync(c, "/proveedores", new { Nombre = "Del nivel SL" });
        await PonerNivelesAsync(c, articulo, new { Minimo = 20m, Maximo = 50m, ProveedorId = otro });
        (await ReposicionAsync(c)).Should().BeEmpty();

        var cliente = await CrearAsync(c, "/clientes", new { Nombre = "Bar Central", NifFiscal = Ayudas.GenerarNif() });
        var venta = await CrearAsync(c, "/pedidos-venta", new
        {
            ClienteId = cliente, Lineas = new[] { new { ProductoId = articulo, Descripcion = "Zumo", Cantidad = 60m, PrecioUnitario = 4m, CodigoIva = "IVA10", PorcentajeDescuento = 0m } },
        });
        (await c.PostAsync($"/pedidos-venta/{venta}/confirmar", null)).EnsureSuccessStatusCode();

        // Hay 45 y piden 60: faltan 15 para servir y, ya que se pide, 50 más para quedar en el máximo.
        var fila = (await ReposicionAsync(c)).Single();
        (fila.AlmacenId, fila.Motivo, fila.Ventas, fila.Previsto, fila.Cantidad, fila.ProveedorId).Should().Be((null, "SinCubrir", 60m, -15m, 65m, otro));
        fila.ProveedorId.Should().NotBe(habitual);
    }

    [Fact]
    public async Task Lo_que_tiene_escandallo_se_puede_fabricar_y_lo_que_ya_se_fabrica_cuenta()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var taller = await CrearAsync(c, "/inventario/almacenes", new { Codigo = "TAL", Nombre = "Taller" });
        var tabla = await CrearAsync(c, "/productos", new { Nombre = "Tabla", Tipo = "Bien", PrecioUnitario = 5m, PrecioCompra = 2m, CodigoIva = "IVA21", ControlarStock = true });
        var mesa = await CrearAsync(c, "/productos", new { Nombre = "Mesa", Tipo = "Bien", PrecioUnitario = 90m, CodigoIva = "IVA21", ControlarStock = true });
        (await c.PutAsJsonAsync($"/productos/{mesa}/composicion", new { Componentes = new[] { new { ComponenteId = tabla, Cantidad = 4m } } })).EnsureSuccessStatusCode();
        await PonerNivelesAsync(c, mesa, new { AlmacenId = taller, Minimo = 2m, Maximo = 6m });

        var fila = (await ReposicionAsync(c)).Single();
        (fila.ProductoId, fila.Cantidad, fila.SePuedeFabricar, fila.AlmacenFabricacionId).Should().Be((mesa, 6m, true, taller));
        (await c.PostAsJsonAsync("/produccion/ordenes", new { ProductoId = mesa, Cantidad = 6m, AlmacenId = taller })).EnsureSuccessStatusCode();

        // La mesa ya está en camino; ahora faltan las tablas.
        fila = (await ReposicionAsync(c)).Single();
        (fila.ProductoId, fila.Motivo, fila.Cantidad).Should().Be((tabla, "SinCubrir", 24m));
    }

    [Fact]
    public async Task El_informe_de_niveles_dice_que_falta_y_que_sobra_en_cada_almacen()
    {
        var (c, articulo, general, tienda, _) = await PrepararAsync();
        await PonerNivelesAsync(c, articulo,
            new { AlmacenId = tienda, Minimo = 10m, Maximo = 24m, Reponer = "Traspaso", AlmacenOrigenId = general }, new { AlmacenId = general, Minimo = 5m, Maximo = 30m }, new { Minimo = 45m });

        var niveles = (await c.GetFromJsonAsync<List<NivelResp>>("/compras/reposicion/niveles"))!;
        niveles.Select(n => (n.AlmacenId, n.Estado, n.Falta, n.Exceso, n.ValorExceso, n.SeTraeDe)).Should().Equal(
            (tienda, "BajoMinimo", 19m, 0m, 0m, "General"), (general, "SobreMaximo", 0m, 10m, 20m, null), ((Guid?)null, "Bien", 0m, 0m, 0m, null));
    }
}
