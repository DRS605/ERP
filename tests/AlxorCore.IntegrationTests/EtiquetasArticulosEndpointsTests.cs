using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using UglyToad.PdfPig;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Pruebas de integración de las etiquetas de artículos con su código de barras, del informe de códigos de barras, del catálogo con fotos
/// y de los artículos de varias actividades.
/// </summary>
public sealed class EtiquetasArticulosEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private const string Ean = "8410000000016";
    private const string Dun = "18410000000013";

    // Un punto rojo en PNG.
    private const string Punto = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8DwHwAFBQIAX8jx0gAAAABJRU5ErkJggg==";

    private readonly FabricaApiPruebas _fabrica;

    public EtiquetasArticulosEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);

    private sealed record UnidadResp(string Unidad, decimal Factor, string? CodigoBarras);

    private sealed record ArticuloResp(Guid Id, string? Codigo, string Nombre, decimal Stock, string Seguimiento, List<UnidadResp> Unidades);

    private sealed record MuestraResp(int Etiquetas, int Hojas, List<string> Avisos, string? Muestra);

    private sealed record CodigoResp(Guid ProductoId, string? Referencia, string Articulo, string Unidad, decimal Factor, string? Codigo, string? Tipo, bool Principal, bool Revisar);

    private sealed record ResumenResp(int Articulos, int Codigos, int SinCodigo, int Cajas, int CajasSinCodigo, int Propios, int Revisar);

    private sealed record CodigosResp(string Situacion, List<CodigoResp> Codigos, ResumenResp Resumen);

    private sealed record ProductoResp(Guid Id, string Nombre, Guid? ActividadNegocioId, List<Guid> OtrasActividades);

    private static async Task<T> LeerAsync<T>(HttpResponseMessage r)
    {
        r.IsSuccessStatusCode.Should().BeTrue(await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task<Guid> CrearAsync(HttpClient c, string ruta, object datos) => (await LeerAsync<IdResp>(await c.PostAsJsonAsync(ruta, datos))).Id;

    private static async Task ErrorAsync(HttpResponseMessage r, string codigo) => (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("codigo").GetString().Should().Be(codigo);

    /// <summary>Un artículo que cuesta 10 € más IVA y se vende suelto y en cajas de 12, cada una con su código.</summary>
    private static Task<Guid> ZumoAsync(HttpClient c) => CrearAsync(c, "/productos", new
    {
        Referencia = "ZUMO", Nombre = "Zumo de naranja", PrecioUnitario = 10m, CodigoIva = "IVA21", Tipo = "Bien", Clase = "Mercaderia", Unidad = "ud", ControlarStock = true, StockInicial = 30m, PesoNeto = 2m,
        Unidades = new[] { new { Unidad = "Caja", Cantidad = 12m }, new { Unidad = "Palé", Cantidad = 480m } },
        CodigosBarras = new object[] { new { Codigo = Ean, Principal = true }, new { Codigo = Dun, Unidad = "Caja" } },
    });

    private static Task<Guid> SinCodigoAsync(HttpClient c, string codigo = "SUELTO", string nombre = "Tornillo suelto", decimal precio = 1m) =>
        CrearAsync(c, "/productos", new { Referencia = codigo, Nombre = nombre, PrecioUnitario = precio, CodigoIva = "IVA21", Tipo = "Bien", Clase = "Mercaderia", Unidad = "ud" });

    private static async Task<MuestraResp> MuestraAsync(HttpClient c, object[] lineas, object? opciones = null) =>
        await LeerAsync<MuestraResp>(await c.PostAsJsonAsync("/productos/etiquetas/muestra", new { Lineas = lineas, Opciones = opciones }));

    private static async Task<(string Texto, int Paginas, double Ancho)> PdfAsync(HttpResponseMessage r)
    {
        r.IsSuccessStatusCode.Should().BeTrue(await r.Content.ReadAsStringAsync());
        r.Content.Headers.ContentType!.MediaType.Should().Be("application/pdf");
        using var pdf = PdfDocument.Open(await r.Content.ReadAsByteArrayAsync());
        return (string.Join(' ', pdf.GetPages().SelectMany(p => p.GetWords()).Select(w => w.Text)), pdf.NumberOfPages, pdf.GetPage(1).Width);
    }

    private static async Task<(string Texto, int Paginas, double Ancho)> ImprimirAsync(HttpClient c, object[] lineas, object? opciones = null) =>
        await PdfAsync(await c.PostAsJsonAsync("/productos/etiquetas/pdf", new { Lineas = lineas, Opciones = opciones }));

    private async Task<HttpClient> LectorAsync(HttpClient c, Guid empresa)
    {
        var email = Ayudas.EmailUnico();
        var invitado = await LeerAsync<JsonElement>(await c.PostAsJsonAsync("/usuarios/invitar", new { Email = email, Nombre = "Lee", Rol = "solo_lectura" }));
        var lector = _fabrica.CreateClient();
        await lector.PostAsJsonAsync("/auth/restablecer", new { Token = invitado.GetProperty("enlaceContrasena").GetString(), NuevaContrasena = "contrasena123" });
        async Task ConTokenAsync(HttpResponseMessage r) => lector.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await LeerAsync<JsonElement>(r)).GetProperty("token").GetString());
        await ConTokenAsync(await lector.PostAsJsonAsync("/auth/login", new { Email = email, Contrasena = "contrasena123" }));
        await ConTokenAsync(await lector.PostAsync(new Uri($"/empresas/{empresa}/seleccionar", UriKind.Relative), null));
        return lector;
    }

    [Fact]
    public async Task De_un_articulo_se_etiqueta_la_unidad_o_la_caja_cada_una_con_su_codigo_y_su_precio()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var zumo = await ZumoAsync(c);

        var articulo = (await LeerAsync<List<ArticuloResp>>(await c.PostAsJsonAsync("/productos/etiquetas/articulos", new { Seleccion = new { Ids = new[] { zumo } } }))).Single();
        (articulo.Codigo, articulo.Stock, articulo.Seguimiento).Should().Be(("ZUMO", 30m, "Ninguno"));
        articulo.Unidades.Should().Equal(new UnidadResp("ud", 1m, Ean), new UnidadResp("caja", 12m, Dun), new UnidadResp("palé", 480m, null));

        var (texto, paginas, _) = await ImprimirAsync(c, [new { ProductoId = zumo, Copias = 3 }, new { ProductoId = zumo, Unidad = "caja" }], new { Formato = "70x37", PrecioPorKilo = true });
        paginas.Should().Be(1);
        texto.Should().Contain("Zumo de naranja").And.Contain("ZUMO").And.Contain("12,10 €", "el precio, con IVA").And.Contain("145,20 €", "la caja, doce veces más").And.Contain("6,05 €/kg").And.Contain("Caja de 12");
        // El palé no tiene código: el del artículo se leería como una unidad.
        var pale = await MuestraAsync(c, [new { ProductoId = zumo, Unidad = "Palé" }]);
        pale.Avisos.Should().Equal("Sin código de barras: se imprime sin él: Zumo de naranja (palé).");
        Convert.FromBase64String(pale.Muestra!).Take(4).Should().Equal(0x89, 0x50, 0x4E, 0x47);

        var sinIva = await ImprimirAsync(c, [new { ProductoId = zumo }], new { Formato = "rollo-60x35", Precio = "SinIva" });
        sinIva.Texto.Should().Contain("10,00 €").And.Contain("sin IVA");
        sinIva.Ancho.Should().BeApproximately(60 / 25.4 * 72, 1, "cada etiqueta de un rollo es una página de su medida");
    }

    [Fact]
    public async Task El_lote_y_la_caducidad_van_en_las_barras_si_caben()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var zumo = await ZumoAsync(c);
        object[] lineas = [new { ProductoId = zumo, Lote = "L25-0123", Caducidad = "2027-03-31" }];

        (await MuestraAsync(c, lineas, new { Formato = "rollo-100x50" })).Avisos.Should().BeEmpty();
        (await ImprimirAsync(c, lineas, new { Formato = "rollo-100x50" })).Texto.Should().Contain("(01)08410000000016(17)270331(10)L25-0123").And.Contain("Lote L25-0123").And.Contain("Cad. 31/03/2027");

        (await MuestraAsync(c, lineas, new { Formato = "52x29" })).Avisos.Single().Should().StartWith("El lote y la caducidad se imprimen, pero no caben en las barras: se requieren etiquetas de ");
        (await ImprimirAsync(c, lineas, new { Formato = "52x29" })).Texto.Should().NotContain("(10)").And.Contain("L25-0123");
    }

    [Fact]
    public async Task Sin_codigo_de_barras_vale_el_del_articulo_y_se_avisa_de_lo_que_falta()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var tornillo = await SinCodigoAsync(c);
        var gratis = await SinCodigoAsync(c, "REGALO", "Regalo", 0m);

        var muestra = await MuestraAsync(c, [new { ProductoId = tornillo, Copias = 30 }, new { ProductoId = gratis }], new { Formato = "70x37", Posicion = 20 });
        (muestra.Etiquetas, muestra.Hojas).Should().Be((31, 3), "la primera hoja se empieza por la etiqueta 20");
        muestra.Avisos.Should().BeEquivalentTo("Sin código de barras: se imprime su código de artículo en barras: Tornillo suelto, Regalo.", "Sin precio de venta: se imprime sin precio: Regalo.");
        (await MuestraAsync(c, [new { ProductoId = tornillo }], new { CodigoSiFalta = false })).Avisos.Should().Equal("Sin código de barras: se imprime sin él: Tornillo suelto.");
    }

    [Fact]
    public async Task Lo_que_no_se_puede_imprimir_se_explica()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var tornillo = await SinCodigoAsync(c);
        async Task FallaAsync(string codigo, object[] lineas, object? opciones = null) => await ErrorAsync(await c.PostAsJsonAsync("/productos/etiquetas/pdf", new { Lineas = lineas, Opciones = opciones }), codigo);

        await FallaAsync("etiquetas.sin_articulos", []);
        await FallaAsync("etiquetas.sin_articulos", [new { ProductoId = tornillo, Copias = 0 }]);
        await FallaAsync("etiquetas.demasiadas", [new { ProductoId = tornillo, Copias = 5001 }]);
        await FallaAsync("etiquetas.formato_invalido", [new { ProductoId = tornillo }], new { Formato = "rollo-5x5" });
        await FallaAsync("etiquetas.vacia", [new { ProductoId = tornillo }], new { Nombre = false, Codigo = false, CodigoBarras = false, Precio = "Ninguno" });
        await FallaAsync("etiquetas.unidad_desconocida", [new { ProductoId = tornillo, Unidad = "Caja" }]);
        await FallaAsync("producto.no_encontrado", [new { ProductoId = Guid.NewGuid() }]);

        // El catálogo es del grupo: otra cuenta no puede etiquetar sus artículos.
        var (ajeno, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await ErrorAsync(await ajeno.PostAsJsonAsync("/productos/etiquetas/pdf", new { Lineas = new[] { new { ProductoId = tornillo } } }), "producto.no_encontrado");
    }

    [Fact]
    public async Task De_un_articulo_con_variantes_se_etiquetan_sus_variantes()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var camiseta = await SinCodigoAsync(c, "CAM", "Camiseta", 20m);
        foreach (var talla in new[] { "S", "M" })
        {
            await LeerAsync<JsonElement>(await c.PostAsJsonAsync($"/productos/{camiseta}/variantes", new { Atributos = new[] { new { Nombre = "Talla", Valor = talla } } }));
        }

        var suyas = await LeerAsync<List<ArticuloResp>>(await c.PostAsJsonAsync("/productos/etiquetas/articulos", new { Seleccion = new { Ids = new[] { camiseta } } }));
        suyas.Should().HaveCount(2).And.NotContain(a => a.Id == camiseta);
        suyas.Select(a => a.Nombre).Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public async Task El_informe_de_codigos_de_barras_dice_los_que_hay_los_que_faltan_y_los_que_estan_mal()
    {
        var (c, empresa) = await Ayudas.ConEmpresaAsync(_fabrica);
        var zumo = await ZumoAsync(c);
        await SinCodigoAsync(c);
        // Tiene trece cifras, pero la última no es la que le toca.
        await CrearAsync(c, "/productos", new { Referencia = "MAL", Nombre = "Lata", PrecioUnitario = 1m, CodigoIva = "IVA21", Tipo = "Bien", Clase = "Mercaderia", Unidad = "ud", CodigosBarras = new[] { new { Codigo = "8410000000017", Tipo = "Interno" } } });
        await CrearAsync(c, "/productos", new { Referencia = "HORA", Nombre = "Hora de taller", PrecioUnitario = 30m, CodigoIva = "IVA21", Tipo = "Servicio", Clase = "Servicio", Unidad = "h" });

        var todos = (await c.GetFromJsonAsync<CodigosResp>("/informes/codigos-barras"))!;
        todos.Resumen.Should().Be(new ResumenResp(3, 3, 1, 1, 1, 1, 1), "a un servicio no le hace falta código");
        todos.Codigos.Select(x => (x.Referencia, x.Unidad, x.Codigo)).Should().Equal(("MAL", "ud", "8410000000017"), ("SUELTO", "ud", null), ("ZUMO", "ud", Ean), ("ZUMO", "caja", Dun));
        async Task<List<CodigoResp>> DeAsync(string filtro) => (await c.GetFromJsonAsync<CodigosResp>($"/informes/codigos-barras?{filtro}"))!.Codigos;
        (await DeAsync("situacion=SinCodigo")).Single().Referencia.Should().Be("SUELTO");
        (await DeAsync("situacion=CajasSinCodigo")).Single().Should().Match<CodigoResp>(x => x.ProductoId == zumo && x.Unidad == "palé" && x.Factor == 480m && x.Codigo == null);
        (await DeAsync("situacion=Revisar")).Single().Should().Match<CodigoResp>(x => x.Referencia == "MAL" && x.Revisar);
        (await DeAsync("texto=1 8410000 00001 3")).Should().OnlyContain(x => x.ProductoId == zumo, "se busca también por el código, escrito como sea");

        (await PdfAsync(await c.GetAsync(new Uri("/informes/codigos-barras/pdf", UriKind.Relative)))).Texto.Should().Contain("Zumo de naranja").And.Contain(Dun);
        var csv = Encoding.UTF8.GetString(await (await c.GetAsync(new Uri("/informes/codigos-barras/csv", UriKind.Relative))).Content.ReadAsByteArrayAsync());
        csv.Should().Contain(Ean).And.Contain("Tornillo suelto");

        var lector = await LectorAsync(c, empresa);
        (await lector.GetAsync(new Uri("/informes/codigos-barras", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.OK);
        // Imprimir etiquetas no cambia nada: le basta con poder ver los artículos.
        (await ImprimirAsync(lector, [new { ProductoId = zumo }])).Texto.Should().Contain("Zumo de naranja");
    }

    [Fact]
    public async Task El_catalogo_lleva_los_articulos_de_la_lista_con_su_foto_y_su_precio()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var zumo = await ZumoAsync(c);
        await SinCodigoAsync(c);
        await LeerAsync<JsonElement>(await c.PutAsJsonAsync($"/productos/{zumo}/imagen", new { Base64 = Punto }));
        async Task<(string Texto, int Paginas, double Ancho)> CatalogoAsync(string opciones) => await PdfAsync(await c.GetAsync(new Uri($"/informes/precios-venta/catalogo?{opciones}", UriKind.Relative)));

        foreach (var formato in new[] { "DosColumnas", "TresColumnas", "Lista" })
        {
            (await CatalogoAsync($"formato={formato}&conIva=true&codigoBarras=true")).Texto.Should().Contain("Zumo de naranja").And.Contain("12,10 €").And.Contain("Tornillo suelto").And.Contain("Caja de 12");
        }

        var portada = await CatalogoAsync("titulo=Novedades&portada=true&soloConFoto=true&precios=false");
        portada.Paginas.Should().Be(2);
        portada.Texto.Should().Contain("Novedades").And.Contain("Zumo de naranja").And.NotContain("Tornillo suelto").And.NotContain("€");
        await ErrorAsync(await c.GetAsync(new Uri("/informes/precios-venta/catalogo?texto=nadaseparece", UriKind.Relative)), "catalogo.vacio");
        (await c.PostAsJsonAsync("/informes/precios-venta/catalogo/correo?soloConFoto=true", new { Email = "cliente@ejemplo.es", Asunto = "Catálogo", Cuerpo = "Va adjunto." })).StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Un_articulo_de_varias_actividades_lo_ve_quien_tiene_alguna_de_ellas()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var actividades = new List<Guid>();
        foreach (var nombre in new[] { "Hostelería", "Tienda", "Taller", "Obra" })
        {
            actividades.Add(await CrearAsync(c, "/actividades", new { Nombre = nombre }));
        }

        var (hosteleria, tienda, taller, obra) = (actividades[0], actividades[1], actividades[2], actividades[3]);
        var alta = await LeerAsync<ProductoResp>(await c.PostAsJsonAsync("/productos", new
        {
            Referencia = "VASO", Nombre = "Vaso", PrecioUnitario = 1m, CodigoIva = "IVA21", ActividadNegocioId = hosteleria, OtrasActividades = new[] { tienda, hosteleria, tienda, taller },
        }));
        (alta.ActividadNegocioId, alta.OtrasActividades.Count).Should().Be((hosteleria, 2), "ni se repite ninguna ni la suya va entre las otras");
        alta.OtrasActividades.Should().Equal(tienda, taller);
        // Sin la suya, la primera de las otras pasa a serlo: sin ninguna lo vería todo el mundo.
        var sinSuya = await LeerAsync<ProductoResp>(await c.PostAsJsonAsync("/productos", new { Referencia = "PLATO", Nombre = "Plato", PrecioUnitario = 1m, CodigoIva = "IVA21", OtrasActividades = new[] { obra } }));
        (sinSuya.ActividadNegocioId, sinSuya.OtrasActividades.Count).Should().Be((obra, 0));
        // Quien no dice nada de ellas al cambiar la ficha las deja como están.
        (await LeerAsync<ProductoResp>(await c.PutAsJsonAsync($"/productos/{alta.Id}", new { Nombre = "Vaso alto" }))).OtrasActividades.Should().Equal(tienda, taller);

        async Task<List<string>> BuscarAsync(string filtro) =>
            (await c.GetFromJsonAsync<JsonElement>($"/productos/buscar?{filtro}")).GetProperty("elementos").EnumerateArray().Select(a => a.GetProperty("referencia").GetString()!).ToList();
        (await BuscarAsync($"actividadId={taller}")).Should().Equal("VASO");

        // En un fichero, separadas por punto y coma.
        var importado = await LeerAsync<JsonElement>(await c.PostAsJsonAsync("/productos/importar", new { Contenido = "codigo;otras actividades\nVASO;\"Obra; Tienda\"\nPLATO;Fábrica\n", SiYaExiste = "Actualizar", Previsualizar = false }));
        importado.GetProperty("filas").EnumerateArray().Select(f => f.GetProperty("error").GetString()).OfType<string>().Should().Equal("Otras actividades: No existe la actividad «Fábrica».");
        (await LeerAsync<ProductoResp>(await c.GetAsync(new Uri($"/productos/{alta.Id}", UriKind.Relative)))).OtrasActividades.Should().Equal(obra, tienda);

        var yo = (await LeerAsync<IdResp>(await c.GetAsync(new Uri("/auth/perfil", UriKind.Relative)))).Id;
        async Task SoloVeAsync(params Guid[] cuales) => (await c.PutAsJsonAsync($"/actividades/visibilidad/{yo}", new { Area = "Articulos", Actividades = cuales })).StatusCode.Should().Be(HttpStatusCode.NoContent);
        await SoloVeAsync(tienda);
        (await BuscarAsync("")).Should().Equal(new[] { "VASO" }, "es también de Tienda");
        await SoloVeAsync(taller);
        (await BuscarAsync("")).Should().BeEmpty("ya no es de Taller, y el plato es de Obra");
        await SoloVeAsync(obra);
        (await BuscarAsync("")).Should().BeEquivalentTo("VASO", "PLATO");
    }
}
