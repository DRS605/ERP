using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Códigos de mercancía (A7c2): maestro del grupo con la unidad suplementaria de cada código, que se llena solo con los que se escriben
/// en artículos y familias, se pone al día con la nomenclatura del año y dice qué le falta a cada artículo para poder declararlo.
/// </summary>
public sealed class MercanciasEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public MercanciasEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record TokenResp(string Token);

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage r, HttpStatusCode esperado = HttpStatusCode.OK)
    {
        var texto = await r.Content.ReadAsStringAsync();
        r.StatusCode.Should().Be(esperado, texto);
        using var json = JsonDocument.Parse(texto);
        return json.RootElement.Clone();
    }

    private static async Task<string> CodigoErrorAsync(HttpResponseMessage r)
    {
        using var json = JsonDocument.Parse(await r.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("codigo").GetString()!;
    }

    private static async Task<JsonElement> CrearAsync(HttpClient c, string ruta, object cuerpo) => await JsonAsync(await c.PostAsJsonAsync(ruta, cuerpo), HttpStatusCode.Created);

    private static async Task<JsonElement> LeerAsync(HttpClient c, string ruta) => await JsonAsync(await c.GetAsync(ruta));

    private static async Task<JsonElement> CambiarAsync(HttpClient c, string ruta, object cuerpo) => await JsonAsync(await c.PutAsJsonAsync(ruta, cuerpo));

    private static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();

    private static string? Texto(JsonElement e, string campo) => e.GetProperty(campo).GetString();

    private static Task<JsonElement> ArticuloAsync(HttpClient c, string codigo, string? mercancia = null, string? unidad = null, decimal? pesoNeto = null, string? pais = null, decimal? factor = null, Guid? familiaId = null) =>
        CrearAsync(c, "/productos", new { Nombre = $"Artículo {codigo}", Referencia = codigo, Tipo = "Bien", PrecioUnitario = 10m, PrecioCompra = 6m, CodigoIva = "IVA21", Unidad = unidad, CodigoIntrastat = mercancia, PesoNeto = pesoNeto, PaisOrigen = pais, FactorSuplementario = factor, FamiliaId = familiaId });

    private static async Task<JsonElement> CodigoAsync(HttpClient c, string codigo) =>
        (await LeerAsync(c, $"/codigos-mercancia?texto={codigo}")).GetProperty("codigos").EnumerateArray().Single(x => Texto(x, "codigo") == codigo);

    private static List<string?> Textos(JsonElement e, string campo) => e.GetProperty(campo).EnumerateArray().Select(x => x.GetString()).ToList();

    private static decimal? Factor(JsonElement articulo) => articulo.GetProperty("factorSuplementario") is { ValueKind: JsonValueKind.Number } n ? n.GetDecimal() : null;

    private static async Task<JsonElement> ImportarAsync(HttpClient c, string contenido, int? anio = null, bool anadirNuevos = true, bool previsualizar = false) =>
        await JsonAsync(await c.PostAsJsonAsync("/codigos-mercancia/importar", new { ContenidoBase64 = contenido, Anio = anio, AnadirNuevos = anadirNuevos, Previsualizar = previsualizar }));

    private static string Csv(string texto) => Convert.ToBase64String(Encoding.UTF8.GetBytes(texto));

    // Como el de la Agencia Tributaria: clave, ancho, código, nivel, padre, unidad y descripción con guiones.
    private static readonly string[][] Nomenclatura =
    [
        ["CNKEY", "", "CN_CODE", "LEVEL", "PARENT", "SU", "NAME_ES"],
        ["220021000090", "2", "22", "2", "", "", "CAPÍTULO 22 - BEBIDAS, LÍQUIDOS ALCOHÓLICOS Y VINAGRE"],
        ["220400000080", "4", "2204", "3", "", "", "Vino de uvas frescas"],
        ["220410000080", "7", "2204 10", "4", "", "", "- Vino espumoso"],
        ["220410110080", "10", "2204 10 11", "5", "", "l", "-- Champán"],
        ["220410150080", "10", "2204 10 15", "5", "", "l", "-- Cava"],
        ["220421000010", "0", "", "4", "", "", "- Los demás vinos:"],
        ["220421380080", "10", "2204 21 38", "5", "", "l", "-- Vino blanco"],
        ["220900000080", "4", "2209", "3", "", "", "Vinagre y sucedáneos del vinagre"],
        ["220900110080", "10", "2209 00 11", "4", "", "l", "- Vinagre de vino"],
        ["230021000090", "2", "23", "2", "", "", "CAPÍTULO 23 - RESIDUOS"],
        ["230700000080", "4", "2307", "3", "", "", "Lías o heces de vino"],
        ["230700110080", "10", "2307 00 11", "4", "", "-", "- Lías de vino"],
    ];

    [Fact]
    public async Task El_codigo_escrito_en_un_articulo_entra_en_el_maestro_sin_espacios_y_no_se_duplica()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        Texto(await ArticuloAsync(c, "V1", "2204 21 38"), "codigoIntrastat").Should().Be("22042138");
        await ArticuloAsync(c, "V2", "2204.21.38");

        var lista = await LeerAsync(c, "/codigos-mercancia");
        lista.GetProperty("enMaestro").GetInt32().Should().Be(1);
        var codigo = lista.GetProperty("codigos").EnumerateArray().Single();
        Texto(codigo, "codigo").Should().Be("22042138");
        codigo.GetProperty("articulos").GetInt32().Should().Be(2);

        // Un TARIC es ese código con dos cifras más: empieza con su descripción y su unidad.
        await CambiarAsync(c, $"/codigos-mercancia/{Id(codigo)}", new { Descripcion = "Vino blanco", UnidadSuplementaria = "L" });
        await ArticuloAsync(c, "V3", "2204213890");
        var taric = await CodigoAsync(c, "2204213890");
        (Texto(taric, "descripcion"), Texto(taric, "unidadSuplementaria"), Texto(taric, "nombreUnidad")).Should().Be(("Vino blanco", "l", "Litro"));

        (await CodigoErrorAsync(await c.PostAsJsonAsync("/productos", new { Nombre = "Malo", Tipo = "Bien", PrecioUnitario = 1m, CodigoIva = "IVA21", CodigoIntrastat = "2204" }))).Should().Be("mercancia.codigo_no_valido");
        (await LeerAsync(c, "/codigos-mercancia")).GetProperty("enMaestro").GetInt32().Should().Be(2);
    }

    [Fact]
    public async Task Dice_que_le_falta_a_cada_articulo_para_declararlo_y_calcula_lo_que_puede()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await CrearAsync(c, "/codigos-mercancia", new { Codigo = "22042138", UnidadSuplementaria = "l" });
        await CrearAsync(c, "/codigos-mercancia", new { Codigo = "08051022" });
        await ArticuloAsync(c, "BOT", "22042138", "ud", 1.2m, "ES");
        await ArticuloAsync(c, "BOT75", "22042138", "ud", 1.2m, "ES", 0.75m);
        await ArticuloAsync(c, "GRANEL", "22042138", "l", 0.99m, "ES");
        await ArticuloAsync(c, "NARANJA", "08051022", "kg", pais: "ES");
        await ArticuloAsync(c, "NADA");
        await CrearAsync(c, "/productos", new { Nombre = "Consultoría", Referencia = "SERV", Tipo = "Servicio", PrecioUnitario = 50m, CodigoIva = "IVA21" });

        var incompletos = await LeerAsync(c, "/codigos-mercancia/incompletos");
        incompletos.GetProperty("total").GetInt32().Should().Be(2, "el granel ya se cuenta en litros, las naranjas en kilos y un servicio no se declara");
        var articulos = incompletos.GetProperty("articulos").EnumerateArray().ToDictionary(a => Texto(a, "codigo")!);
        Textos(articulos["BOT"], "faltan").Should().Equal("unidades suplementarias (l)");
        Textos(articulos["NADA"], "faltan").Should().Equal("código de mercancía", "peso neto", "país de origen");

        var uso = await LeerAsync(c, $"/codigos-mercancia/{Id(await CodigoAsync(c, "22042138"))}/uso");
        var suyos = uso.GetProperty("articulos").GetProperty("articulos").EnumerateArray().ToDictionary(a => Texto(a, "codigo")!);
        suyos["BOT75"].GetProperty("factor").GetDecimal().Should().Be(0.75m);
        suyos["BOT75"].GetProperty("factorCalculado").GetBoolean().Should().BeFalse();
        suyos["GRANEL"].GetProperty("factor").GetDecimal().Should().Be(1m);
        suyos["GRANEL"].GetProperty("factorCalculado").GetBoolean().Should().BeTrue();

        var ficha = await LeerAsync(c, "/codigos-mercancia/comprobar?codigo=2204%2021%2038&unidad=l");
        ficha.GetProperty("enMaestro").GetBoolean().Should().BeTrue();
        ficha.GetProperty("factorCalculado").GetDecimal().Should().Be(1m);
        (await LeerAsync(c, "/codigos-mercancia/comprobar?codigo=2204")).GetProperty("valido").GetBoolean().Should().BeFalse();
        (await LeerAsync(c, "/codigos-mercancia/unidades")).GetArrayLength().Should().Be(28);
    }

    [Fact]
    public async Task Cambiar_las_cifras_o_la_unidad_llega_a_los_articulos_y_las_familias()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var familia = Id(await CrearAsync(c, "/familias", new { Nombre = "Vinos", CodigoIntrastat = "2204 21 38" }));
        var articulo = Id(await ArticuloAsync(c, "V1", factor: 0.75m, familiaId: familia));
        var codigo = Id(await CodigoAsync(c, "22042138"));

        var cambiado = await CambiarAsync(c, $"/codigos-mercancia/{codigo}", new { Codigo = "22042139" });
        (cambiado.GetProperty("articulos").GetInt32(), cambiado.GetProperty("familias").GetInt32()).Should().Be((1, 1));
        var despues = await LeerAsync(c, $"/productos/{articulo}");
        (Texto(despues, "codigoIntrastat"), Factor(despues)).Should().Be(("22042139", 0.75m), "la unidad es la misma");
        Texto((await LeerAsync(c, "/familias")).EnumerateArray().Single(), "codigoIntrastat").Should().Be("22042139");

        // Lo escrito eran litros: si se cuenta en piezas, ya no vale.
        await CambiarAsync(c, $"/codigos-mercancia/{codigo}", new { UnidadSuplementaria = "p/st" });
        Factor(await LeerAsync(c, $"/productos/{articulo}")).Should().BeNull();

        await CrearAsync(c, "/codigos-mercancia", new { Codigo = "33049900" });
        (await CodigoErrorAsync(await c.PutAsJsonAsync($"/codigos-mercancia/{codigo}", new { Codigo = "3304 99 00" }))).Should().Be("mercancia.duplicada");
        (await c.PostAsJsonAsync("/codigos-mercancia", new { Codigo = "33049900" })).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await CodigoErrorAsync(await c.DeleteAsync($"/codigos-mercancia/{codigo}"))).Should().Be("mercancia.en_uso");
        (await c.DeleteAsync($"/codigos-mercancia/{Id(await CodigoAsync(c, "33049900"))}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Cambiar_de_codigo_en_la_ficha_quita_las_unidades_de_la_anterior_salvo_que_se_escriban()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await CrearAsync(c, "/codigos-mercancia", new { Codigo = "22042138", UnidadSuplementaria = "l" });
        await CrearAsync(c, "/codigos-mercancia", new { Codigo = "22041011", UnidadSuplementaria = "l" });
        await CrearAsync(c, "/codigos-mercancia", new { Codigo = "70109045", UnidadSuplementaria = "p/st" });
        var articulo = Id(await ArticuloAsync(c, "V1", "22042138", factor: 0.75m));

        Factor(await CambiarAsync(c, $"/productos/{articulo}", new { CodigoIntrastat = "22041011" })).Should().Be(0.75m, "también son litros");
        Factor(await CambiarAsync(c, $"/productos/{articulo}", new { CodigoIntrastat = "70109045" })).Should().BeNull();
        Factor(await CambiarAsync(c, $"/productos/{articulo}", new { CodigoIntrastat = "22042138", FactorSuplementario = 0.5m })).Should().Be(0.5m);
        Factor(await CambiarAsync(c, $"/productos/{articulo}", new { Nombre = "Otro nombre" })).Should().Be(0.5m);
    }

    [Fact]
    public async Task Un_codigo_sustituido_deja_de_valer_y_no_se_pone_en_mas_articulos()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var familia = Id(await CrearAsync(c, "/familias", new { Nombre = "Vinos", CodigoIntrastat = "22042138" }));
        var uno = Id(await ArticuloAsync(c, "V1", familiaId: familia));
        var nuevo = Id(await CrearAsync(c, "/codigos-mercancia", new { Codigo = "22042199" }));
        var viejo = Id(await CodigoAsync(c, "22042138"));

        var destino = await JsonAsync(await c.PostAsync(new Uri($"/codigos-mercancia/{viejo}/sustituir/{nuevo}", UriKind.Relative), null));
        (destino.GetProperty("articulos").GetInt32(), destino.GetProperty("familias").GetInt32()).Should().Be((1, 1));
        Texto(await LeerAsync(c, $"/productos/{uno}"), "codigoIntrastat").Should().Be("22042199");
        (await LeerAsync(c, $"/codigos-mercancia/{viejo}")).GetProperty("caducado").GetBoolean().Should().BeTrue();

        (await CodigoErrorAsync(await c.PutAsJsonAsync($"/productos/{uno}", new { CodigoIntrastat = "22042138" }))).Should().Be("mercancia.caducada");
        (await CodigoErrorAsync(await c.PostAsync(new Uri($"/codigos-mercancia/{nuevo}/sustituir/{viejo}", UriKind.Relative), null))).Should().Be("mercancia.caducada");
        (await CodigoErrorAsync(await c.PostAsync(new Uri($"/codigos-mercancia/{nuevo}/sustituir/{nuevo}", UriKind.Relative), null))).Should().Be("mercancia.sustituir_mismo");

        // El de la familia caduca: los artículos nuevos no se quedan sin alta por eso, y salen como incompletos.
        await CambiarAsync(c, $"/codigos-mercancia/{nuevo}", new { VigenteHasta = "2020-12-31" });
        var dos = await ArticuloAsync(c, "V2", pesoNeto: 1m, pais: "ES", familiaId: familia);
        Texto(dos, "codigoIntrastat").Should().Be("22042199");
        var incompletos = (await LeerAsync(c, "/codigos-mercancia/incompletos")).GetProperty("articulos").EnumerateArray().ToDictionary(a => Texto(a, "codigo")!);
        Textos(incompletos["V2"], "faltan").Should().Equal("código vigente");
    }

    [Fact]
    public async Task La_nomenclatura_del_anio_se_lee_del_fichero_oficial_con_la_descripcion_entera()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await ArticuloAsync(c, "CAVA", "22041015", factor: 0.75m);
        await ArticuloAsync(c, "VIEJO", "22042979");
        await ArticuloAsync(c, "TARIC", "2204213890");
        var fichero = ImportacionExcelEndpointsTests.XlsxBase64(Nomenclatura);
        var anio = Ayudas.Hoy.Year;

        var previa = await ImportarAsync(c, fichero, anio, previsualizar: true);
        previa.GetProperty("aplicado").GetBoolean().Should().BeFalse();
        (previa.GetProperty("leidos").GetInt32(), previa.GetProperty("nuevos").GetInt32(), previa.GetProperty("cambian").GetInt32(), previa.GetProperty("terminan").GetInt32()).Should().Be((5, 4, 1, 1));
        previa.GetProperty("cambios")[0].GetProperty("articulos").GetInt32().Should().Be(1, "los que se usan van primero");
        Texto(previa.GetProperty("sinRelevo").EnumerateArray().Single(), "codigo").Should().Be("22042979", "el TARIC vale mientras valga su código de ocho cifras");
        (await LeerAsync(c, "/codigos-mercancia")).GetProperty("enMaestro").GetInt32().Should().Be(3);

        (await ImportarAsync(c, fichero, anio)).GetProperty("aplicado").GetBoolean().Should().BeTrue();
        var cava = await CodigoAsync(c, "22041015");
        (Texto(cava, "descripcion"), Texto(cava, "unidadSuplementaria")).Should().Be(("Vino de uvas frescas › Vino espumoso › Cava", "l"));
        Texto(await CodigoAsync(c, "22042138"), "descripcion").Should().Be("Vino de uvas frescas › Los demás vinos › Vino blanco");
        Texto(await CodigoAsync(c, "22090011"), "descripcion").Should().Be("Vinagre y sucedáneos del vinagre › Vinagre de vino");
        Texto(await CodigoAsync(c, "23070011"), "unidadSuplementaria").Should().BeNull();
        var viejo = await CodigoAsync(c, "22042979");
        (Texto(viejo, "vigenteHasta"), viejo.GetProperty("caducado").GetBoolean()).Should().Be(($"{anio - 1}-12-31", true));
        Factor((await LeerAsync(c, "/productos")).EnumerateArray().Single(p => Texto(p, "referencia") == "CAVA")).Should().BeNull("se escribió cuando no se sabía en qué unidad");

        // Repetirla no cambia nada, y se busca por palabras o por cifras.
        var otra = await ImportarAsync(c, fichero, anio, previsualizar: true);
        (otra.GetProperty("iguales").GetInt32(), otra.GetProperty("cambios").GetArrayLength(), otra.GetProperty("terminan").GetInt32()).Should().Be((5, 0, 0));
        (await LeerAsync(c, "/codigos-mercancia?texto=ESPUMOSO%20vino")).GetProperty("total").GetInt32().Should().Be(2);
        (await LeerAsync(c, "/codigos-mercancia?texto=espumosos")).GetProperty("total").GetInt32().Should().Be(2, "en singular o en plural");
        (await LeerAsync(c, "/codigos-mercancia?texto=pumoso")).GetProperty("total").GetInt32().Should().Be(0, "se busca por el principio de las palabras");
        (await LeerAsync(c, "/codigos-mercancia?texto=2204%2010")).GetProperty("total").GetInt32().Should().Be(2);
        (await LeerAsync(c, "/codigos-mercancia?soloEnUso=true")).GetProperty("total").GetInt32().Should().Be(3);

        // El que vuelve a estar en la del año siguiente vuelve a valer.
        await ImportarAsync(c, Csv("Código NC;Descripción\n2204 29 79;Vino a granel\n"), anio, anadirNuevos: false);
        (await CodigoAsync(c, "22042979")).GetProperty("caducado").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task Tambien_se_lee_una_lista_propia_sin_titulos_o_con_errores_y_solo_para_ponerla_al_dia()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await CrearAsync(c, "/codigos-mercancia", new { Codigo = "01012100", Descripcion = "Caballos", UnidadSuplementaria = "p/st" });

        // Sin títulos, y con el cero de delante perdido en Excel. No añade los que no están ni borra lo que el fichero no trae.
        var r = await ImportarAsync(c, Csv("1012100;Caballos reproductores de raza pura\n85171300;Teléfonos inteligentes\n"), anadirNuevos: false);
        (r.GetProperty("cambian").GetInt32(), r.GetProperty("noEstan").GetInt32(), r.GetProperty("terminan").GetInt32()).Should().Be((1, 1, 0));
        var caballos = await CodigoAsync(c, "01012100");
        (Texto(caballos, "descripcion"), Texto(caballos, "unidadSuplementaria")).Should().Be(("Caballos reproductores de raza pura", "p/st"));

        r = await ImportarAsync(c, Csv("codigo;descripcion;unidad suplementaria\n85171300;Teléfonos;p/st\n85171300;Otra vez;p/st\n85171400;Otros;palés\n"));
        (r.GetProperty("nuevos").GetInt32(), r.GetProperty("conError").GetInt32()).Should().Be((1, 2));

        (await CodigoErrorAsync(await c.PostAsJsonAsync("/codigos-mercancia/importar", new { ContenidoBase64 = Csv("nombre;precio\nVino;12\n") }))).Should().Be("importar.archivo_invalido");
        (await CodigoErrorAsync(await c.PostAsJsonAsync("/codigos-mercancia/importar", new { ContenidoBase64 = "no es base64" }))).Should().Be("importar.archivo_invalido");
    }

    [Fact]
    public async Task Un_fichero_de_articulos_y_las_variantes_los_llevan_bien()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        const string csv = "nombre;codigo;clase;precio;codigo intrastat;unidades suplementarias\nCaballo;CAB;Mercaderia;900;1012100;1\nMalo;MAL;Mercaderia;1;12;\n";
        var previa = await JsonAsync(await c.PostAsJsonAsync("/productos/importar", new { Contenido = csv, Previsualizar = true }));
        previa.GetProperty("errores").GetArrayLength().Should().Be(1);
        await JsonAsync(await c.PostAsJsonAsync("/productos/importar", new { Contenido = csv, Previsualizar = false }));
        var caballo = (await LeerAsync(c, "/productos")).EnumerateArray().Single();
        (Texto(caballo, "codigoIntrastat"), Factor(caballo)).Should().Be(("01012100", 1m));
        (await CodigoAsync(c, "01012100")).GetProperty("articulos").GetInt32().Should().Be(1);

        var padre = Id(await ArticuloAsync(c, "CAM", "61091000", pais: "PT"));
        var m = Id(await CrearAsync(c, $"/productos/{padre}/variantes", new { Atributos = new[] { new { Nombre = "Talla", Valor = "M" } } }));
        var l = Id(await CrearAsync(c, $"/productos/{padre}/variantes", new { Atributos = new[] { new { Nombre = "Talla", Valor = "L" } } }));
        await CambiarAsync(c, $"/productos/{l}", new { PaisOrigen = "BD" });

        // Cambiar los de la plantilla los cambia en las variantes que se declaraban igual.
        await CambiarAsync(c, $"/productos/{padre}", new { CodigoIntrastat = "61099020" });
        Texto(await LeerAsync(c, $"/productos/{m}"), "codigoIntrastat").Should().Be("61099020");
        Texto(await LeerAsync(c, $"/productos/{l}"), "codigoIntrastat").Should().Be("61091000");
    }

    [Fact]
    public async Task Son_de_cada_grupo_y_quien_solo_consulta_no_los_cambia()
    {
        var (a, empresa) = await Ayudas.ConEmpresaAsync(_fabrica);
        var codigo = Id(await CrearAsync(a, "/codigos-mercancia", new { Codigo = "22042138" }));
        var (b, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await LeerAsync(b, "/codigos-mercancia")).GetProperty("enMaestro").GetInt32().Should().Be(0);
        (await b.GetAsync($"/codigos-mercancia/{codigo}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await b.PostAsJsonAsync("/codigos-mercancia", new { Codigo = "22042138" })).StatusCode.Should().Be(HttpStatusCode.Created);

        var email = Ayudas.EmailUnico();
        var usuario = _fabrica.CreateClient();
        await usuario.PostAsJsonAsync("/auth/registro", new { Email = email, Nombre = "Consulta", Contrasena = "contrasena123" });
        (await a.PostAsJsonAsync("/usuarios/invitar", new { Email = email, Nombre = "Consulta", Rol = "solo_lectura" })).IsSuccessStatusCode.Should().BeTrue();
        var login = await (await usuario.PostAsJsonAsync("/auth/login", new { Email = email, Contrasena = "contrasena123" })).Content.ReadFromJsonAsync<TokenResp>();
        usuario.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login!.Token);
        var seleccion = await (await usuario.PostAsync(new Uri($"/empresas/{empresa}/seleccionar", UriKind.Relative), null)).Content.ReadFromJsonAsync<TokenResp>();
        usuario.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", seleccion!.Token);
        (await LeerAsync(usuario, "/codigos-mercancia")).GetProperty("enMaestro").GetInt32().Should().Be(1);
        (await usuario.PostAsJsonAsync("/codigos-mercancia", new { Codigo = "33049900" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await usuario.PostAsJsonAsync("/codigos-mercancia/importar", new { ContenidoBase64 = Csv("22042138;Vino") })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await usuario.DeleteAsync($"/codigos-mercancia/{codigo}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}
