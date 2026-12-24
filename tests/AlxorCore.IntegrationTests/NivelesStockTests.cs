using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Niveles de stock de un artículo por almacén y temporada (A7b2).</summary>
public sealed class NivelesStockTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public NivelesStockTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record ProblemaResp(string Title, string Codigo);
    private sealed record NivelResp(Guid Id, Guid? AlmacenId, string? AlmacenNombre, int? DesdeMes, int? HastaMes, decimal Minimo, decimal Maximo, decimal? PuntoPedido, int? PlazoEntregaDias,
        decimal Multiplo, string Reponer, Guid? AlmacenOrigenId, string? AlmacenOrigenNombre, Guid? ProveedorId);

    private static async Task<Guid> CrearAsync(HttpClient c, string ruta, object cuerpo)
    {
        var r = await c.PostAsJsonAsync(ruta, cuerpo);
        r.IsSuccessStatusCode.Should().BeTrue(await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<IdResp>())!.Id;
    }

    [Fact]
    public async Task Se_guarda_la_lista_entera_y_el_que_sigue_conserva_su_identidad()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var general = await CrearAsync(c, "/inventario/almacenes", new { Codigo = "GEN", Nombre = "General" });
        var tienda = await CrearAsync(c, "/inventario/almacenes", new { Codigo = "TIE", Nombre = "Tienda" });
        var proveedor = await CrearAsync(c, "/proveedores", new { Nombre = "Mayorista SL" });
        var articulo = await CrearAsync(c, "/productos", new { Nombre = "Zumo", PrecioUnitario = 2m, CodigoIva = "IVA10", ControlarStock = true });
        var ruta = $"/inventario/niveles-stock/productos/{articulo}";
        (await c.GetFromJsonAsync<List<NivelResp>>(ruta)).Should().BeEmpty();

        async Task<List<NivelResp>> PonerAsync(params object[] niveles)
        {
            var r = await c.PutAsJsonAsync(ruta, new { Niveles = niveles });
            r.StatusCode.Should().Be(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());
            return (await r.Content.ReadFromJsonAsync<List<NivelResp>>())!;
        }

        var puestos = await PonerAsync(
            new { AlmacenId = tienda, Minimo = 6m, Maximo = 24m, Multiplo = 6m, Reponer = "Traspaso", AlmacenOrigenId = general },
            new { AlmacenId = tienda, DesdeMes = 11, HastaMes = 1, Minimo = 40m, Maximo = 80m, PuntoPedido = 50m, PlazoEntregaDias = 2, Reponer = "Traspaso", AlmacenOrigenId = general },
            new { Minimo = 100m, Maximo = 300m, ProveedorId = proveedor });
        puestos.Select(n => (n.AlmacenNombre, n.DesdeMes, n.Minimo, n.PuntoPedido, n.Reponer, n.AlmacenOrigenNombre, n.ProveedorId)).Should().Equal(
            (null, null, 100m, null, "Compra", null, proveedor), ("Tienda", null, 6m, null, "Traspaso", "General", null), ("Tienda", 11, 40m, 50m, "Traspaso", "General", null));

        // Se quita la temporada, se cambia el de la tienda y entra uno del general.
        var despues = await PonerAsync(new { AlmacenId = tienda, Minimo = 10m }, new { AlmacenId = general, Minimo = 50m });
        despues.Select(n => (n.AlmacenNombre, n.Minimo, n.Maximo, n.Reponer)).Should().Equal(("General", 50m, 0m, "Compra"), ("Tienda", 10m, 0m, "Compra"));
        despues[1].Id.Should().Be(puestos[1].Id);
        (await c.GetFromJsonAsync<List<NivelResp>>(ruta)).Should().Equal(despues);
    }

    [Fact]
    public async Task Lo_que_no_puede_ser_se_rechaza_entero_y_dice_por_que()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var general = await CrearAsync(c, "/inventario/almacenes", new { Codigo = "GEN", Nombre = "General" });
        var tienda = await CrearAsync(c, "/inventario/almacenes", new { Codigo = "TIE", Nombre = "Tienda" });
        var articulo = await CrearAsync(c, "/productos", new { Nombre = "Zumo", PrecioUnitario = 2m, CodigoIva = "IVA10", ControlarStock = true });
        var ruta = $"/inventario/niveles-stock/productos/{articulo}";
        async Task<(HttpStatusCode, string, string)> FalloAsync(string donde, params object[] niveles)
        {
            var r = await c.PutAsJsonAsync(donde, new { Niveles = niveles });
            var p = (await r.Content.ReadFromJsonAsync<ProblemaResp>())!;
            return (r.StatusCode, p.Codigo, p.Title);
        }

        var valido = new { AlmacenId = (Guid?)general, Minimo = 1m };
        (await FalloAsync(ruta, valido, new { AlmacenId = general, Minimo = 2m })).Should().Be((HttpStatusCode.BadRequest, "nivel_stock.repetido", "Nivel duplicado para General: elimina uno o indica temporadas distintas."));
        (await FalloAsync(ruta, valido, new { AlmacenId = Guid.NewGuid() })).Item2.Should().Be("almacen.no_encontrado");
        (await FalloAsync(ruta, new { AlmacenId = general, Reponer = "Traspaso", AlmacenOrigenId = tienda }, new { AlmacenId = tienda, Reponer = "Traspaso", AlmacenOrigenId = general })).Item2.Should().Be("nivel_stock.en_circulo");
        (await FalloAsync(ruta, valido, new { AlmacenId = tienda, Minimo = 5m, Maximo = 2m })).Item2.Should().Be("nivel_stock.incoherente");
        (await FalloAsync($"/inventario/niveles-stock/productos/{Guid.NewGuid()}", valido)).Item1.Should().Be(HttpStatusCode.NotFound);
        (await c.GetFromJsonAsync<List<NivelResp>>(ruta)).Should().BeEmpty();
    }

    [Fact]
    public async Task No_impiden_eliminar_el_articulo_pero_si_a_su_proveedor()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var proveedor = await CrearAsync(c, "/proveedores", new { Nombre = "Mayorista SL" });
        var articulo = await CrearAsync(c, "/productos", new { Nombre = "Zumo", PrecioUnitario = 2m, CodigoIva = "IVA10", ControlarStock = true });
        (await c.PutAsJsonAsync($"/inventario/niveles-stock/productos/{articulo}", new { Niveles = new[] { new { Minimo = 5m, ProveedorId = proveedor } } })).EnsureSuccessStatusCode();

        var no = await c.DeleteAsync($"/proveedores/{proveedor}");
        no.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await no.Content.ReadAsStringAsync()).Should().Contain("niveles de stock");
        (await c.DeleteAsync($"/productos/{articulo}")).EnsureSuccessStatusCode();
        (await c.DeleteAsync($"/proveedores/{proveedor}")).EnsureSuccessStatusCode();
    }
}
