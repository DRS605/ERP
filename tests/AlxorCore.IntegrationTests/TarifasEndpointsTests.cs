using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Pruebas de integración de las <b>tarifas de venta</b>: sus datos, sus precios por artículo, familia o todos
/// —con fechas, tramos, unidad, divisa e IVA incluido—, la copia, el histórico y el precio que se aplica.
/// </summary>
public sealed class TarifasEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public TarifasEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);

    private sealed record TarifaResp(Guid Id, string Nombre, string? Codigo, bool EsDefecto, bool Activa, int NumeroLineas, int Articulos, int Familias, string Divisa, bool PreciosConIva,
        bool PermiteCambiarPrecio, Guid? EmpresaId, string? Descripcion);

    private sealed record PrecioResp(DateOnly? Desde, DateOnly? Hasta, decimal CantidadDesde, decimal? Precio, decimal Descuento, decimal Variacion, bool Vigente, string Proceso);

    private sealed record HoyResp(decimal Precio, decimal Descuento, decimal Neto, decimal? SinIva, decimal? ConIva, decimal? Margen);

    private sealed record LineaResp(Guid Id, string Ambito, Guid? ProductoId, Guid? FamiliaId, string Nombre, string Unidad, decimal PrecioPor, List<PrecioResp> Precios, HoyResp? Hoy);

    private sealed record PrecioResueltoResp(Guid ProductoId, decimal Precio, string Origen, Guid? TarifaId, string? TarifaNombre, decimal PrecioSinDescuento, decimal DescuentoPorcentaje,
        decimal PrecioConIva, string? Ambito, decimal CantidadDesde, bool PermiteCambiar, string? FaltaCambio);

    private sealed record RegistradoResp(decimal? Precio, decimal Descuento, string Unidad, decimal PrecioPor);

    private sealed record CambioResp(string? Usuario, string Proceso, string Ambito, string Nombre, decimal CantidadDesde, RegistradoResp? Anterior, RegistradoResp? Nuevo);

    private sealed record HistoricoResp(int Total, List<CambioResp> Cambios);

    private sealed record EnTarifaResp(Guid TarifaId, string Tarifa, LineaResp? Linea, PrecioResueltoAplicadoResp? Aplicado);

    private sealed record PrecioResueltoAplicadoResp(decimal Precio, decimal Descuento, decimal Neto, string? Ambito, string? FaltaCambio);

    private sealed record ClienteDeTarifaResp(Guid Id, string Nombre);

    private sealed record Problema(string Codigo);

    private sealed record ClienteResp(Guid Id, string Nombre, Guid? TarifaId);

    private static async Task<Guid> CrearProducto(HttpClient cli, string nombre, decimal precio) =>
        (await (await cli.PostAsJsonAsync("/productos", new { Nombre = nombre, PrecioUnitario = precio, PrecioCompra = 0m, CodigoIva = "IVA21" })).Content.ReadFromJsonAsync<IdResp>())!.Id;

    private static async Task<Guid> CrearTarifa(HttpClient cli, string nombre, bool esDefecto = false) =>
        (await (await cli.PostAsJsonAsync("/tarifas", new { Nombre = nombre, EsDefecto = esDefecto })).Content.ReadFromJsonAsync<TarifaResp>())!.Id;

    [Fact]
    public async Task Crea_una_tarifa_y_la_lista()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var crear = await cli.PostAsJsonAsync("/tarifas", new { Nombre = "Mayorista", Codigo = "MAY" });
        crear.StatusCode.Should().Be(HttpStatusCode.OK);

        var lista = await cli.GetFromJsonAsync<List<TarifaResp>>("/tarifas");
        lista!.Should().ContainSingle(t => t.Nombre == "Mayorista" && t.Codigo == "MAY" && t.NumeroLineas == 0);
    }

    [Fact]
    public async Task No_admite_tarifas_con_nombre_duplicado()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await cli.PostAsJsonAsync("/tarifas", new { Nombre = "Verano" });

        var dup = await cli.PostAsJsonAsync("/tarifas", new { Nombre = "verano" });

        dup.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Fija_el_precio_de_un_producto_con_descuento()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var tarifa = await CrearTarifa(cli, "Con descuento");
        var producto = await CrearProducto(cli, "Artículo A", 100m);

        var fijar = await cli.PutAsJsonAsync($"/tarifas/{tarifa}/precios", new { ProductoId = producto, Precio = 100m, DescuentoPorcentaje = 10m });
        fijar.StatusCode.Should().Be(HttpStatusCode.OK);

        var lineas = await cli.GetFromJsonAsync<List<LineaResp>>($"/tarifas/{tarifa}/precios");
        var hoy = lineas!.Should().ContainSingle(l => l.ProductoId == producto && l.Ambito == "Articulo").Subject.Hoy!;
        (hoy.Precio, hoy.Descuento, hoy.Neto, hoy.SinIva, hoy.ConIva).Should().Be((100m, 10m, 90m, 90m, 108.9m));

        var tarifaRe = (await cli.GetFromJsonAsync<List<TarifaResp>>("/tarifas"))!.Single(t => t.Id == tarifa);
        tarifaRe.NumeroLineas.Should().Be(1);
    }

    [Fact]
    public async Task Fijar_dos_veces_el_mismo_producto_actualiza_en_vez_de_duplicar()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var tarifa = await CrearTarifa(cli, "Upsert");
        var producto = await CrearProducto(cli, "Artículo B", 50m);

        await cli.PutAsJsonAsync($"/tarifas/{tarifa}/precios", new { ProductoId = producto, Precio = 50m });
        await cli.PutAsJsonAsync($"/tarifas/{tarifa}/precios", new { ProductoId = producto, Precio = 45m });

        var lineas = await cli.GetFromJsonAsync<List<LineaResp>>($"/tarifas/{tarifa}/precios");
        lineas!.Should().ContainSingle(l => l.ProductoId == producto && l.Precios.Single().Precio == 45m);
    }

    [Fact]
    public async Task Resuelve_el_precio_con_la_tarifa_la_por_defecto_y_el_catalogo()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var producto = await CrearProducto(cli, "Artículo C", 100m);
        var tarifaCliente = await CrearTarifa(cli, "Cliente VIP");
        var tarifaDefecto = await CrearTarifa(cli, "PVP general", esDefecto: true);
        await cli.PutAsJsonAsync($"/tarifas/{tarifaCliente}/precios", new { ProductoId = producto, Precio = 70m });
        await cli.PutAsJsonAsync($"/tarifas/{tarifaDefecto}/precios", new { ProductoId = producto, Precio = 90m });

        var conTarifa = await cli.GetFromJsonAsync<PrecioResueltoResp>($"/tarifas/resolver-precio?productoId={producto}&tarifaId={tarifaCliente}");
        conTarifa!.Precio.Should().Be(70m);
        conTarifa.Origen.Should().Be("Tarifa");

        var sinTarifa = await cli.GetFromJsonAsync<PrecioResueltoResp>($"/tarifas/resolver-precio?productoId={producto}");
        sinTarifa!.Precio.Should().Be(90m);
        sinTarifa.Origen.Should().Be("TarifaDefecto");

        var otroProducto = await CrearProducto(cli, "Sin tarifa", 33m);
        var catalogo = await cli.GetFromJsonAsync<PrecioResueltoResp>($"/tarifas/resolver-precio?productoId={otroProducto}");
        catalogo!.Precio.Should().Be(33m);
        catalogo.Origen.Should().Be("Catalogo");
    }

    [Fact]
    public async Task Asigna_una_tarifa_a_un_cliente()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var tarifa = await CrearTarifa(cli, "Tarifa del cliente");

        var cliente = await (await cli.PostAsJsonAsync("/clientes", new { Nombre = "Con tarifa", TarifaId = tarifa })).Content.ReadFromJsonAsync<ClienteResp>();

        var guardado = await cli.GetFromJsonAsync<ClienteResp>($"/clientes/{cliente!.Id}");
        guardado!.TarifaId.Should().Be(tarifa);
    }

    [Fact]
    public async Task Edita_y_borra_una_tarifa()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var tarifa = await CrearTarifa(cli, "Temporal");

        var editar = await cli.PutAsJsonAsync($"/tarifas/{tarifa}", new { Nombre = "Definitiva", EsDefecto = true, Activa = true });
        editar.StatusCode.Should().Be(HttpStatusCode.OK);

        var borrar = await cli.DeleteAsync(new Uri($"/tarifas/{tarifa}", UriKind.Relative));
        borrar.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var lista = await cli.GetFromJsonAsync<List<TarifaResp>>("/tarifas");
        lista!.Should().NotContain(t => t.Id == tarifa);
    }

    private static async Task<PrecioResueltoResp> Resolver(HttpClient cli, Guid producto, Guid? tarifa = null, string resto = "") =>
        (await cli.GetFromJsonAsync<PrecioResueltoResp>($"/tarifas/resolver-precio?productoId={producto}{(tarifa is { } t ? $"&tarifaId={t}" : "")}{resto}"))!;

    private static async Task<string> Codigo(HttpResponseMessage r) => (await r.Content.ReadFromJsonAsync<Problema>())!.Codigo;

    private static async Task<LineaResp> Fijar(HttpClient cli, Guid tarifa, object datos)
    {
        var r = await cli.PutAsJsonAsync($"/tarifas/{tarifa}/precios", datos);
        r.StatusCode.Should().Be(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<LineaResp>())!;
    }

    [Fact]
    public async Task Los_datos_de_la_tarifa_se_guardan_y_lo_que_no_viene_se_conserva()
    {
        var (cli, empresaId) = await Ayudas.ConEmpresaAsync(_fabrica);
        var r = await cli.PostAsJsonAsync("/tarifas", new { Nombre = "Tienda", Descripcion = "PVP con IVA", Divisa = "usd", PreciosConIva = true, PermiteCambiarPrecio = false, EmpresaId = empresaId });
        var t = (await r.Content.ReadFromJsonAsync<TarifaResp>())!;
        (t.Descripcion, t.Divisa, t.PreciosConIva, t.PermiteCambiarPrecio, t.EmpresaId).Should().Be(("PVP con IVA", "USD", true, false, (Guid?)empresaId));

        // La pantalla anterior solo manda nombre, código, fechas y si es la de por defecto.
        await cli.PutAsJsonAsync($"/tarifas/{t.Id}", new { Nombre = "Tienda", Codigo = "TIE", Activa = true });
        var luego = (await cli.GetFromJsonAsync<TarifaResp>($"/tarifas/{t.Id}"))!;
        (luego.Codigo, luego.Divisa, luego.PreciosConIva, luego.PermiteCambiarPrecio).Should().Be(("TIE", "USD", true, false));

        (await Codigo(await cli.PostAsJsonAsync("/tarifas", new { Nombre = "Otra", Codigo = "tie" }))).Should().Be("tarifa.codigo_duplicado");
        (await Codigo(await cli.PostAsJsonAsync("/tarifas", new { Nombre = "Ajena", EmpresaId = Guid.NewGuid() }))).Should().Be("tarifa.otra_empresa");
        (await cli.GetAsync($"/tarifas/{Guid.NewGuid()}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Hay_una_sola_tarifa_por_defecto_del_grupo_y_otra_de_la_empresa_que_va_antes()
    {
        var (cli, empresaId) = await Ayudas.ConEmpresaAsync(_fabrica);
        var producto = await CrearProducto(cli, "Con dos defectos", 100m);
        var vieja = await CrearTarifa(cli, "PVP viejo", esDefecto: true);
        var nueva = await CrearTarifa(cli, "PVP nuevo", esDefecto: true);
        await Fijar(cli, vieja, new { ProductoId = producto, Precio = 1m });
        await Fijar(cli, nueva, new { ProductoId = producto, Precio = 90m });
        (await cli.GetFromJsonAsync<List<TarifaResp>>("/tarifas"))!.Where(t => t.EsDefecto).Select(t => t.Id).Should().Equal(nueva);
        (await Resolver(cli, producto)).Precio.Should().Be(90m);

        var propia = (await (await cli.PostAsJsonAsync("/tarifas", new { Nombre = "PVP de la empresa", EsDefecto = true, EmpresaId = empresaId })).Content.ReadFromJsonAsync<TarifaResp>())!.Id;
        await Fijar(cli, propia, new { ProductoId = producto, Precio = 80m });
        (await cli.GetFromJsonAsync<List<TarifaResp>>("/tarifas"))!.Where(t => t.EsDefecto).Should().HaveCount(2);
        (await Resolver(cli, producto)).Precio.Should().Be(80m);
    }

    [Fact]
    public async Task Precios_por_fechas_tramos_y_unidad()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var producto = (await (await cli.PostAsJsonAsync("/productos", new
        {
            Nombre = "Agua", PrecioUnitario = 1m, PrecioCompra = 0.5m, CodigoIva = "IVA21", Unidad = "ud",
            Unidades = new[] { new { Unidad = "caja", Cantidad = 12m, EnUnidad = (string?)null } },
        })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        var tarifa = await CrearTarifa(cli, "Por cajas");
        var hoy = DateOnly.FromDateTime(DateTime.UtcNow);

        var linea = await Fijar(cli, tarifa, new
        {
            ProductoId = producto, Unidad = "CAJA",
            Precios = new object[]
            {
                new { Precio = 10.8m }, new { Precio = 9.6m, CantidadDesde = 10m },
                new { Precio = 6m, Desde = hoy.AddDays(10), Hasta = hoy.AddDays(20) },
            },
        });

        (linea.Unidad, linea.Precios.Count, linea.Precios.Count(p => p.Vigente)).Should().Be(("caja", 3, 2));
        (linea.Hoy!.Neto, linea.Hoy.SinIva, linea.Hoy.Margen).Should().Be((10.8m, 0.9m, 44.44m));
        (await Resolver(cli, producto, tarifa, "&cantidad=119")).Precio.Should().Be(0.9m);
        var alPorMayor = await Resolver(cli, producto, tarifa, "&cantidad=120");
        (alPorMayor.Precio, alPorMayor.CantidadDesde).Should().Be((0.8m, 120m));
        (await Resolver(cli, producto, tarifa, $"&fecha={hoy.AddDays(15):yyyy-MM-dd}")).Precio.Should().Be(0.5m);
        (await Resolver(cli, producto, tarifa, $"&fecha={hoy.AddDays(21):yyyy-MM-dd}")).Precio.Should().Be(0.9m);

        (await Codigo(await cli.PutAsJsonAsync($"/tarifas/{tarifa}/precios", new { ProductoId = producto, Unidad = "saco", Precio = 1m }))).Should().Be("precio_venta.unidad_desconocida");
        (await Codigo(await cli.PutAsJsonAsync($"/tarifas/{tarifa}/precios", new { ProductoId = producto }))).Should().Be("precio_venta.sin_precio");
    }

    [Fact]
    public async Task Precios_por_familia_y_para_todos_los_articulos()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var bebidas = (await (await cli.PostAsJsonAsync("/familias", new { Nombre = "Bebidas" })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        var vinos = (await (await cli.PostAsJsonAsync("/familias", new { Nombre = "Vinos", PadreId = bebidas })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        var vino = (await (await cli.PostAsJsonAsync("/productos", new { Nombre = "Vino", PrecioUnitario = 10m, CodigoIva = "IVA21", FamiliaId = vinos })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        var pan = await CrearProducto(cli, "Pan", 2m);
        var tarifa = await CrearTarifa(cli, "Mayorista");

        await Fijar(cli, tarifa, new { DescuentoPorcentaje = 5m });
        await Fijar(cli, tarifa, new { FamiliaId = bebidas, DescuentoPorcentaje = 20m });

        var p = await Resolver(cli, vino, tarifa);
        (p.Precio, p.PrecioSinDescuento, p.DescuentoPorcentaje, p.Ambito).Should().Be((8m, 10m, 20m, "Familia"));
        (await Resolver(cli, pan, tarifa)).Precio.Should().Be(1.9m);

        var lineas = (await cli.GetFromJsonAsync<List<LineaResp>>($"/tarifas/{tarifa}/precios"))!;
        lineas.Select(l => (l.Ambito, l.Nombre)).Should().Equal(("Todos", "Todos los artículos"), ("Familia", "Bebidas"));
        var resumen = (await cli.GetFromJsonAsync<TarifaResp>($"/tarifas/{tarifa}"))!;
        (resumen.NumeroLineas, resumen.Articulos, resumen.Familias).Should().Be((2, 0, 1));

        // Lo que cuesta el vino en cada tarifa, aunque no tenga precio propio.
        var enTarifas = (await cli.GetFromJsonAsync<List<EnTarifaResp>>($"/productos/{vino}/tarifas"))!.Single();
        enTarifas.Linea.Should().BeNull();
        (enTarifas.Aplicado!.Neto, enTarifas.Aplicado.Ambito).Should().Be((8m, "Familia"));

        // Con precios puestos, la familia no se puede borrar.
        (await cli.DeleteAsync($"/familias/{bebidas}")).StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Con_IVA_incluido_y_en_otra_divisa()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var producto = await CrearProducto(cli, "Camiseta", 20m);
        var tienda = (await (await cli.PostAsJsonAsync("/tarifas", new { Nombre = "Tienda", PreciosConIva = true })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        await Fijar(cli, tienda, new { ProductoId = producto, Precio = 12.1m });
        var p = await Resolver(cli, producto, tienda);
        (p.Precio, p.PrecioConIva).Should().Be((10m, 12.1m));

        var export = (await (await cli.PostAsJsonAsync("/tarifas", new { Nombre = "Export", Divisa = "USD" })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        await Fijar(cli, export, new { ProductoId = producto, Precio = 10m });
        var sinCambio = await Resolver(cli, producto, export);
        (sinCambio.Precio, sinCambio.Origen, sinCambio.FaltaCambio).Should().Be((20m, "Catalogo", "USD"));
    }

    [Fact]
    public async Task Copia_una_tarifa_y_apunta_cada_cambio_en_el_historico()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var producto = await CrearProducto(cli, "Con historia", 100m);
        var tarifa = await CrearTarifa(cli, "Origen", esDefecto: true);
        await Fijar(cli, tarifa, new { ProductoId = producto, Precio = 90m });
        var linea = await Fijar(cli, tarifa, new { ProductoId = producto, Precio = 85m, DescuentoPorcentaje = 5m });

        var copia = (await (await cli.PostAsJsonAsync($"/tarifas/{tarifa}/copia", new { Nombre = "Copia" })).Content.ReadFromJsonAsync<TarifaResp>())!;
        (copia.EsDefecto, copia.NumeroLineas).Should().Be((false, 1));
        (await Resolver(cli, producto, copia.Id)).Precio.Should().Be(80.75m);
        (await cli.GetFromJsonAsync<HistoricoResp>($"/tarifas/{copia.Id}/historico"))!.Cambios.Single().Proceso.Should().Be("Copia");

        (await cli.DeleteAsync($"/tarifas/precios/{linea.Id}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        var historico = (await cli.GetFromJsonAsync<HistoricoResp>($"/tarifas/{tarifa}/historico"))!;
        historico.Total.Should().Be(3);
        historico.Cambios.Select(c => (c.Anterior?.Precio, c.Nuevo?.Precio)).Should().Equal((85m, null), (90m, 85m), (null, 90m));
        historico.Cambios.Should().OnlyContain(c => c.Nombre == "Con historia" && c.Proceso == "Manual" && !string.IsNullOrEmpty(c.Usuario));
        (await cli.GetFromJsonAsync<HistoricoResp>($"/tarifas/{tarifa}/historico?limite=1"))!.Cambios.Should().HaveCount(1);
        (await Resolver(cli, producto, tarifa)).Origen.Should().Be("Catalogo");
    }

    [Fact]
    public async Task No_se_elimina_una_tarifa_que_tienen_clientes_pero_si_se_desactiva()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var producto = await CrearProducto(cli, "De baja", 10m);
        var tarifa = await CrearTarifa(cli, "En uso");
        await Fijar(cli, tarifa, new { ProductoId = producto, Precio = 8m });
        var cliente = (await (await cli.PostAsJsonAsync("/clientes", new { Nombre = "Con la tarifa", TarifaId = tarifa })).Content.ReadFromJsonAsync<IdResp>())!.Id;

        var borrar = await cli.DeleteAsync($"/tarifas/{tarifa}");
        borrar.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await Codigo(borrar)).Should().Be("tarifa.en_uso");
        (await cli.GetFromJsonAsync<List<ClienteDeTarifaResp>>($"/tarifas/{tarifa}/clientes"))!.Select(c => c.Id).Should().Equal(cliente);
        (await cli.GetFromJsonAsync<Dictionary<Guid, int>>("/tarifas/clientes"))!.Should().Contain(tarifa, 1);

        await cli.PutAsJsonAsync($"/tarifas/{tarifa}", new { Nombre = "En uso", Activa = false });
        (await Resolver(cli, producto, tarifa)).Origen.Should().Be("Catalogo");
        (await cli.GetFromJsonAsync<List<TarifaResp>>("/tarifas?soloActivas=true"))!.Should().NotContain(t => t.Id == tarifa);

        // Un artículo con precio en una tarifa no se elimina.
        (await cli.DeleteAsync($"/productos/{producto}")).StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Si_cambia_el_nombre_de_una_unidad_o_el_articulo_la_deja_el_precio_sigue_valiendo_lo_mismo()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        object Articulo(params object[] unidades) => new { Nombre = "Zumo", Referencia = "ZUMO", PrecioUnitario = 1m, CodigoIva = "IVA21", Unidad = "ud", Unidades = unidades };
        var producto = (await (await cli.PostAsJsonAsync("/productos", Articulo(new { Unidad = "caja", Cantidad = 6m }))).Content.ReadFromJsonAsync<IdResp>())!.Id;
        var tarifa = await CrearTarifa(cli, "Zumos");
        await Fijar(cli, tarifa, new { ProductoId = producto, Unidad = "caja", Precio = 5.4m });

        (await cli.PutAsJsonAsync($"/productos/{producto}", Articulo())).StatusCode.Should().Be(HttpStatusCode.OK);

        var linea = (await cli.GetFromJsonAsync<List<LineaResp>>($"/tarifas/{tarifa}/precios"))!.Single();
        (linea.Unidad, linea.PrecioPor, linea.Precios.Single().Precio).Should().Be(("ud", 6m, 5.4m));
        (await Resolver(cli, producto, tarifa)).Precio.Should().Be(0.9m);
    }

    private sealed record SeleccionResp(string Token);

    [Fact]
    public async Task La_tarifa_de_una_empresa_no_la_ven_las_demas_del_grupo()
    {
        var (cli, empresaA) = await Ayudas.ConEmpresaAsync(_fabrica);
        var grupo = (await cli.GetFromJsonAsync<IdResp>("/grupos/actual"))!.Id;
        var producto = await CrearProducto(cli, "De las dos", 100m);
        var suya = (await (await cli.PostAsJsonAsync("/tarifas", new { Nombre = "PVP", EsDefecto = true, EmpresaId = empresaA })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        await Fijar(cli, suya, new { ProductoId = producto, Precio = 90m });
        var comun = await CrearTarifa(cli, "Común");

        var empresaB = (await (await cli.PostAsJsonAsync("/empresas", new { Nif = Ayudas.GenerarNif(), RazonSocial = "Empresa B SL", GrupoId = grupo })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        var sel = await (await cli.PostAsync($"/empresas/{empresaB}/seleccionar", null)).Content.ReadFromJsonAsync<SeleccionResp>();
        cli.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", sel!.Token);

        (await cli.GetFromJsonAsync<List<TarifaResp>>("/tarifas"))!.Select(t => t.Id).Should().Equal(comun);
        (await cli.GetAsync($"/tarifas/{suya}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await cli.GetAsync($"/tarifas/{suya}/precios")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Resolver(cli, producto, suya)).Precio.Should().Be(100m);
        (await cli.PostAsJsonAsync("/tarifas", new { Nombre = "PVP", EmpresaId = empresaB })).StatusCode.Should().Be(HttpStatusCode.OK, "cada empresa puede tener su PVP");
    }
}
