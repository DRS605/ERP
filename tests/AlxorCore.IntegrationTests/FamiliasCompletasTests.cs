using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// La ficha completa de la familia: código único y numerado, lo que heredan sus subfamilias y sus artículos nuevos, su
/// nombre en las reglas de contabilización, la baja con sus subfamilias y los procesos sobre los artículos que ya tiene.
/// </summary>
public sealed class FamiliasCompletasTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public FamiliasCompletasTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdDto(Guid Id);
    private sealed record SeleccionDto(string Token);

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage r, HttpStatusCode esperado = HttpStatusCode.OK)
    {
        var texto = await r.Content.ReadAsStringAsync();
        r.StatusCode.Should().Be(esperado, texto);
        return JsonDocument.Parse(texto).RootElement.Clone();
    }

    private static async Task<JsonElement> CrearAsync(HttpClient c, string ruta, object datos) =>
        await JsonAsync(await c.PostAsJsonAsync(ruta, datos), HttpStatusCode.Created);

    private static async Task<JsonElement> LeerAsync(HttpClient c, string ruta) => await JsonAsync(await c.GetAsync(new Uri(ruta, UriKind.Relative)));

    private static async Task ErrorAsync(HttpResponseMessage r, HttpStatusCode estado, string codigo) =>
        (await JsonAsync(r, estado)).GetProperty("codigo").GetString().Should().Be(codigo);

    private static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();

    private static string? Texto(JsonElement e, string campo) => e.GetProperty(campo) is { ValueKind: not JsonValueKind.Null } v ? v.ToString() : null;

    private static Task<HttpResponseMessage> AccionAsync(HttpClient c, string ruta) => c.PostAsync(new Uri(ruta, UriKind.Relative), null);

    [Fact]
    public async Task Sin_codigo_toma_el_siguiente_y_no_se_repiten_ni_el_codigo_ni_el_nombre()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var fruta = await CrearAsync(c, "/familias", new { Nombre = "Fruta" });
        Texto(fruta, "codigo").Should().Be("001");
        Texto(await CrearAsync(c, "/familias", new { Nombre = "Verdura", Codigo = "VER" }), "codigo").Should().Be("VER");
        var tercera = await CrearAsync(c, "/familias", new { Nombre = "Cítricos", PadreId = Id(fruta) });
        Texto(tercera, "codigo").Should().Be("002");

        await ErrorAsync(await c.PostAsJsonAsync("/familias", new { Nombre = "Otra", Codigo = "ver" }), HttpStatusCode.Conflict, "familia.codigo_duplicado");
        await ErrorAsync(await c.PostAsJsonAsync("/familias", new { Nombre = "cítricos", PadreId = Id(fruta) }), HttpStatusCode.Conflict, "familia.nombre_duplicado");
        await ErrorAsync(await c.PutAsJsonAsync($"/familias/{Id(tercera)}", new { Codigo = "001" }), HttpStatusCode.Conflict, "familia.codigo_duplicado");
        // En otra rama sí puede llamarse igual.
        await CrearAsync(c, "/familias", new { Nombre = "Cítricos" });
    }

    [Fact]
    public async Task La_ficha_guarda_todos_sus_valores_y_dice_los_que_reciben_sus_articulos()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var proveedor = Id(await CrearAsync(c, "/proveedores", new { Nombre = "Cooperativa", NifFiscal = Ayudas.GenerarNif() }));
        var fruta = await CrearAsync(c, "/familias", new
        {
            Nombre = "Fruta", Codigo = "FRU", Observaciones = "Fresca", CodigoIvaDefecto = "iva4", CodigoIvaCompraDefecto = "IVA4", ProveedorHabitualId = proveedor,
            MargenObjetivo = 25m, PrefijoArticulos = "FR-", Clase = "MateriaPrima", Unidad = "KG", ControlarStock = true, Seguimiento = "Lote", SeVende = true, SeCompra = true,
            CodigoIntrastat = "0805.10.22", PaisOrigen = "es",
        });
        var citricos = Id(await CrearAsync(c, "/familias", new { Nombre = "Cítricos", PadreId = Id(fruta), MargenObjetivo = 30m }));

        var suya = await LeerAsync(c, $"/familias/{citricos}");
        (Texto(suya, "codigoIvaDefecto"), Texto(suya, "margenObjetivo"), Texto(suya, "unidad")).Should().Be((null, "30.00", null));
        var efectivos = suya.GetProperty("efectivos");
        new[] { "codigoIva", "codigoIvaCompra", "proveedorHabitualId", "margenObjetivo", "prefijoArticulos", "clase", "unidad", "controlarStock", "seguimiento", "codigoIntrastat", "paisOrigen" }
            .Select(x => Texto(efectivos, x)).Should().Equal("IVA4", "IVA4", proveedor.ToString(), "30.00", "FR-", "MateriaPrima", "kg", "True", "Lote", "08051022", "ES");

        // Solo cambia lo que se manda; null lo vuelve a heredar.
        var cambiada = await JsonAsync(await c.PutAsJsonAsync($"/familias/{Id(fruta)}", new { MargenObjetivo = (decimal?)null, Observaciones = "Fresca y seca" }));
        (Texto(cambiada, "margenObjetivo"), Texto(cambiada, "observaciones"), Texto(cambiada, "seguimiento"), Texto(cambiada, "codigo"))
            .Should().Be((null, "Fresca y seca", "Lote", "FRU"));

        foreach (var (datos, codigo) in new (object, string)[]
        {
            (new { Nombre = "X", MargenObjetivo = 100m }, "familia.margen_no_valido"),
            (new { Nombre = "X", Unidad = "bidón raro" }, "familia.unidad_no_valida"),
            (new { Nombre = "X", CodigoIvaDefecto = "IVA99" }, "impuesto.desconocido"),
            (new { Nombre = "X", ProveedorHabitualId = Guid.NewGuid() }, "familia.proveedor_no_valido"),
            (new { Nombre = "X", Clase = "Servicio", ControlarStock = true }, "familia.servicio_con_stock"),
        })
        {
            await ErrorAsync(await c.PostAsJsonAsync("/familias", datos), HttpStatusCode.BadRequest, codigo);
        }

        (await c.GetAsync(new Uri($"/familias/{Guid.NewGuid()}", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Un_articulo_nuevo_toma_de_su_familia_lo_que_no_trae_y_el_codigo_con_su_prefijo()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var proveedor = Id(await CrearAsync(c, "/proveedores", new { Nombre = "Cooperativa", NifFiscal = Ayudas.GenerarNif() }));
        var fruta = Id(await CrearAsync(c, "/familias", new
        {
            Nombre = "Fruta", CodigoIvaDefecto = "IVA4", ProveedorHabitualId = proveedor, PrefijoArticulos = "FR", Clase = "MateriaPrima", Unidad = "kg",
            ControlarStock = true, Seguimiento = "Lote", SeVende = false, CodigoIntrastat = "08051022", PaisOrigen = "ES",
        }));
        var citricos = Id(await CrearAsync(c, "/familias", new { Nombre = "Cítricos", PadreId = fruta, PrefijoArticulos = "CIT-" }));

        Texto(await LeerAsync(c, $"/productos/siguiente-codigo?familiaId={citricos}"), "codigo").Should().Be("CIT-0001");
        var naranja = await CrearAsync(c, "/productos", new { Nombre = "Naranja", PrecioUnitario = 1m, FamiliaId = citricos });
        new[] { "referencia", "codigoIva", "proveedorHabitualId", "clase", "tipo", "unidad", "controlarStock", "seguimiento", "seVende", "codigoIntrastat", "paisOrigen", "familia" }
            .Select(x => Texto(naranja, x)).Should().Equal("CIT-0001", "IVA4", proveedor.ToString(), "MateriaPrima", "Bien", "kg", "True", "Lote", "False", "08051022", "ES", "Cítricos");

        // Lo que trae el alta manda sobre la familia, y también se puede escribir la familia por su ruta.
        var zumo = await CrearAsync(c, "/productos", new { Nombre = "Zumo", PrecioUnitario = 1m, Familia = "Fruta > Cítricos", CodigoIva = "IVA10", Seguimiento = "Ninguno", SeVende = true, Unidad = "ud" });
        (Texto(zumo, "referencia"), zumo.GetProperty("familiaId").GetGuid(), Texto(zumo, "codigoIva"), Texto(zumo, "seguimiento"), Texto(zumo, "seVende"), Texto(zumo, "unidad"), Texto(zumo, "controlarStock"))
            .Should().Be(("CIT-0002", citricos, "IVA10", "Ninguno", "True", "ud", "True"));

        // La ficha, que ya enseña lo de la familia, manda lo que queda: lo quitado no vuelve.
        var sinNada = await CrearAsync(c, "/productos", new { Nombre = "Muestra", PrecioUnitario = 1m, FamiliaId = citricos, Clase = "MateriaPrima", HeredarDeFamilia = false });
        (Texto(sinNada, "controlarStock"), Texto(sinNada, "paisOrigen"), Texto(sinNada, "proveedorHabitualId"), Texto(sinNada, "referencia")).Should().Be(("False", null, null, "CIT-0003"));

        // Actualizar el precio no vuelve a poner lo de la familia; quitarle la familia quita también su nombre.
        var igual = await JsonAsync(await c.PutAsJsonAsync($"/productos/{Id(sinNada)}", new { PrecioUnitario = 2m }));
        (Texto(igual, "controlarStock"), Texto(igual, "clase")).Should().Be(("False", "MateriaPrima"));
        var suelta = await JsonAsync(await c.PutAsJsonAsync($"/productos/{Id(sinNada)}", new { FamiliaId = (Guid?)null }));
        (Texto(suelta, "familiaId"), Texto(suelta, "familia")).Should().Be((null, null));
    }

    [Fact]
    public async Task Las_variantes_llevan_la_familia_de_su_plantilla_y_cambian_con_ella()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var ropa = Id(await CrearAsync(c, "/familias", new { Nombre = "Ropa" }));
        var saldo = Id(await CrearAsync(c, "/familias", new { Nombre = "Saldo" }));
        var camiseta = Id(await CrearAsync(c, "/productos", new { Nombre = "Camiseta", PrecioUnitario = 9m, CodigoIva = "IVA21", Tipo = "Bien", FamiliaId = ropa, PaisOrigen = "PT", PesoNeto = 0.2m }));
        async Task<Guid> VarianteAsync(string talla) =>
            Id(await CrearAsync(c, $"/productos/{camiseta}/variantes", new { Atributos = new[] { new { Nombre = "Talla", Valor = talla } } }));
        var m = await VarianteAsync("M");
        var l = await VarianteAsync("L");

        var variante = await LeerAsync(c, $"/productos/{m}");
        (Texto(variante, "familia"), Texto(variante, "paisOrigen"), Texto(variante, "pesoNeto")).Should().Be(("Ropa", "PT", "0.200"));

        // La que está en otra familia se queda en la suya.
        await JsonAsync(await c.PutAsJsonAsync($"/productos/{l}", new { FamiliaId = saldo }));
        var infantil = Id(await CrearAsync(c, "/familias", new { Nombre = "Infantil" }));
        await JsonAsync(await c.PutAsJsonAsync($"/productos/{camiseta}", new { FamiliaId = infantil }));
        Texto(await LeerAsync(c, $"/productos/{m}"), "familia").Should().Be("Infantil");
        Texto(await LeerAsync(c, $"/productos/{l}"), "familia").Should().Be("Saldo");

        (await JsonAsync(await c.PostAsJsonAsync($"/familias/{ropa}/articulos", new { ProductoIds = new[] { camiseta } }))).GetProperty("articulos").GetInt32().Should().Be(2);
        Texto(await LeerAsync(c, $"/productos/{m}"), "familia").Should().Be("Ropa");
    }

    private static async Task CambiarAOtraEmpresaDelGrupoAsync(HttpClient c)
    {
        var grupo = (await c.GetFromJsonAsync<IdDto>("/grupos/actual"))!.Id;
        var b = Id(await CrearAsync(c, "/empresas", new { Nif = Ayudas.GenerarNif(), RazonSocial = "Empresa B SL", GrupoId = grupo }));
        var sel = (await (await AccionAsync(c, $"/empresas/{b}/seleccionar")).Content.ReadFromJsonAsync<SeleccionDto>())!;
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", sel.Token);
    }

    private static async Task<List<string?>> ReglasAsync(HttpClient c) =>
        (await LeerAsync(c, "/contabilidad/reglas")).EnumerateArray().Select(r => Texto(r, "familia")).Order(StringComparer.Ordinal).ToList();

    [Fact]
    public async Task Renombrar_la_familia_llega_a_sus_articulos_y_a_las_reglas_de_todas_las_empresas()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var tokenA = c.DefaultRequestHeaders.Authorization;
        var fruta = Id(await CrearAsync(c, "/familias", new { Nombre = "Fruta" }));
        var naranja = Id(await CrearAsync(c, "/productos", new { Nombre = "Naranja", PrecioUnitario = 1m, CodigoIva = "IVA4", FamiliaId = fruta }));
        await CrearAsync(c, "/contabilidad/reglas", new { Sentido = "Venta", Familia = "fruta", CuentaCodigo = "700" });
        await CambiarAOtraEmpresaDelGrupoAsync(c);
        await CrearAsync(c, "/contabilidad/reglas", new { Sentido = "Compra", Familia = "Fruta", CuentaCodigo = "600" });
        // Otra familia que se llama igual en otra rama: conserva su regla y la renombrada se lleva una copia.
        await JsonAsync(await c.PutAsJsonAsync($"/familias/{fruta}", new { Nombre = "Fruta fresca" }));
        Texto(await LeerAsync(c, $"/productos/{naranja}"), "familia").Should().Be("Fruta fresca");
        (await ReglasAsync(c)).Should().Equal("Fruta fresca");

        var exotica = Id(await CrearAsync(c, "/familias", new { Nombre = "Exótica" }));
        var otra = Id(await CrearAsync(c, "/familias", new { Nombre = "Fruta fresca", PadreId = exotica }));
        await JsonAsync(await c.PutAsJsonAsync($"/familias/{otra}", new { Nombre = "Tropical" }));
        (await ReglasAsync(c)).Should().Equal("Fruta fresca", "Tropical");

        c.DefaultRequestHeaders.Authorization = tokenA;
        (await ReglasAsync(c)).Should().Equal("Fruta fresca", "Tropical");
        // Con reglas en cualquier empresa no se elimina.
        await ErrorAsync(await c.DeleteAsync(new Uri($"/familias/{otra}", UriKind.Relative)), HttpStatusCode.Conflict, "familia.en_uso");
    }

    [Fact]
    public async Task De_baja_van_con_ella_sus_subfamilias_y_no_se_ofrece_a_los_articulos_nuevos()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var fruta = Id(await CrearAsync(c, "/familias", new { Nombre = "Fruta" }));
        var citricos = Id(await CrearAsync(c, "/familias", new { Nombre = "Cítricos", PadreId = fruta }));
        var naranja = Id(await CrearAsync(c, "/productos", new { Nombre = "Naranja", PrecioUnitario = 1m, CodigoIva = "IVA4", FamiliaId = citricos }));

        await JsonAsync(await AccionAsync(c, $"/familias/{fruta}/baja"));
        (await LeerAsync(c, $"/familias/{citricos}")).GetProperty("activo").GetBoolean().Should().BeFalse();
        // El artículo que la tiene se sigue pudiendo editar; uno nuevo no la acepta.
        await JsonAsync(await c.PutAsJsonAsync($"/productos/{naranja}", new { PrecioUnitario = 2m }));
        await ErrorAsync(await c.PostAsJsonAsync("/productos", new { Nombre = "Limón", PrecioUnitario = 1m, CodigoIva = "IVA4", FamiliaId = citricos }), HttpStatusCode.BadRequest, "producto.familia_no_valida");
        await ErrorAsync(await c.PostAsJsonAsync("/familias", new { Nombre = "Limones", PadreId = citricos }), HttpStatusCode.BadRequest, "familia.padre_de_baja");
        await ErrorAsync(await AccionAsync(c, $"/familias/{citricos}/reactivar"), HttpStatusCode.BadRequest, "familia.padre_de_baja");

        await JsonAsync(await AccionAsync(c, $"/familias/{fruta}/reactivar"));
        (await LeerAsync(c, $"/familias/{citricos}")).GetProperty("activo").GetBoolean().Should().BeFalse("solo se reactivó la de arriba");
        await JsonAsync(await AccionAsync(c, $"/familias/{fruta}/baja"));
        await JsonAsync(await AccionAsync(c, $"/familias/{fruta}/reactivar?subfamilias=true"));
        (await LeerAsync(c, $"/familias/{citricos}")).GetProperty("activo").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task No_se_elimina_con_subfamilias_articulos_o_comisiones_y_dice_por_que()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var fruta = Id(await CrearAsync(c, "/familias", new { Nombre = "Fruta" }));
        var citricos = Id(await CrearAsync(c, "/familias", new { Nombre = "Cítricos", PadreId = fruta }));
        var comercial = Id(await CrearAsync(c, "/comerciales", new { Nombre = "Marta Gil", ComisionPorcentaje = 5m }));
        await JsonAsync(await c.PutAsJsonAsync($"/comerciales/{comercial}", new { Comisiones = new[] { new { FamiliaId = citricos, Porcentaje = 8m } } }));

        async Task<string?> MotivoAsync(Guid id) =>
            Texto(await JsonAsync(await c.DeleteAsync(new Uri($"/familias/{id}", UriKind.Relative)), HttpStatusCode.Conflict), "title");
        (await MotivoAsync(fruta)).Should().Contain("subfamilias");
        (await MotivoAsync(citricos)).Should().Contain("comisiones de comerciales");
        await JsonAsync(await c.PutAsJsonAsync($"/comerciales/{comercial}", new { Comisiones = Array.Empty<object>() }));
        (await c.DeleteAsync(new Uri($"/familias/{citricos}", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Aplicar_a_sus_articulos_previsualiza_cambia_y_respeta_los_que_tienen_existencias()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var fruta = Id(await CrearAsync(c, "/familias", new { Nombre = "Fruta" }));
        var citricos = Id(await CrearAsync(c, "/familias", new { Nombre = "Cítricos", PadreId = fruta }));
        async Task<Guid> ArticuloAsync(string nombre, Guid familia, decimal stock = 0m) => Id(await CrearAsync(c, "/productos",
            new { Referencia = nombre, Nombre = nombre, PrecioUnitario = 1m, CodigoIva = "IVA21", Tipo = "Bien", FamiliaId = familia, ControlarStock = stock > 0m, StockInicial = stock }));
        var pera = await ArticuloAsync("PERA", fruta);
        var naranja = await ArticuloAsync("NARANJA", citricos, 5m);
        await JsonAsync(await c.PutAsJsonAsync($"/familias/{fruta}", new { CodigoIvaDefecto = "IVA4", ControlarStock = true, Seguimiento = "Lote" }));

        var peticion = new { Valores = new[] { "IvaVenta", "ControlStock", "Trazabilidad" } };
        var previo = await JsonAsync(await c.PostAsJsonAsync($"/familias/{fruta}/aplicar", peticion));
        (previo.GetProperty("previsualizado").GetBoolean(), previo.GetProperty("mirados").GetInt32(), previo.GetProperty("cambian").GetInt32(), previo.GetProperty("omiten").GetInt32())
            .Should().Be((true, 2, 2, 1));
        Texto(await LeerAsync(c, $"/productos/{pera}"), "codigoIva").Should().Be("IVA21", "previsualizar no cambia nada");

        await JsonAsync(await c.PostAsJsonAsync($"/familias/{fruta}/aplicar", new { peticion.Valores, Previsualizar = false }));
        var p = await LeerAsync(c, $"/productos/{pera}");
        (Texto(p, "codigoIva"), Texto(p, "controlarStock"), Texto(p, "seguimiento")).Should().Be(("IVA4", "True", "Lote"));
        var n = await LeerAsync(c, $"/productos/{naranja}");
        (Texto(n, "codigoIva"), Texto(n, "seguimiento")).Should().Be(("IVA4", "Ninguno"), "con 5 en existencias no puede pasar a llevar lote");

        await ErrorAsync(await c.PostAsJsonAsync($"/familias/{fruta}/aplicar", new { Valores = Array.Empty<string>() }), HttpStatusCode.BadRequest, "familia.sin_valores");
    }

    [Fact]
    public async Task Pasar_articulos_de_una_familia_a_otra_y_buscar_por_rama()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var fruta = Id(await CrearAsync(c, "/familias", new { Nombre = "Fruta" }));
        var citricos = Id(await CrearAsync(c, "/familias", new { Nombre = "Cítricos", PadreId = fruta }));
        var verdura = Id(await CrearAsync(c, "/familias", new { Nombre = "Verdura" }));
        foreach (var (nombre, familia) in new (string, Guid?)[] { ("Pera", fruta), ("Naranja", citricos), ("Limón", citricos), ("Bolsa", null) })
        {
            await CrearAsync(c, "/productos", new { Nombre = nombre, PrecioUnitario = 1m, CodigoIva = "IVA4", FamiliaId = familia });
        }

        async Task<List<string?>> BuscarAsync(string filtro) =>
            (await LeerAsync(c, $"/productos/buscar?{filtro}")).GetProperty("elementos").EnumerateArray().Select(x => Texto(x, "nombre")).Order(StringComparer.Ordinal).ToList();
        (await BuscarAsync($"familiaId={fruta}")).Should().Equal("Limón", "Naranja", "Pera");
        (await BuscarAsync($"familiaId={fruta}&soloEsaFamilia=true")).Should().Equal("Pera");
        (await BuscarAsync("sinFamilia=true")).Should().Equal("Bolsa");

        (await JsonAsync(await c.PostAsJsonAsync($"/familias/{verdura}/articulos", new { DeFamiliaId = fruta, IncluirSubfamilias = true }))).GetProperty("articulos").GetInt32().Should().Be(3);
        var familias = (await LeerAsync(c, "/familias")).EnumerateArray().ToDictionary(f => Texto(f, "nombre")!, f => f.GetProperty("articulos").GetInt32());
        familias.Should().BeEquivalentTo(new Dictionary<string, int> { ["Fruta"] = 0, ["Cítricos"] = 0, ["Verdura"] = 3 });
        await ErrorAsync(await c.PostAsJsonAsync($"/familias/{verdura}/articulos", new { }), HttpStatusCode.BadRequest, "familia.sin_articulos");
        await JsonAsync(await AccionAsync(c, $"/familias/{fruta}/baja"));
        await ErrorAsync(await c.PostAsJsonAsync($"/familias/{fruta}/articulos", new { DeFamiliaId = verdura }), HttpStatusCode.BadRequest, "familia.de_baja");
    }

    [Fact]
    public async Task La_importacion_entiende_la_familia_y_rechaza_la_que_no_existe()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var fruta = Id(await CrearAsync(c, "/familias", new { Nombre = "Fruta", Codigo = "FRU", CodigoIvaDefecto = "IVA4", Unidad = "kg", PrefijoArticulos = "FR", ControlarStock = true, Seguimiento = "Lote" }));
        var montaje = Id(await CrearAsync(c, "/familias", new { Nombre = "Montaje", Clase = "Servicio" }));

        const string Csv = "nombre;precio;familia\nPera;1;FRU\nManzana;1;fruta\nInstalar;30;Montaje\nKiwi;1;Frutta\nBolsa;1;\n";
        var r = await JsonAsync(await c.PostAsJsonAsync("/productos/importar", new { Contenido = Csv, Previsualizar = false }));
        r.GetProperty("errores").EnumerateArray().Select(e => e.ToString()).Should().ContainSingle().Which.Should().Contain("Frutta");

        var articulos = (await LeerAsync(c, "/productos/buscar?tamano=50")).GetProperty("elementos").EnumerateArray().ToDictionary(x => Texto(x, "nombre")!);
        articulos.Keys.Should().BeEquivalentTo("Pera", "Manzana", "Instalar", "Bolsa");
        var pera = await LeerAsync(c, $"/productos/{Id(articulos["Pera"])}");
        new[] { "familiaId", "referencia", "codigoIva", "unidad", "controlarStock", "seguimiento", "tipo" }.Select(x => Texto(pera, x))
            .Should().Equal(fruta.ToString(), "FR0001", "IVA4", "kg", "True", "Lote", "Bien");
        var instalar = await LeerAsync(c, $"/productos/{Id(articulos["Instalar"])}");
        (Texto(instalar, "familiaId"), Texto(instalar, "tipo"), Texto(instalar, "clase")).Should().Be((montaje.ToString(), "Servicio", "Servicio"));
        Texto(await LeerAsync(c, $"/productos/{Id(articulos["Bolsa"])}"), "tipo").Should().Be("Bien");
    }

    [Fact]
    public async Task La_unidad_de_una_familia_no_se_da_de_baja_y_cambia_al_unificarla()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var saco = Id(await CrearAsync(c, "/unidades-medida", new { Codigo = "sacón", Nombre = "Sacón", Magnitud = "Envase" }));
        var sacas = Id(await CrearAsync(c, "/unidades-medida", new { Codigo = "sacaza", Nombre = "Sacaza", Magnitud = "Envase" }));
        var abonos = Id(await CrearAsync(c, "/familias", new { Nombre = "Abonos", Unidad = "SACÓN" }));

        await ErrorAsync(await AccionAsync(c, $"/unidades-medida/{saco}/baja"), HttpStatusCode.Conflict, "unidad.de_familias");
        await ErrorAsync(await c.DeleteAsync(new Uri($"/unidades-medida/{saco}", UriKind.Relative)), HttpStatusCode.Conflict, "unidad.en_uso");
        (await LeerAsync(c, $"/unidades-medida/{saco}/uso")).GetProperty("familias").EnumerateArray().Select(f => f.GetString()).Should().Equal("Abonos");

        var r = await AccionAsync(c, $"/unidades-medida/{saco}/unificar/{sacas}");
        r.IsSuccessStatusCode.Should().BeTrue(await r.Content.ReadAsStringAsync());
        Texto(await LeerAsync(c, $"/familias/{abonos}"), "unidad").Should().Be("sacaza");
    }
}
