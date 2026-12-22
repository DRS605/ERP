using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Transporte del artículo (A7c3a): lo que ocupa, en qué bulto va y si es mercancía peligrosa, con el maestro de la lista del ADR, su
/// importación y qué le falta a cada artículo para poder transportarlo.
/// </summary>
public sealed class MercanciasPeligrosasEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private const string Contaminante = "SUSTANCIA LÍQUIDA PELIGROSA PARA EL MEDIO AMBIENTE, N.E.P.";

    private readonly FabricaApiPruebas _fabrica;

    public MercanciasPeligrosasEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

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

    private static decimal? Numero(JsonElement e, string campo) => e.GetProperty(campo) is { ValueKind: JsonValueKind.Number } n ? n.GetDecimal() : null;

    private static List<string?> Textos(JsonElement e, string campo) => e.GetProperty(campo).EnumerateArray().Select(x => x.GetString()).ToList();

    private static async Task<Guid> PinturaAsync(HttpClient c, string grupo = "II") => Id(await CrearAsync(c, "/mercancias-peligrosas", new
    {
        NumeroOnu = "UN 1263", Designacion = "PINTURA", Clase = "3", CodigoClasificacion = "F1", GrupoEmbalaje = grupo, CategoriaTransporte = grupo == "II" ? 2 : 3, CodigoTunel = "(D/E)", CantidadLimitada = "5 L",
        DisposicionesEspeciales = "163 367 650",
    }));

    private static async Task<Guid> ContaminanteAsync(HttpClient c) => Id(await CrearAsync(c, "/mercancias-peligrosas", new
    {
        NumeroOnu = "3082", Designacion = Contaminante, Clase = "9", CodigoClasificacion = "M6", GrupoEmbalaje = "III", CategoriaTransporte = 3, CodigoTunel = "-", CantidadLimitada = "5 L",
        DisposicionesEspeciales = "274 335 375 601",
    }));

    private static Task<JsonElement> ArticuloAsync(HttpClient c, string codigo, Guid? mercancia = null, string? unidad = null, decimal? pesoNeto = null, string? regimen = null, string? nombreTecnico = null, decimal? cantidad = null) =>
        CrearAsync(c, "/productos", new
        {
            Nombre = $"Artículo {codigo}", Referencia = codigo, Tipo = "Bien", PrecioUnitario = 10m, PrecioCompra = 6m, CodigoIva = "IVA21", Unidad = unidad, PesoNeto = pesoNeto, MercanciaPeligrosaId = mercancia, AdrRegimen = regimen,
            AdrNombreTecnico = nombreTecnico, AdrCantidad = cantidad,
        });

    private static async Task<JsonElement> ImportarAsync(HttpClient c, string contenido, bool completa = false, bool anadir = true, bool previsualizar = false) =>
        await JsonAsync(await c.PostAsJsonAsync("/mercancias-peligrosas/importar", new { ContenidoBase64 = contenido, ListaCompleta = completa, AnadirNuevas = anadir, Previsualizar = previsualizar }));

    private static string Csv(string texto) => Convert.ToBase64String(Encoding.UTF8.GetBytes(texto));

    private static (int Leidas, int Nuevas, int Cambian, int Iguales, int DeBaja, int NoTransportables, int ConError) Cifras(JsonElement r) => (r.GetProperty("leidas").GetInt32(), r.GetProperty("nuevas").GetInt32(),
        r.GetProperty("cambian").GetInt32(), r.GetProperty("iguales").GetInt32(), r.GetProperty("deBaja").GetInt32(), r.GetProperty("noTransportables").GetInt32(), r.GetProperty("conError").GetInt32());

    // Las 23 columnas de la Tabla A del ADR, con su número debajo del título.
    private static readonly string[] NumerosTablaA = ["(1)", "(2)", "(3a)", "(3b)", "(4)", "(5)", "(6)", "(7a)", "(7b)", "(8)", "(9a)", "(9b)", "(10)", "(11)", "(12)", "(13)", "(14)", "(15)", "(16)", "(17)", "(18)", "(19)", "(20)"];

    private static string[] FilaTablaA(string onu, string designacion, string clase, string codigo = "", string grupo = "", string etiquetas = "", string disposiciones = "", string limitada = "", string categoria = "", string peligro = "") =>
        [onu, designacion, clase, codigo, grupo, etiquetas, disposiciones, limitada, "E1", "P001", "", "MP19", "T4", "TP1", "LGBF", "", "FL", categoria, "V12", "", "", "S2", peligro];

    private static string TablaA(params string[][] filas) => ImportacionExcelEndpointsTests.XlsxBase64(
    [
        ["Tabla A: Lista de las mercancías peligrosas"],
        ["Nº ONU", "Nombre y descripción", "Clase", "Código de clasificación", "Grupo de embalaje", "Etiquetas", "Disposiciones especiales", "Cantidades limitadas y exceptuadas"],
        NumerosTablaA,
        .. filas,
    ]);

    private static readonly string[][] Lista =
    [
        FilaTablaA("0004", "PICRATO AMÓNICO seco", "1", "1.1D", "", "1", "", "0", "1\n(B1000C)"),
        FilaTablaA("1263", "PINTURA (incluye pintura, laca, esmalte)", "3", "F1", "II", "3", "163\n367 650", "5 L", "2\n(D/E)", "33"),
        FilaTablaA("1263", "PINTURA (incluye pintura, laca, esmalte)", "3", "F1", "III", "3", "163 367 650", "5 L", "3 (D/E)", "30"),
        FilaTablaA("2903", "PLAGUICIDA LÍQUIDO, TÓXICO, INFLAMABLE, N.E.P.", "6.1", "TF2", "III", "6.1 +3", "61 274 648", "5 L", "2\n(D/E)", "63"),
        FilaTablaA("3082", Contaminante, "9", "M6", "III", "9", "274 335 375 601", "5 L", "3\n(-)", "90"),
        FilaTablaA("0020", "MUNICIONES TÓXICAS", "TRANSPORTE PROHIBIDO"),
        FilaTablaA("1327", "Heno", "NO SOMETIDO AL ADR"),
    ];

    [Fact]
    public async Task El_volumen_y_el_bulto_de_un_articulo_se_guardan_y_se_calculan()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var articulo = await CrearAsync(c, "/productos", new
        {
            Nombre = "Zumo 1 l", Referencia = "ZUMO", Tipo = "Bien", PrecioUnitario = 2m, CodigoIva = "IVA10", Unidad = "botella", Alto = 25m, Ancho = 8m, Fondo = 8m, UnidadVenta = "caja", UnidadBulto = "PALÉ",
            Unidades = new object[] { new { Unidad = "caja", Cantidad = 6 }, new { Unidad = "palé", Cantidad = 80, EnUnidad = "caja", Volumen = 1100m } },
        });
        Texto(articulo, "unidadBulto").Should().Be("palé");
        Numero(articulo, "volumen").Should().BeNull("solo se guarda si se escribe");
        var unidades = articulo.GetProperty("unidades").EnumerateArray().ToDictionary(u => Texto(u, "unidad")!, u => (Numero(u, "volumen"), Numero(u, "volumenTotal")));
        unidades["caja"].Should().Be((null, 9.6m));
        unidades["palé"].Should().Be((1100m, 1100m));

        (await CodigoErrorAsync(await c.PutAsJsonAsync($"/productos/{Id(articulo)}", new { UnidadBulto = "bidón" }))).Should().Be("producto.bulto_desconocido");
        var despues = await CambiarAsync(c, $"/productos/{Id(articulo)}", new { Volumen = 1.75m, UnidadBulto = (string?)null });
        (Numero(despues, "volumen"), Texto(despues, "unidadBulto")).Should().Be((1.75m, null));
        Numero(despues.GetProperty("unidades")[0], "volumenTotal").Should().Be(10.5m);
        Numero(await CambiarAsync(c, $"/productos/{Id(articulo)}", new { Nombre = "Zumo de 1 litro" }), "volumen").Should().Be(1.75m, "lo que no se manda no cambia");
    }

    [Fact]
    public async Task Una_mercancia_peligrosa_se_da_de_alta_se_busca_y_no_se_repite()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var pintura = await LeerAsync(c, $"/mercancias-peligrosas/{await PinturaAsync(c)}");
        (Texto(pintura, "numeroOnu"), Texto(pintura, "etiquetas"), Texto(pintura, "codigoTunel"), Texto(pintura, "medida")).Should().Be(("1263", "3", "D/E", "Litros"));
        (Texto(pintura, "enCarta"), Numero(pintura, "puntosPorUnidad")).Should().Be(("UN 1263 PINTURA, 3, II, (D/E)", 3m));
        await PinturaAsync(c, "III");
        await ContaminanteAsync(c);

        var repetida = await c.PostAsJsonAsync("/mercancias-peligrosas", new { NumeroOnu = "1263", Designacion = "Pintura", Clase = "3", CodigoClasificacion = "f1", GrupoEmbalaje = "II" });
        repetida.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await CodigoErrorAsync(await c.PostAsJsonAsync("/mercancias-peligrosas", new { NumeroOnu = "1263", Designacion = "PINTURA", Clase = "33" }))).Should().Be("peligrosa.clase_no_valida");

        async Task<int> Total(string consulta) => (await LeerAsync(c, "/mercancias-peligrosas?" + consulta)).GetProperty("total").GetInt32();
        (await Total("texto=UN%201263")).Should().Be(2);
        (await Total("texto=1263%20iii")).Should().Be(1);
        (await Total("texto=medio%20ambiente")).Should().Be(1);
        (await Total("texto=tura")).Should().Be(0, "se busca por el principio de las palabras");
        (await Total("soloEnUso=true")).Should().Be(0);

        var id = Id(pintura);
        var cambiada = await CambiarAsync(c, $"/mercancias-peligrosas/{id}", new { CantidadLimitada = "1 L", Activa = false });
        (Texto(cambiada, "designacion"), Texto(cambiada, "cantidadLimitada"), cambiada.GetProperty("activa").GetBoolean()).Should().Be(("PINTURA", "1 L", false));
        (await Total("soloActivas=true&texto=1263")).Should().Be(1);
        (await c.DeleteAsync($"/mercancias-peligrosas/{id}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await c.GetAsync($"/mercancias-peligrosas/{id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Un_articulo_peligroso_dice_que_le_falta_y_como_sale_en_la_carta_de_porte()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var pintura = await PinturaAsync(c);
        var contaminante = await ContaminanteAsync(c);
        var bote = Id(await ArticuloAsync(c, "BOTE", pintura, "bote"));
        await ArticuloAsync(c, "GRANEL", pintura, "l", regimen: "Completo");
        await ArticuloAsync(c, "COBRE", contaminante, "garrafa", cantidad: 10m);
        await ArticuloAsync(c, "COBRE5", contaminante, "garrafa", regimen: "Exento");
        await ArticuloAsync(c, "PAPEL");

        var r = await LeerAsync(c, "/mercancias-peligrosas/articulos");
        r.GetProperty("total").GetInt32().Should().Be(4);
        var porCodigo = r.GetProperty("articulos").EnumerateArray().ToDictionary(a => Texto(a, "codigo")!);
        Textos(porCodigo["BOTE"], "faltan").Should().Equal("litros por unidad");
        Textos(porCodigo["COBRE"], "faltan").Should().Equal("nombre técnico");
        Textos(porCodigo["COBRE5"], "faltan").Should().BeEmpty("va exento");
        Textos(porCodigo["GRANEL"], "faltan").Should().BeEmpty();
        (Numero(porCodigo["GRANEL"], "cantidad"), porCodigo["GRANEL"].GetProperty("cantidadCalculada").GetBoolean()).Should().Be((1m, true));
        r.GetProperty("articulos").EnumerateArray().Take(2).Should().OnlyContain(a => a.GetProperty("faltan").GetArrayLength() > 0, "los incompletos van delante");

        // Mientras se rellena la ficha, sin guardar.
        var comprobado = await LeerAsync(c, $"/mercancias-peligrosas/{contaminante}/comprobar?unidad=l&nombreTecnico=cobre");
        (Texto(comprobado, "enCarta"), Numero(comprobado, "cantidadCalculada")).Should().Be(($"UN 3082 {Contaminante} (cobre), 9, III, (-)", 1m));
        comprobado.GetProperty("faltan").GetArrayLength().Should().Be(0);

        // En uso no se elimina; de baja no se pone en más, pero los que la llevan la conservan.
        var enUso = await c.DeleteAsync($"/mercancias-peligrosas/{pintura}");
        enUso.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await CodigoErrorAsync(enUso)).Should().Be("peligrosa.en_uso");
        await CambiarAsync(c, $"/mercancias-peligrosas/{pintura}", new { Activa = false });
        (await CodigoErrorAsync(await c.PostAsJsonAsync("/productos", new { Nombre = "Otra", Tipo = "Bien", PrecioUnitario = 1m, CodigoIva = "IVA21", MercanciaPeligrosaId = pintura }))).Should().Be("peligrosa.de_baja");
        var completo = await CambiarAsync(c, $"/productos/{bote}", new { AdrCantidad = 0.75m, AdrRegimen = "CantidadLimitada" });
        (completo.GetProperty("mercanciaPeligrosaId").GetGuid(), Texto(completo, "adrRegimen"), Numero(completo, "adrCantidad")).Should().Be((pintura, "CantidadLimitada", 0.75m));

        // Quitarla quita todo lo suyo.
        var sinElla = await CambiarAsync(c, $"/productos/{bote}", new { MercanciaPeligrosaId = (Guid?)null });
        (Texto(sinElla, "adrRegimen"), Numero(sinElla, "adrCantidad")).Should().Be((null, null));
        (await LeerAsync(c, $"/mercancias-peligrosas/articulos?mercanciaId={pintura}")).GetProperty("total").GetInt32().Should().Be(1);
    }

    [Fact]
    public async Task No_se_transporta_de_una_forma_que_el_ADR_no_admite()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var pintura = await PinturaAsync(c);
        object Datos(Guid? mercancia, string regimen) => new { Nombre = "Artículo", Tipo = "Bien", PrecioUnitario = 1m, CodigoIva = "IVA21", MercanciaPeligrosaId = mercancia, AdrRegimen = regimen };
        (await CodigoErrorAsync(await c.PostAsJsonAsync("/productos", Datos(pintura, "Exento")))).Should().Be("peligrosa.sin_exencion");
        var gas = Id(await CrearAsync(c, "/mercancias-peligrosas", new { NumeroOnu = "1978", Designacion = "PROPANO", Clase = "2", CodigoClasificacion = "2F", Etiquetas = "2.1", CategoriaTransporte = 2, CantidadLimitada = "0" }));
        (await CodigoErrorAsync(await c.PostAsJsonAsync("/productos", Datos(gas, "CantidadLimitada")))).Should().Be("peligrosa.sin_cantidad_limitada");
        (await CodigoErrorAsync(await c.PostAsJsonAsync("/productos", Datos(Guid.NewGuid(), "Completo")))).Should().Be("peligrosa.no_encontrada");

        // Un servicio no se transporta.
        var servicio = await CrearAsync(c, "/productos", new { Nombre = "Pintar", Tipo = "Servicio", PrecioUnitario = 1m, CodigoIva = "IVA21", MercanciaPeligrosaId = pintura });
        servicio.GetProperty("mercanciaPeligrosaId").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task La_Tabla_A_del_ADR_se_lee_con_sus_columnas_numeradas()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        Cifras(await ImportarAsync(c, TablaA(Lista), previsualizar: true)).Should().Be((5, 5, 0, 0, 0, 2, 0));
        (await LeerAsync(c, "/mercancias-peligrosas")).GetProperty("enMaestro").GetInt32().Should().Be(0, "solo era la vista previa");

        Cifras(await ImportarAsync(c, TablaA(Lista))).Should().Be((5, 5, 0, 0, 0, 2, 0));
        var lista = (await LeerAsync(c, "/mercancias-peligrosas")).GetProperty("mercancias").EnumerateArray().ToList();
        lista.Select(m => $"{Texto(m, "numeroOnu")} {Texto(m, "grupoEmbalaje")}".Trim()).Should().Equal("0004", "1263 II", "1263 III", "2903 III", "3082 III");
        (Texto(lista[0], "etiquetas"), Numero(lista[0], "categoriaTransporte"), Texto(lista[0], "codigoTunel"), Texto(lista[0], "cantidadLimitada")).Should().Be(("1", 1m, "B1000C", "0"));
        (Numero(lista[1], "categoriaTransporte"), Texto(lista[1], "disposicionesEspeciales"), Texto(lista[1], "numeroPeligro"), Texto(lista[1], "cantidadLimitada")).Should().Be((2m, "163 367 650", "33", "5 L"));
        Texto(lista[3], "enCarta").Should().Be("UN 2903 PLAGUICIDA LÍQUIDO, TÓXICO, INFLAMABLE, N.E.P., 6.1 (3), III, (D/E)");
        (Texto(lista[4], "codigoTunel"), lista[4].GetProperty("admiteExencion375").GetBoolean()).Should().Be(("-", true));

        Cifras(await ImportarAsync(c, TablaA(Lista), completa: true)).Should().Be((5, 0, 0, 5, 0, 2, 0), "la misma lista no cambia nada");
    }

    [Fact]
    public async Task La_edicion_siguiente_cambia_lo_que_cambia_y_da_de_baja_lo_que_ya_no_viene()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await ImportarAsync(c, TablaA(Lista));
        var plaguicida = Id((await LeerAsync(c, "/mercancias-peligrosas?texto=2903")).GetProperty("mercancias")[0]);
        await CambiarAsync(c, $"/mercancias-peligrosas/{plaguicida}", new { Observaciones = "Revisar", Medida = "Kilos" });
        await ArticuloAsync(c, "PLAG", plaguicida, nombreTecnico: "glifosato", cantidad: 5m);
        var pintura = Id((await LeerAsync(c, "/mercancias-peligrosas?texto=1263%20iii")).GetProperty("mercancias")[0]);
        await ArticuloAsync(c, "PINT", pintura, cantidad: 4m);

        // Cambia la redacción de una y la categoría de otra, entra una nueva y desaparecen dos.
        string[][] siguiente =
        [
            FilaTablaA("1263", "PINTURA (comprende pintura, laca, esmalte)", "3", "F1", "II", "3", "163 367 650", "5 L", "2 (D/E)", "33"),
            FilaTablaA("2903", "PLAGUICIDA LÍQUIDO, TÓXICO, INFLAMABLE, N.E.P.", "6.1", "TF2", "III", "6.1 +3", "61 274 648", "5 L", "3 (E)", "63"),
            FilaTablaA("3082", Contaminante, "9", "M6", "III", "9", "274 335 375 601", "5 L", "3 (-)", "90"),
            FilaTablaA("3556", "VEHÍCULO PROPULSADO POR BATERÍA DE IÓN LITIO", "9", "M11", "", "9A", "384 388", "0", "-"),
        ];
        var previa = await ImportarAsync(c, TablaA(siguiente), completa: true, previsualizar: true);
        Cifras(previa).Should().Be((4, 1, 2, 1, 2, 0, 0));
        var sinRelevo = previa.GetProperty("sinRelevo").EnumerateArray().Single();
        (Texto(sinRelevo, "numeroOnu"), sinRelevo.GetProperty("articulos").GetInt32()).Should().Be(("1263", 1));
        var primero = previa.GetProperty("cambios")[0];
        (Texto(primero, "numeroOnu"), primero.GetProperty("articulos").GetInt32()).Should().Be(("2903", 1), "las que se usan van delante");
        Textos(primero, "cambia").Should().Equal("categoría de transporte", "túneles");

        await ImportarAsync(c, TablaA(siguiente), completa: true);
        var despues = await LeerAsync(c, $"/mercancias-peligrosas/{plaguicida}");
        (Numero(despues, "categoriaTransporte"), Texto(despues, "observaciones"), Texto(despues, "medida")).Should().Be((3m, "Revisar", "Kilos"), "lo puesto a mano se conserva");
        (await LeerAsync(c, $"/mercancias-peligrosas/{pintura}")).GetProperty("activa").GetBoolean().Should().BeFalse();
        (await LeerAsync(c, "/mercancias-peligrosas?texto=1263%20ii&soloActivas=true")).GetProperty("mercancias")[0].GetProperty("designacion").GetString().Should().StartWith("PINTURA (comprende");

        // Si vuelve a venir, vuelve a valer.
        var vuelta = await ImportarAsync(c, TablaA(Lista), completa: true);
        Textos(vuelta.GetProperty("cambios").EnumerateArray().Single(x => Texto(x, "numeroOnu") == "1263" && Texto(x, "grupoEmbalaje") == "III"), "cambia").Should().Equal("vuelve a estar de alta");
    }

    [Fact]
    public async Task Tambien_se_lee_una_lista_propia_y_se_dice_que_filas_no_valen()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        const string propia = "Nº ONU;Designación;Clase;Grupo de embalaje;Categoría de transporte;Túneles\nUN 1263;PINTURA;3;II;2;D/E\n1263;Pintura;3;II;2;D/E\n1993;LÍQUIDO INFLAMABLE, N.E.P.;33;III;3;D/E\nSin número;nada;3;;;\n";
        var r = await ImportarAsync(c, Csv(propia), anadir: true);
        Cifras(r).Should().Be((1, 1, 0, 0, 0, 0, 2));
        r.GetProperty("errores").EnumerateArray().Select(e => e.GetProperty("fila").GetInt32()).Should().Equal(3, 4);

        // Solo para poner al día las que hay.
        var soloAlDia = await ImportarAsync(c, Csv("ONU;Designacion;Clase;GE;Tuneles\n1263;PINTURA;3;II;E\n3082;OTRA;9;III;-\n"), anadir: false);
        (Cifras(soloAlDia), soloAlDia.GetProperty("noEstan").GetInt32()).Should().Be(((2, 0, 1, 0, 0, 0, 0), 1));
        var pintura = (await LeerAsync(c, "/mercancias-peligrosas")).GetProperty("mercancias").EnumerateArray().Single();
        (Texto(pintura, "codigoTunel"), Numero(pintura, "categoriaTransporte")).Should().Be(("E", 2m), "lo que el fichero no trae se conserva");

        foreach (var malo in new[] { "no es base64", Csv("codigo;nombre\n1;Uno\n"), Csv("ONU;Designacion;Clase\n;;\n"), Convert.ToBase64String([0xD0, 0xCF, 0x11, 0xE0, 0xA1]) })
        {
            (await CodigoErrorAsync(await c.PostAsJsonAsync("/mercancias-peligrosas/importar", new { ContenidoBase64 = malo }))).Should().Be("importar.archivo_invalido");
        }
    }

    [Fact]
    public async Task Un_fichero_de_articulos_trae_su_numero_ONU_y_las_variantes_lo_llevan()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await PinturaAsync(c);
        await PinturaAsync(c, "III");
        await ContaminanteAsync(c);
        const string csv = "nombre;codigo;clase;precio;unidad;volumen;numero onu;grupo de embalaje;nombre tecnico;adr;cantidad adr\n"
            + "Cobre;COB;Mercaderia;30;garrafa;6,2;UN 3082;;cobre;LQ;5\nEsmalte;ESM;Mercaderia;12;bote;;1263;III;;;0,75\nDudoso;DUD;Mercaderia;12;bote;;1263;;;;\nNo está;NOE;Mercaderia;12;bote;;1090;II;;;\nMalo;MAL;Mercaderia;12;bote;;abc;;;;\n";
        var previa = await JsonAsync(await c.PostAsJsonAsync("/productos/importar", new { Contenido = csv, Previsualizar = true }));
        previa.GetProperty("errores").EnumerateArray().Select(e => e.GetProperty("fila").GetInt32()).Should().Equal(4, 5, 6);
        await JsonAsync(await c.PostAsJsonAsync("/productos/importar", new { Contenido = csv, Previsualizar = false }));
        var articulos = (await LeerAsync(c, "/productos")).EnumerateArray().ToDictionary(a => Texto(a, "referencia")!);
        (Texto(articulos["COB"], "adrRegimen"), Texto(articulos["COB"], "adrNombreTecnico"), Numero(articulos["COB"], "adrCantidad"), Numero(articulos["COB"], "volumen")).Should().Be(("CantidadLimitada", "cobre", 5m, 6.2m));
        var pinturaIii = (await LeerAsync(c, "/mercancias-peligrosas?texto=1263%20iii")).GetProperty("mercancias")[0];
        articulos["ESM"].GetProperty("mercanciaPeligrosaId").GetGuid().Should().Be(Id(pinturaIii));

        var padre = Id(articulos["ESM"]);
        var blanco = Id(await CrearAsync(c, $"/productos/{padre}/variantes", new { Atributos = new[] { new { Nombre = "Color", Valor = "Blanco" } } }));
        var rojo = Id(await CrearAsync(c, $"/productos/{padre}/variantes", new { Atributos = new[] { new { Nombre = "Color", Valor = "Rojo" } } }));
        Numero(await LeerAsync(c, $"/productos/{blanco}"), "adrCantidad").Should().Be(0.75m);
        await CambiarAsync(c, $"/productos/{rojo}", new { AdrCantidad = 1m });

        // Cambiarlo en la plantilla lo cambia en las variantes que iban como ella.
        await CambiarAsync(c, $"/productos/{padre}", new { AdrRegimen = "CantidadLimitada" });
        Texto(await LeerAsync(c, $"/productos/{blanco}"), "adrRegimen").Should().Be("CantidadLimitada");
        Texto(await LeerAsync(c, $"/productos/{rojo}"), "adrRegimen").Should().Be("Completo");
        (await LeerAsync(c, "/mercancias-peligrosas/articulos")).GetProperty("articulos").EnumerateArray().Select(a => Id(a)).Should().NotContain(padre, "la plantilla no se transporta: lo hacen sus variantes");
    }

    [Fact]
    public async Task Son_de_cada_grupo_y_quien_solo_consulta_no_las_cambia()
    {
        var (a, empresa) = await Ayudas.ConEmpresaAsync(_fabrica);
        var pintura = await PinturaAsync(a);
        var (b, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await LeerAsync(b, "/mercancias-peligrosas")).GetProperty("enMaestro").GetInt32().Should().Be(0);
        (await b.GetAsync($"/mercancias-peligrosas/{pintura}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await CodigoErrorAsync(await b.PostAsJsonAsync("/productos", new { Nombre = "Ajena", Tipo = "Bien", PrecioUnitario = 1m, CodigoIva = "IVA21", MercanciaPeligrosaId = pintura }))).Should().Be("peligrosa.no_encontrada");
        await PinturaAsync(b);

        var email = Ayudas.EmailUnico();
        var usuario = _fabrica.CreateClient();
        await usuario.PostAsJsonAsync("/auth/registro", new { Email = email, Nombre = "Consulta", Contrasena = "contrasena123" });
        (await a.PostAsJsonAsync("/usuarios/invitar", new { Email = email, Nombre = "Consulta", Rol = "solo_lectura" })).IsSuccessStatusCode.Should().BeTrue();
        var login = await (await usuario.PostAsJsonAsync("/auth/login", new { Email = email, Contrasena = "contrasena123" })).Content.ReadFromJsonAsync<TokenResp>();
        usuario.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login!.Token);
        var seleccion = await (await usuario.PostAsync(new Uri($"/empresas/{empresa}/seleccionar", UriKind.Relative), null)).Content.ReadFromJsonAsync<TokenResp>();
        usuario.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", seleccion!.Token);
        (await LeerAsync(usuario, "/mercancias-peligrosas")).GetProperty("enMaestro").GetInt32().Should().Be(1);
        (await usuario.PostAsJsonAsync("/mercancias-peligrosas", new { NumeroOnu = "1993", Designacion = "X", Clase = "3" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await usuario.PostAsJsonAsync("/mercancias-peligrosas/importar", new { ContenidoBase64 = TablaA(Lista) })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await usuario.DeleteAsync($"/mercancias-peligrosas/{pintura}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}
