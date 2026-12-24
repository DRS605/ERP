using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using UglyToad.PdfPig;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Pruebas de integración de lo que cuesta y lo que deja cada artículo: sus costes en la ficha, el informe de márgenes y el cambio de los
/// precios de las fichas en bloque.
/// </summary>
public sealed class MargenesEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public MargenesEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private static DateOnly Hoy => Ayudas.Hoy;

    private sealed record IdResp(Guid Id);

    private sealed record CosteResp(string Clase, decimal Importe, DateOnly? Fecha, string? Detalle, Guid? ProveedorId, bool Habitual, bool DeValoracion);

    private sealed record CostesResp(string Metodo, decimal Existencias, decimal Valor, List<CosteResp> Costes);

    private sealed record ArticuloResp(Guid ProductoId, string? Referencia, string Articulo, string? Familia, string? Marca, decimal Precio, decimal PrecioConIva, decimal? Coste, bool CosteDeFicha,
        decimal? Margen, decimal? MargenPorcentaje, decimal? Objetivo, decimal? PrecioObjetivo, string Situacion, bool SegunComponentes);

    private sealed record GrupoResp(string Nombre, List<ArticuloResp> Articulos);

    private sealed record ResumenResp(int Articulos, int SinPrecio, int SinCoste, int BajoCoste, int BajoObjetivo, int EnObjetivo, int SinObjetivo);

    private sealed record InformeResp(string? Tarifa, List<string> Filtros, List<GrupoResp> Grupos, ResumenResp Resumen)
    {
        public List<ArticuloResp> Todos => Grupos.SelectMany(g => g.Articulos).ToList();
    }

    private sealed record CambioResp(Guid ProductoId, string Nombre, string? Codigo, decimal? Partida, decimal Antes, decimal Despues, decimal DespuesConIva, decimal? Margen, bool Cambia, List<string> Avisos,
        string? Error);

    private sealed record CambiosResp(List<CambioResp> Articulos, int Cambian, int ConError, bool Aplicado);

    private sealed record HistoricoResp(decimal PrecioVenta, decimal PrecioCompra, string? Usuario, string Proceso, string? Detalle);

    private static async Task<T> LeerAsync<T>(HttpResponseMessage r)
    {
        r.IsSuccessStatusCode.Should().BeTrue(await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task<Guid> CrearAsync(HttpClient c, string ruta, object datos) => (await LeerAsync<IdResp>(await c.PostAsJsonAsync(ruta, datos))).Id;

    private static Task<Guid> ArticuloAsync(HttpClient c, string codigo, decimal precio, decimal coste, Guid? familia = null, bool seVende = true, Guid? marca = null, Guid? habitual = null) =>
        CrearAsync(c, "/productos", new
        {
            Referencia = codigo, Nombre = $"Artículo {codigo}", PrecioUnitario = precio, PrecioCompra = coste, CodigoIva = "IVA21", Tipo = "Bien", Unidad = "ud", FamiliaId = familia, SeVende = seVende,
            MarcaId = marca, ControlarStock = true, ProveedorHabitualId = habitual,
        });

    private static async Task EntradaAsync(HttpClient c, Guid articulo, Guid almacen, decimal cantidad, decimal coste, DateOnly? fecha = null, string? referencia = null) =>
        await LeerAsync<JsonElement>(await c.PostAsJsonAsync("/inventario/entrada", new { ProductoId = articulo, AlmacenId = almacen, Cantidad = cantidad, CosteUnitario = coste, Fecha = fecha, Referencia = referencia }));

    private static async Task<InformeResp> InformeAsync(HttpClient c, string consulta = "") => (await c.GetFromJsonAsync<InformeResp>($"/informes/margenes{consulta}"))!;

    private static async Task<CambiosResp> CambiarAsync(HttpClient c, object comando) => await LeerAsync<CambiosResp>(await c.PostAsJsonAsync("/productos/precios", comando));

    private static async Task<(decimal Venta, decimal Compra)> PreciosAsync(HttpClient c, Guid id)
    {
        var p = await c.GetFromJsonAsync<JsonElement>($"/productos/{id}");
        return (p.GetProperty("precioUnitario").GetDecimal(), p.GetProperty("precioCompra").GetDecimal());
    }

    [Fact]
    public async Task La_ficha_dice_lo_que_cuesta_en_el_almacen_y_a_cada_proveedor()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var habitual = await CrearAsync(c, "/proveedores", new { Nombre = "Ferretería SL", NifFiscal = Ayudas.GenerarNif() });
        var otro = await CrearAsync(c, "/proveedores", new { Nombre = "Aceros SA", NifFiscal = Ayudas.GenerarNif() });
        var tornillo = await ArticuloAsync(c, "TOR", 20m, 6m, habitual: habitual);
        var almacen = await CrearAsync(c, "/inventario/almacenes", new { Codigo = "A1", Nombre = "Central" });
        await EntradaAsync(c, tornillo, almacen, 30m, 8m, Hoy.AddDays(-5));
        await EntradaAsync(c, tornillo, almacen, 10m, 12m, Hoy.AddDays(-1), "ALB-77");
        await LeerAsync<JsonElement>(await c.PutAsJsonAsync($"/productos/{tornillo}/proveedores", new
        {
            Proveedores = new object[]
            {
                new { ProveedorId = habitual, Precios = new[] { new { Desde = Hoy.AddDays(-30), Precio = 7.5m } } },
                new { ProveedorId = otro, Precios = new[] { new { Desde = Hoy.AddDays(-30), Precio = 7m } } },
            },
        }));

        var r = (await c.GetFromJsonAsync<CostesResp>($"/productos/{tornillo}/costes"))!;

        (r.Existencias, r.Costes.Count(x => x.DeValoracion)).Should().Be((40m, 1));
        r.Costes.Where(x => x.Clase != "Ficha").Select(x => (x.Clase, x.Importe)).Should().Equal(("Medio", 9m), ("Fifo", 8m), ("UltimaCompra", 12m), ("Proveedor", 7.5m), ("Proveedor", 7m));
        var ultima = r.Costes.Single(x => x.Clase == "UltimaCompra");
        (ultima.Fecha, ultima.Detalle).Should().Be((Hoy.AddDays(-1), "ALB-77"));
        r.Costes.Where(x => x.Clase == "Proveedor").Select(x => (x.Detalle, x.Habitual)).Should().Equal(("Ferretería SL", true), ("Aceros SA", false));

        // Sin entradas ni proveedores solo queda el de la ficha; sin coste, ninguno.
        (await c.GetFromJsonAsync<CostesResp>($"/productos/{await ArticuloAsync(c, "NUE", 5m, 2m)}/costes"))!.Costes.Select(x => (x.Clase, x.Importe)).Should().Equal(("Ficha", 2m));
        (await c.GetFromJsonAsync<CostesResp>($"/productos/{await ArticuloAsync(c, "NAD", 5m, 0m)}/costes"))!.Costes.Should().BeEmpty();
        (await c.GetAsync(new Uri($"/productos/{Guid.NewGuid()}/costes", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task El_informe_dice_que_deja_cada_articulo_y_si_llega_a_lo_que_se_quiere()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var ferreteria = await CrearAsync(c, "/familias", new { Nombre = "Ferretería", MargenObjetivo = 30m });
        var tornillos = await CrearAsync(c, "/familias", new { Nombre = "Tornillos", PadreId = ferreteria });
        var papeleria = await CrearAsync(c, "/familias", new { Nombre = "Papelería" });
        var marca = await CrearAsync(c, "/marcas", new { Nombre = "Acme" });
        var bien = await ArticuloAsync(c, "BIEN", 10m, 7m, tornillos, marca: marca);
        await ArticuloAsync(c, "POCO", 9m, 7m, tornillos);
        await ArticuloAsync(c, "PIERDE", 6m, 7m, ferreteria);
        await ArticuloAsync(c, "CERO", 0m, 7m, ferreteria);
        await ArticuloAsync(c, "NOSE", 5m, 0m, ferreteria);
        await ArticuloAsync(c, "PAPEL", 5m, 2m, papeleria);
        await ArticuloAsync(c, "INTERNO", 5m, 2m, papeleria, seVende: false);

        var r = await InformeAsync(c);

        r.Resumen.Should().Be(new ResumenResp(6, 1, 1, 1, 1, 1, 1));
        r.Grupos.Select(g => g.Nombre).Should().Equal("Ferretería", "Ferretería > Tornillos", "Papelería");
        var poco = r.Todos.Single(a => a.Referencia == "POCO");
        (poco.Margen, poco.MargenPorcentaje, poco.Objetivo, poco.PrecioObjetivo, poco.PrecioConIva, poco.Situacion).Should().Be((2m, 22.22m, 30m, 10m, 10.89m, "BajoObjetivo"));
        r.Todos.Single(a => a.Referencia == "BIEN").Situacion.Should().Be("EnObjetivo");
        r.Todos.Single(a => a.Referencia == "PAPEL").Situacion.Should().Be("SinObjetivo");

        // La situación filtra la lista, no el resumen; los demás filtros, los dos.
        var pierden = await InformeAsync(c, $"?situacion=BajoCoste&familia={ferreteria}");
        (pierden.Todos.Single().Referencia, pierden.Todos.Single().MargenPorcentaje, pierden.Resumen.Articulos).Should().Be(("PIERDE", -16.67m, 5));
        pierden.Filtros.Should().Equal("Familia: Ferretería", "Por debajo del coste");
        (await InformeAsync(c, $"?marca={marca}&agrupar=Marca")).Grupos.Single().Nombre.Should().Be("Acme");
        (await InformeAsync(c, "?texto=papel&agrupar=Ninguna")).Todos.Should().ContainSingle();
        (await InformeAsync(c, "?orden=Margen&agrupar=Ninguna")).Todos.Select(a => a.Referencia).Should().StartWith(["PIERDE", "POCO", "BIEN", "PAPEL"]);

        // Con la última entrada del almacén; el que no ha entrado se mira con el coste de su ficha y se dice.
        var almacen = await CrearAsync(c, "/inventario/almacenes", new { Codigo = "A1", Nombre = "Central" });
        await EntradaAsync(c, bien, almacen, 5m, 9m);
        var ultima = (await InformeAsync(c, "?coste=UltimaCompra")).Todos;
        ultima.Where(a => a.Referencia is "BIEN" or "POCO").Select(a => (a.Referencia, a.Coste, a.CosteDeFicha, a.Situacion)).Should().BeEquivalentTo(new[] { ("BIEN", 9m, false, "BajoObjetivo"), ("POCO", 7m, true, "BajoObjetivo") });

        // Con los precios de una tarifa.
        var tarifa = await CrearAsync(c, "/tarifas", new { Nombre = "Mayorista" });
        await LeerAsync<JsonElement>(await c.PutAsJsonAsync($"/tarifas/{tarifa}/precios", new { ProductoId = bien, Unidad = "ud", PrecioPor = 1m, Precios = new[] { new { Precio = 10m, Descuento = 20m } } }));
        var deTarifa = await InformeAsync(c, $"?tarifa={tarifa}");
        (deTarifa.Tarifa, deTarifa.Todos.Single(a => a.Referencia == "BIEN").Precio, deTarifa.Todos.Single(a => a.Referencia == "POCO").Precio).Should().Be(("Mayorista", 8m, 9m));

        var pdf = await c.GetAsync(new Uri($"/informes/margenes/pdf?tarifa={tarifa}", UriKind.Relative));
        pdf.IsSuccessStatusCode.Should().BeTrue(await pdf.Content.ReadAsStringAsync());
        using var leido = PdfDocument.Open(await pdf.Content.ReadAsByteArrayAsync());
        string.Join(' ', leido.GetPage(1).GetWords().Select(w => w.Text)).Should().Contain("MÁRGENES").And.Contain("Tarifa Mayorista").And.Contain("PIERDE").And.Contain("12,5 %");
        var csv = await c.GetAsync(new Uri("/informes/margenes/csv?situacion=BajoCoste", UriKind.Relative));
        (await csv.Content.ReadAsStringAsync()).TrimEnd('\n').Split('\n').Should().HaveCount(2).And.Contain(l => l.EndsWith("Por debajo del coste", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Los_precios_de_las_fichas_se_cambian_en_bloque_viendo_antes_como_quedan()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var familia = await CrearAsync(c, "/familias", new { Nombre = "Ferretería", MargenObjetivo = 30m });
        var tornillo = await ArticuloAsync(c, "TOR", 9m, 7m, familia);
        var clavo = await ArticuloAsync(c, "CLA", 5m, 0m, familia);
        var papel = await ArticuloAsync(c, "PAP", 3m, 2m);
        var comando = new { Precio = "Venta", Partida = "Coste", Modo = "MargenFamilia", Valor = 0m, FamiliaId = familia, ConIva = true, Multiplo = 1m, Menos = 0.01m, HaciaArriba = true };

        var previo = await CambiarAsync(c, comando);

        (previo.Cambian, previo.ConError, previo.Aplicado).Should().Be((1, 1, false));
        // 7 € y un 30 % son 10 €, 12,10 € con IVA: hacia arriba, el siguiente terminado en ,99 es 12,99 €.
        var suyo = previo.Articulos.Single(a => a.Codigo == "TOR");
        (suyo.Partida, suyo.Antes, suyo.Despues, suyo.DespuesConIva, suyo.Margen).Should().Be((7m, 9m, 10.7355m, 12.99m, 34.80m));
        previo.Articulos.Single(a => a.Codigo == "CLA").Error.Should().Be("Sin coste.");
        (await PreciosAsync(c, tornillo)).Should().Be((9m, 7m), "solo se ha previsualizado");

        (await CambiarAsync(c, new { comando.Precio, comando.Partida, comando.Modo, comando.FamiliaId, comando.ConIva, comando.Multiplo, comando.Menos, comando.HaciaArriba, Previsualizar = false })).Aplicado.Should().BeTrue();
        (await PreciosAsync(c, tornillo)).Should().Be((10.7355m, 7m));
        (await PreciosAsync(c, clavo)).Venta.Should().Be(5m);
        var historico = (await c.GetFromJsonAsync<List<HistoricoResp>>($"/productos/{tornillo}/precios"))!;
        historico.Select(h => (h.PrecioVenta, h.Proceso, h.Detalle)).Should().Equal((10.7355m, "Modificacion", "Coste de la ficha con el margen de su familia, terminado en ,99 con IVA"), (9m, "Manual", null));
        historico[0].Usuario.Should().NotBeNullOrEmpty();

        // Repetirlo no cambia nada.
        (await CambiarAsync(c, comando)).Cambian.Should().Be(0);

        // Con un margen menor bajaría: si solo pueden subir, se queda como está.
        var margen = new { Precio = "Venta", Partida = "Coste", Modo = "Margen", Valor = 20m, FamiliaId = familia };
        (await CambiarAsync(c, margen)).Articulos.Single(a => a.Codigo == "TOR").Despues.Should().Be(8.75m);
        (await CambiarAsync(c, new { margen.Precio, margen.Partida, margen.Modo, margen.Valor, margen.FamiliaId, SoloSubir = true })).Cambian.Should().Be(0);

        // Solo los elegidos, y el de compra.
        var compra = await CambiarAsync(c, new { Precio = "Compra", Partida = "Suyo", Modo = "Porcentaje", Valor = 10m, ProductoIds = new[] { papel, clavo }, Previsualizar = false });
        (compra.Cambian, compra.ConError, compra.Articulos.Single(a => a.Codigo == "PAP").Margen).Should().Be((1, 1, null));
        (await PreciosAsync(c, papel)).Should().Be((3m, 2.2m));

        // El informe de cambios de precio también dice cómo.
        var cambios = await c.GetFromJsonAsync<JsonElement>("/informes/cambios-precio?de=Ficha&proceso=Modificacion&agrupar=Ninguna");
        cambios.GetProperty("total").GetInt32().Should().Be(1);
    }

    [Fact]
    public async Task Un_kit_se_recalcula_solo_y_una_plantilla_lleva_a_sus_variantes()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var a = await ArticuloAsync(c, "A", 10m, 5m);
        var kit = await CrearAsync(c, "/productos", new { Referencia = "KIT", Nombre = "Lote", PrecioUnitario = 0m, CodigoIva = "IVA21", Tipo = "Bien", Unidad = "ud" });
        await LeerAsync<JsonElement>(await c.PutAsJsonAsync($"/productos/{kit}/composicion", new { PrecioSegunComponentes = true, CosteSegunComponentes = true, Componentes = new[] { new { ComponenteId = a, Cantidad = 2m } } }));
        (await PreciosAsync(c, kit)).Should().Be((20m, 10m));
        var camiseta = await ArticuloAsync(c, "CAM", 12m, 6m);
        var talla = await CrearAsync(c, $"/productos/{camiseta}/variantes", new { Atributos = new[] { new { Nombre = "Talla", Valor = "M" } } });

        var r = await CambiarAsync(c, new { Precio = "Venta", Partida = "Suyo", Modo = "Importe", Valor = 1m, ProductoIds = new[] { a, kit, camiseta }, Previsualizar = false });

        r.Articulos.Single(x => x.ProductoId == kit).Error.Should().Be("El precio se calcula a partir de sus componentes.");
        (r.Cambian, (await PreciosAsync(c, kit)).Venta, (await PreciosAsync(c, talla)).Venta).Should().Be((3, 22m, 13m));
        var historico = (await c.GetFromJsonAsync<List<HistoricoResp>>($"/productos/{kit}/precios"))!;
        historico[0].Proceso.Should().Be("Componentes");
        (await c.GetFromJsonAsync<CostesResp>($"/productos/{kit}/costes"))!.Costes.Select(x => (x.Clase, x.Importe)).Should().Equal(("Componentes", 10m));

        // La plantilla no se vende: en los márgenes sale su variante.
        (await InformeAsync(c)).Todos.Select(x => x.ProductoId).Should().Contain(talla).And.NotContain(camiseta);
    }

    [Fact]
    public async Task Quien_solo_consulta_ve_los_margenes_pero_no_cambia_los_precios()
    {
        var (c, empresa) = await Ayudas.ConEmpresaAsync(_fabrica);
        var articulo = await ArticuloAsync(c, "TOR", 9m, 7m);
        var email = Ayudas.EmailUnico();
        var invitado = await LeerAsync<JsonElement>(await c.PostAsJsonAsync("/usuarios/invitar", new { Email = email, Nombre = "Lee", Rol = "solo_lectura" }));
        var lector = _fabrica.CreateClient();
        await lector.PostAsJsonAsync("/auth/restablecer", new { Token = invitado.GetProperty("enlaceContrasena").GetString(), NuevaContrasena = "contrasena123" });
        async Task ConTokenAsync(HttpResponseMessage r) => lector.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await LeerAsync<JsonElement>(r)).GetProperty("token").GetString());
        await ConTokenAsync(await lector.PostAsJsonAsync("/auth/login", new { Email = email, Contrasena = "contrasena123" }));
        await ConTokenAsync(await lector.PostAsync(new Uri($"/empresas/{empresa}/seleccionar", UriKind.Relative), null));

        (await InformeAsync(lector)).Todos.Should().ContainSingle();
        (await lector.GetFromJsonAsync<CostesResp>($"/productos/{articulo}/costes"))!.Costes.Should().ContainSingle();
        (await lector.PostAsJsonAsync("/productos/precios", new { Precio = "Venta", Partida = "Suyo", Modo = "Porcentaje", Valor = 5m })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData("Venta", "Suyo", "Porcentaje", 0, "precios.sin_cambio")]
    [InlineData("Venta", "Suyo", "Margen", 20, "precios.margen_sin_coste")]
    [InlineData("Venta", "Coste", "Margen", 100, "precios.margen_no_valido")]
    [InlineData("Venta", "Suyo", "Descuento", 10, "precios.modo_no_valido")]
    [InlineData("Venta", "OtraTarifa", "Porcentaje", 10, "precios.partida_no_valida")]
    [InlineData("Compra", "Coste", "Porcentaje", 10, "precios.partida_no_valida")]
    [InlineData("Compra", "CosteMedio", "Margen", 10, "precios.margen_sin_coste")]
    public async Task Lo_que_no_tiene_sentido_se_rechaza(string precio, string partida, string modo, int valor, string codigo)
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var r = await c.PostAsJsonAsync("/productos/precios", new { Precio = precio, Partida = partida, Modo = modo, Valor = valor });
        (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("codigo").GetString().Should().Be(codigo);
    }
}
