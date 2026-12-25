using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AlxorCore.Documentos.Aplicacion;
using FluentAssertions;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using UglyToad.PdfPig;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Los diseños de impresos de cada empresa: se guardan con sus versiones, se asignan y los documentos salen con ellos. Se lee el PDF real.</summary>
public sealed class DisenosImpresosTests : IClassFixture<FabricaApiPruebas>
{
    /// <summary>Un punto rojo de 2 × 2 píxeles.</summary>
    private static readonly byte[] Punto = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAIAAAACCAIAAAD91JpzAAAAFklEQVR4nGM8ISfHwMDAxMDAwMDAAAANBAEIfXHKZgAAAABJRU5ErkJggg==");

    private readonly FabricaApiPruebas _fabrica;

    public DisenosImpresosTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    // ------------------------------------------------------------------------- Ayudas

    private static string Compactar(string texto) => new(texto.Where(ch => !char.IsWhiteSpace(ch)).ToArray());

    private static async Task<JsonElement> JsonAsync(Task<HttpResponseMessage> peticion, HttpStatusCode estado = HttpStatusCode.OK)
    {
        var r = await peticion;
        var texto = await r.Content.ReadAsStringAsync();
        r.StatusCode.Should().Be(estado, "{0}", texto);
        return texto.Length == 0 ? default : JsonSerializer.Deserialize<JsonElement>(texto);
    }

    private static Task<JsonElement> CrearAsync(HttpClient c, string ruta, object cuerpo) => JsonAsync(c.PostAsJsonAsync(ruta, cuerpo), HttpStatusCode.Created);

    private static Task<JsonElement> LeerAsync(HttpClient c, string ruta) => JsonAsync(c.GetAsync(ruta));

    private static async Task<string> RechazoAsync(Task<HttpResponseMessage> peticion, HttpStatusCode estado) => (await JsonAsync(peticion, estado)).GetProperty("codigo").GetString()!;

    private static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();

    private static string Texto(byte[] pdf)
    {
        using var documento = PdfDocument.Open(pdf);
        return Compactar(string.Concat(documento.GetPages().Select(p => p.Text)));
    }

    private static async Task<string> PdfAsync(HttpClient c, string ruta)
    {
        var r = await c.GetAsync(ruta);
        r.StatusCode.Should().Be(HttpStatusCode.OK, "{0}", $"{ruta}: {(r.IsSuccessStatusCode ? "" : await r.Content.ReadAsStringAsync())}");
        return Texto(await r.Content.ReadAsByteArrayAsync());
    }

    private static async Task<Guid> ClienteAsync(HttpClient c, string nombre = "Hortalizas del Poniente SL", string? nif = null) =>
        Id(await CrearAsync(c, "/clientes", new { Nombre = nombre, NifFiscal = nif ?? Ayudas.GenerarNif(), Calle = "Avda. del Mediterráneo 12", CodigoPostal = "04700", Poblacion = "El Ejido", Provincia = "Almería" }));

    private static async Task<Guid> FacturaAsync(HttpClient c, Guid cliente) =>
        Id(await CrearAsync(c, "/facturas", new { ClienteId = cliente, Lineas = new[] { new { Cantidad = 3m, Descripcion = "Tomate rama", PrecioUnitario = 10m, CodigoIva = "IVA21" } } }));

    private static async Task<JsonObject> EstandarAsync(HttpClient c, string tipo = "Factura") => JsonNode.Parse((await LeerAsync(c, $"/disenos-impresos/definicion/{tipo}")).GetProperty("estandar").GetRawText())!.AsObject();

    /// <summary>El estándar con un texto más al principio del cuerpo.</summary>
    private static async Task<JsonObject> ConTextoAsync(HttpClient c, string texto, string tipo = "Factura") => Con(await EstandarAsync(c, tipo), new { Id = "propio", Tipo = "Texto", Texto = texto });

    private static JsonObject Con(JsonObject diseno, object elemento)
    {
        diseno["cuerpo"]!.AsArray().Insert(0, JsonSerializer.SerializeToNode(new { Columnas = new[] { new { Elementos = new[] { elemento } } } }, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        return diseno;
    }

    private static async Task<JsonElement> AltaAsync(HttpClient c, string nombre, string texto, string tipo = "Factura")
    {
        var alta = await CrearAsync(c, "/disenos-impresos", new { Tipo = tipo, Nombre = nombre, Contenido = await ConTextoAsync(c, texto, tipo) });
        alta.GetProperty("datos").GetProperty("correcto").GetBoolean().Should().BeTrue("{0}", alta.GetProperty("reparos").GetRawText());
        return alta.GetProperty("datos");
    }

    private static Task<HttpResponseMessage> AsignarAsync(HttpClient c, Guid? diseno, Guid? serie = null, Guid? cliente = null, bool quitar = false, string tipo = "Factura") =>
        c.PutAsJsonAsync("/disenos-impresos/asignaciones", new { Tipo = tipo, SerieId = serie, ClienteId = cliente, DisenoId = diseno, Quitar = quitar });

    // ------------------------------------------------------------------------- Con cuál se imprime

    [Fact]
    public async Task La_factura_sale_con_el_diseno_del_cliente_el_de_la_serie_o_el_de_la_empresa()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (uno, dos) = (await ClienteAsync(c), await ClienteAsync(c, "Frutería Sol SL"));
        var factura = await FacturaAsync(c, uno);
        var rectificativa = Id(await CrearAsync(c, $"/facturas/{factura}/rectificar", new { Motivo = "Precio", Lineas = new[] { new { Cantidad = 3m, Descripcion = "Tomate rama", PrecioUnitario = 9m, CodigoIva = "IVA21" } } }));
        var deDos = await FacturaAsync(c, dos);

        var general = Id(await AltaAsync(c, "General", "Diseño de la empresa"));
        (await PdfAsync(c, $"/facturas/{factura}/pdf")).Should().NotContain("Diseñodelaempresa", "todavía no está asignado");
        await JsonAsync(AsignarAsync(c, general));
        (await PdfAsync(c, $"/facturas/{factura}/pdf")).Should().Contain("Diseñodelaempresa").And.Contain("Tomaterama");
        (await PdfAsync(c, $"/facturas/{rectificativa}/pdf")).Should().Contain("Diseñodelaempresa");

        var serie = (await LeerAsync(c, "/series")).EnumerateArray().First(s => s.GetProperty("tipoDocumento").GetString() == "Rectificativa");
        await JsonAsync(AsignarAsync(c, Id(await AltaAsync(c, "Rectificativas", "Diseño de la serie")), serie: Id(serie)));
        (await PdfAsync(c, $"/facturas/{rectificativa}/pdf")).Should().Contain("Diseñodelaserie").And.NotContain("Diseñodelaempresa");
        (await PdfAsync(c, $"/facturas/{factura}/pdf")).Should().Contain("Diseñodelaempresa");

        var suyo = Id(await AltaAsync(c, "Hortalizas", "Diseño del cliente"));
        var asignada = await JsonAsync(AsignarAsync(c, suyo, cliente: uno));
        (asignada.GetProperty("ambito").GetString(), asignada.GetProperty("cliente").GetString(), asignada.GetProperty("diseno").GetString()).Should().Be(("Cliente", "Hortalizas del Poniente SL", "Hortalizas"));
        (await PdfAsync(c, $"/facturas/{rectificativa}/pdf")).Should().Contain("Diseñodelcliente");
        (await PdfAsync(c, $"/facturas/{deDos}/pdf")).Should().Contain("Diseñodelaempresa");
        (await LeerAsync(c, $"/disenos-impresos/asignaciones?clienteId={uno}")).EnumerateArray().Should().ContainSingle();

        // Con otro solo por esta vez, con el estándar y varias a la vez.
        (await PdfAsync(c, $"/facturas/{factura}/pdf?diseno={general}")).Should().Contain("Diseñodelaempresa").And.NotContain("Diseñodelcliente");
        (await PdfAsync(c, $"/facturas/{factura}/pdf?diseno=estandar")).Should().NotContain("Diseñode");
        var juntas = await c.PostAsJsonAsync("/facturas/impresion", new { Ids = new[] { factura, deDos } });
        Texto(await juntas.Content.ReadAsByteArrayAsync()).Should().Contain("Diseñodelcliente").And.Contain("Diseñodelaempresa");
        juntas = await c.PostAsJsonAsync("/facturas/impresion", new { Ids = new[] { factura, deDos }, Diseno = "estandar" });
        Texto(await juntas.Content.ReadAsByteArrayAsync()).Should().NotContain("Diseñode");

        // El cliente, con el estándar aunque la empresa tenga otro; y sin asignación, vuelve al de la empresa.
        await JsonAsync(AsignarAsync(c, null, cliente: uno));
        (await PdfAsync(c, $"/facturas/{factura}/pdf")).Should().NotContain("Diseñode");
        await JsonAsync(AsignarAsync(c, null, cliente: uno, quitar: true), HttpStatusCode.NoContent);
        (await PdfAsync(c, $"/facturas/{factura}/pdf")).Should().Contain("Diseñodelaempresa");
        await JsonAsync(AsignarAsync(c, null), HttpStatusCode.NoContent);
        (await PdfAsync(c, $"/facturas/{factura}/pdf")).Should().NotContain("Diseñode");
    }

    [Fact]
    public async Task Los_demas_documentos_de_venta_tambien_salen_con_el_suyo_y_por_correo()
    {
        var correo = new CorreoCapturado();
        using var fabrica = _fabrica.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddScoped<IServicioCorreo>(_ => correo)));
        var (c, _) = await Ayudas.ConEmpresaAsync(fabrica);
        var cliente = await ClienteAsync(c);
        var lineas = new[] { new { Cantidad = 3m, Descripcion = "Tomate rama", PrecioUnitario = 10m, CodigoIva = "IVA21" } };
        var rutas = new Dictionary<string, string>
        {
            ["Presupuesto"] = $"/presupuestos/{Id(await CrearAsync(c, "/presupuestos", new { ClienteId = cliente, Lineas = lineas }))}",
            ["PedidoVenta"] = $"/pedidos-venta/{Id(await CrearAsync(c, "/pedidos-venta", new { ClienteId = cliente, Lineas = lineas }))}",
            ["AlbaranVenta"] = $"/albaranes-venta/{Id(await CrearAsync(c, "/albaranes-venta", new { ClienteId = cliente, Lineas = lineas }))}",
        };
        foreach (var (tipo, ruta) in rutas)
        {
            await JsonAsync(AsignarAsync(c, Id(await AltaAsync(c, "Propio", $"Diseño de {tipo} {{Numero}}", tipo)), tipo: tipo));
            (await PdfAsync(c, $"{ruta}/pdf")).Should().Contain($"Diseñode{tipo}").And.Contain("Tomaterama");
            (await c.PostAsJsonAsync($"{ruta}/enviar", new { Email = "compras@ejemplo.com" })).StatusCode.Should().Be(HttpStatusCode.NoContent);
            Texto(correo.Mensajes[^1].Adjunto!).Should().Contain($"Diseñode{tipo}");
        }
    }

    [Fact]
    public async Task Los_campos_personalizados_y_los_de_la_ficha_se_imprimen()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var factura = await FacturaAsync(c, cliente);
        await CrearAsync(c, "/personalizacion/campos", new { Entidad = "cliente", Clave = "num_socio", Etiqueta = "Número de socio", Tipo = "Numero", Obligatorio = false, Orden = 1 });
        await CrearAsync(c, "/personalizacion/campos", new { Entidad = "factura", Clave = "obra", Etiqueta = "Obra", Tipo = "Texto", Obligatorio = false, Orden = 1 });
        (await c.PutAsJsonAsync($"/personalizacion/valores/cliente/{cliente}", new { Valores = new Dictionary<string, string?> { ["num_socio"] = "1204" } })).IsSuccessStatusCode.Should().BeTrue();
        (await c.PutAsJsonAsync($"/personalizacion/valores/factura/{factura}", new { Valores = new Dictionary<string, string?> { ["obra"] = "Nave 3" } })).IsSuccessStatusCode.Should().BeTrue();

        var definicion = await LeerAsync(c, "/disenos-impresos/definicion/Factura");
        definicion.GetProperty("textos").GetProperty("Forma de pago").GetProperty("en").GetString().Should().Be("Payment terms");
        definicion.GetProperty("campos").EnumerateArray().Select(x => x.GetProperty("campo").GetProperty("clave").GetString())
            .Should().Contain(["Cliente.Campo.num_socio", "Campo.obra"]);
        var diseno = Id(await AltaAsync(c, "Con campos", "Socio {Cliente.Campo.num_socio + 1}, obra {Campo.obra}, {CONTAR(Linea.Cantidad > 0)} línea"));
        (await PdfAsync(c, $"/facturas/{factura}/pdf?diseno={diseno}")).Should().Contain(Compactar("Socio 1.205, obra Nave 3, 1 línea"));
    }

    // ------------------------------------------------------------------------- Guardar

    [Fact]
    public async Task Cada_vez_que_se_guarda_queda_una_version_a_la_que_se_puede_volver()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var diseno = Id(await AltaAsync(c, "Factura con sello", "Primera"));
        var guardado = await JsonAsync(c.PutAsJsonAsync($"/disenos-impresos/{diseno}", new { Nombre = "Factura con sello", Contenido = await ConTextoAsync(c, "Segunda"), Version = 1, Nota = "Cambio de texto" }));
        guardado.GetProperty("datos").GetProperty("version").GetInt32().Should().Be(2);
        guardado.GetProperty("reparos").EnumerateArray().Should().BeEmpty();

        // Otra persona lo tenía abierto desde antes.
        var tarde = await JsonAsync(c.PutAsJsonAsync($"/disenos-impresos/{diseno}", new { Nombre = "Otro", Contenido = await ConTextoAsync(c, "Tercera"), Version = 1 }), HttpStatusCode.Conflict);
        tarde.GetProperty("codigo").GetString().Should().Be("diseno.cambiado");

        (await LeerAsync(c, $"/disenos-impresos/{diseno}/versiones/1")).GetRawText().Should().Contain("Primera").And.NotContain("Segunda");
        var recuperado = await JsonAsync(c.PostAsync($"/disenos-impresos/{diseno}/versiones/1/recuperar", null));
        recuperado.GetProperty("contenido").GetRawText().Should().Contain("Primera");
        recuperado.GetProperty("versiones").EnumerateArray().Select(v => (v.GetProperty("numero").GetInt32(), v.TryGetProperty("nota", out var n) ? n.GetString() : null))
            .Should().Equal((3, "Versión 1 recuperada"), (2, "Cambio de texto"), (1, null));
        (await RechazoAsync(c.GetAsync($"/disenos-impresos/{diseno}/versiones/9"), HttpStatusCode.NotFound)).Should().Be("diseno.version");

        (await RechazoAsync(c.PostAsJsonAsync("/disenos-impresos", new { Tipo = "Factura", Nombre = "FACTURA CON SELLO" }), HttpStatusCode.Conflict)).Should().Be("diseno.nombre_repetido");
        var copia = await CrearAsync(c, "/disenos-impresos", new { Tipo = "Factura", Nombre = "Copia", CopiaDe = diseno });
        copia.GetProperty("contenido").GetRawText().Should().Be(recuperado.GetProperty("contenido").GetRawText());
        (await CrearAsync(c, "/disenos-impresos", new { Tipo = "Presupuesto", Nombre = "Factura con sello" })).GetProperty("datos").GetProperty("correcto").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task Con_errores_se_guarda_a_medias_pero_no_se_asigna_ni_se_imprime()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var factura = await FacturaAsync(c, await ClienteAsync(c));
        var malo = await CrearAsync(c, "/disenos-impresos", new { Tipo = "Factura", Nombre = "A medias", Contenido = await ConTextoAsync(c, "{NoExiste}") });
        malo.GetProperty("datos").GetProperty("correcto").GetBoolean().Should().BeFalse();
        var reparo = malo.GetProperty("reparos").EnumerateArray().Should().ContainSingle().Subject;
        (reparo.GetProperty("elementoId").GetString(), reparo.GetProperty("impide").GetBoolean()).Should().Be(("propio", true));
        var diseno = Id(malo.GetProperty("datos"));
        (await RechazoAsync(AsignarAsync(c, diseno), HttpStatusCode.Conflict)).Should().Be("diseno.con_errores");
        (await RechazoAsync(c.GetAsync($"/facturas/{factura}/pdf?diseno={diseno}"), HttpStatusCode.Conflict)).Should().Be("diseno.con_errores");
        (await RechazoAsync(c.GetAsync($"/facturas/{factura}/pdf?diseno=otro"), HttpStatusCode.BadRequest)).Should().Be("diseno.pedido");

        // Uno en uso no puede quedarse a medias, ni eliminarse. Y una factura no puede quedarse sin lo que manda la ley.
        await JsonAsync(c.PutAsJsonAsync($"/disenos-impresos/{diseno}", new { Nombre = "Terminado", Contenido = await ConTextoAsync(c, "Correcto"), Version = 1 }));
        await JsonAsync(AsignarAsync(c, diseno));
        var sinLeyenda = await EstandarAsync(c);
        sinLeyenda["cabecera"] = new JsonArray();
        var rechazo = await JsonAsync(c.PutAsJsonAsync($"/disenos-impresos/{diseno}", new { Nombre = "Terminado", Contenido = sinLeyenda, Version = 2 }), HttpStatusCode.Conflict);
        (rechazo.GetProperty("codigo").GetString(), rechazo.GetProperty("title").GetString()).Should().Match<(string Codigo, string Titulo)>(x => x.Codigo == "diseno.con_errores" && x.Titulo.Contains("la empresa"));
        (await RechazoAsync(c.DeleteAsync($"/disenos-impresos/{diseno}"), HttpStatusCode.Conflict)).Should().Be("diseno.en_uso");
        (await PdfAsync(c, $"/facturas/{factura}/pdf")).Should().Contain("Correcto");

        await JsonAsync(AsignarAsync(c, null), HttpStatusCode.NoContent);
        await JsonAsync(c.DeleteAsync($"/disenos-impresos/{diseno}"), HttpStatusCode.NoContent);
        (await LeerAsync(c, "/disenos-impresos")).EnumerateArray().Should().BeEmpty();
    }

    // ------------------------------------------------------------------------- Imágenes, y de una empresa a otra

    [Fact]
    public async Task Un_diseno_se_lleva_a_otra_empresa_con_sus_imagenes()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var imagen = await JsonAsync(c.PostAsJsonAsync("/disenos-impresos/imagenes", new { Nombre = "Sello", Contenido = Punto }));
        (imagen.GetProperty("ancho").GetInt32(), imagen.GetProperty("tipo").GetString()).Should().Be((2, "image/png"));
        Id(await JsonAsync(c.PostAsJsonAsync("/disenos-impresos/imagenes", new { Nombre = "Sello otra vez", Contenido = Punto }))).Should().Be(Id(imagen), "ya la tenía");
        (await c.GetByteArrayAsync($"/disenos-impresos/imagenes/{Id(imagen)}")).Should().Equal(Punto);
        (await RechazoAsync(c.PostAsJsonAsync("/disenos-impresos/imagenes", new { Nombre = "Rota", Contenido = Punto[..40] }), HttpStatusCode.BadRequest)).Should().Be("diseno.imagen_formato");
        (await RechazoAsync(c.PostAsJsonAsync("/disenos-impresos/imagenes", new { Nombre = "Vacía" }), HttpStatusCode.BadRequest)).Should().Be("diseno.imagen_vacia");

        var contenido = Con(await EstandarAsync(c), new { Id = "sello", Tipo = "Imagen", ImagenId = Id(imagen), Alto = 20 });
        var diseno = Id((await CrearAsync(c, "/disenos-impresos", new { Tipo = "Factura", Nombre = "Con sello", Contenido = contenido })).GetProperty("datos"));
        (await RechazoAsync(c.DeleteAsync($"/disenos-impresos/imagenes/{Id(imagen)}"), HttpStatusCode.Conflict)).Should().Be("diseno.imagen_en_uso");
        var fichero = await c.GetByteArrayAsync($"/disenos-impresos/{diseno}/exportar");

        var (otra, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await RechazoAsync(otra.GetAsync($"/disenos-impresos/{diseno}"), HttpStatusCode.NotFound)).Should().Be("diseno.no_encontrado");
        (await RechazoAsync(otra.GetAsync($"/disenos-impresos/imagenes/{Id(imagen)}"), HttpStatusCode.NotFound)).Should().Be("diseno.imagen_no_encontrada");
        (await CrearAsync(otra, "/disenos-impresos", new { Tipo = "Factura", Nombre = "Con sello", Contenido = contenido })).GetProperty("datos").GetProperty("correcto").GetBoolean()
            .Should().BeFalse("la imagen es de otra empresa");

        Task<HttpResponseMessage> ImportarAsync(byte[] datos) => otra.PostAsync("/disenos-impresos/importar", new ByteArrayContent(datos));
        var traido = await JsonAsync(ImportarAsync(fichero), HttpStatusCode.Created);
        (traido.GetProperty("datos").GetProperty("nombre").GetString(), traido.GetProperty("datos").GetProperty("correcto").GetBoolean()).Should().Be(("Con sello (2)", true), "{0}", traido.GetProperty("reparos").GetRawText());
        var suya = (await LeerAsync(otra, "/disenos-impresos/imagenes")).EnumerateArray().Should().ContainSingle().Subject;
        Id(suya).Should().NotBe(Id(imagen));
        traido.GetProperty("contenido").GetRawText().Should().Contain(Id(suya).ToString());
        (await RechazoAsync(ImportarAsync("{\"formato\":\"otro\"}"u8.ToArray()), HttpStatusCode.BadRequest)).Should().Be("diseno.fichero");
        (await RechazoAsync(ImportarAsync(Encoding.UTF8.GetBytes("no es un diseño")), HttpStatusCode.BadRequest)).Should().Be("diseno.fichero");

        await JsonAsync(c.DeleteAsync($"/disenos-impresos/{diseno}"), HttpStatusCode.NoContent);
        await JsonAsync(c.DeleteAsync($"/disenos-impresos/imagenes/{Id(imagen)}"), HttpStatusCode.NoContent);
    }

    // ------------------------------------------------------------------------- Vista previa y fórmulas

    [Fact]
    public async Task La_vista_previa_ensena_el_diseno_sin_guardarlo_con_un_documento_real_o_de_ejemplo()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var factura = await FacturaAsync(c, await ClienteAsync(c));
        async Task<JsonElement> VerAsync(object diseno, Guid? documento = null, string? idioma = null) =>
            await JsonAsync(c.PostAsJsonAsync("/disenos-impresos/vista-previa", new { Tipo = "Factura", Contenido = diseno, DocumentoId = documento, Idioma = idioma }));

        var ejemplo = await VerAsync(await ConTextoAsync(c, "Prueba"));
        ejemplo.GetProperty("esEjemplo").GetBoolean().Should().BeTrue();
        ejemplo.GetProperty("reparos").EnumerateArray().Should().BeEmpty();
        var pagina = ejemplo.GetProperty("paginas").EnumerateArray().First();
        pagina.GetProperty("svg").GetString().Should().StartWith("<svg");
        pagina.GetProperty("zonas").EnumerateArray().Select(z => z.GetProperty("elementoId").GetString()).Should().Contain("propio");

        var real = await VerAsync(await ConTextoAsync(c, "Prueba"), factura);
        real.GetProperty("esEjemplo").GetBoolean().Should().BeFalse();

        // Con una fórmula mal escrita se ve igual, y se dice; con una medida imposible, no.
        var mala = await VerAsync(await ConTextoAsync(c, "{NoExiste}"), factura);
        mala.GetProperty("paginas").GetArrayLength().Should().Be(1);
        mala.GetProperty("reparos").EnumerateArray().Should().ContainSingle();
        var imposible = await VerAsync(Con(await EstandarAsync(c), new { Id = "propio", Tipo = "Raya", Grosor = 900 }), factura);
        imposible.GetProperty("paginas").GetArrayLength().Should().Be(0);
        imposible.GetProperty("reparos").EnumerateArray().Should().Contain(r => r.GetProperty("sinDibujo").GetBoolean());

        var pdf = await c.PostAsJsonAsync("/disenos-impresos/pdf", new { Tipo = "Factura", Contenido = await ConTextoAsync(c, "Total de {Total}"), DocumentoId = factura, Idioma = "en" });
        Texto(await pdf.Content.ReadAsByteArrayAsync()).Should().Contain("Totalde36.30").And.Contain("Invoice");
        (await RechazoAsync(c.PostAsJsonAsync("/disenos-impresos/vista-previa", new { Tipo = "Factura", Contenido = new { }, DocumentoId = Guid.NewGuid() }), HttpStatusCode.NotFound)).Should().StartWith("factura.");
        (await RechazoAsync(c.PostAsJsonAsync("/disenos-impresos/vista-previa", new { Tipo = "Factura" }), HttpStatusCode.BadRequest)).Should().Be("diseno.contenido");
    }

    [Fact]
    public async Task Una_formula_se_prueba_con_los_datos_de_la_factura()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var factura = await FacturaAsync(c, await ClienteAsync(c));
        async Task<(string? Error, string[] Valores)> ProbarAsync(string texto, bool condicion = false, string? tabla = null)
        {
            var r = await JsonAsync(c.PostAsJsonAsync("/disenos-impresos/formula", new { Tipo = "Factura", Texto = texto, EsCondicion = condicion, Tabla = tabla, DocumentoId = factura }));
            return (r.TryGetProperty("error", out var e) ? e.GetString() : null, r.GetProperty("valores").EnumerateArray().Select(v => v.GetString()!.Replace('\u00A0', ' ')).ToArray());
        }

        (await ProbarAsync("{Total * 2}")).Valores.Should().Equal("72,60 €");
        (await ProbarAsync("{Cliente.Poblacion}: {Total}")).Valores.Should().Equal("El Ejido: 36,30 €");
        (await ProbarAsync("Total > 30", condicion: true)).Valores.Should().Equal("Sí");
        (await ProbarAsync("{Linea.Cantidad} de {Linea.Descripcion}", tabla: "Linea")).Valores.Should().Equal("3 de Tomate rama");
        (await ProbarAsync("Total", condicion: true)).Error.Should().NotBeNullOrEmpty();
        (await ProbarAsync("{Totall}")).Error.Should().Contain("Totall");
        (await ProbarAsync("")).Should().BeEquivalentTo(((string?)null, Array.Empty<string>()));
    }

    // ------------------------------------------------------------------------- Permisos

    [Fact]
    public async Task Disenar_tiene_su_permiso_y_elegir_diseno_al_imprimir_lo_puede_hacer_quien_imprime()
    {
        var (c, empresa) = await Ayudas.ConEmpresaAsync(_fabrica);
        var factura = await FacturaAsync(c, await ClienteAsync(c));
        var diseno = Id(await AltaAsync(c, "Propio", "Diseño propio"));

        var email = Ayudas.EmailUnico();
        var invitado = await JsonAsync(c.PostAsJsonAsync("/usuarios/invitar", new { Email = email, Nombre = "Lee", Rol = "solo_lectura" }));
        var lee = await EntrarAsync(email, invitado, empresa);

        // A quien solo lleva las compras le hace falta la lista para elegir el de sus pedidos.
        email = Ayudas.EmailUnico();
        var rol = await CrearAsync(c, "/roles", new { Nombre = "Compras", Permisos = new[] { "compra.leer" } });
        var compra = await EntrarAsync(email, await JsonAsync(c.PostAsJsonAsync("/usuarios/invitar", new { Email = email, Nombre = "Compra", Rol = rol.GetProperty("codigo").GetString() })), empresa);
        (await LeerAsync(compra, "/disenos-impresos")).EnumerateArray().Should().ContainSingle();
        (await LeerAsync(compra, "/disenos-impresos/asignaciones")).EnumerateArray().Should().BeEmpty();
        (await compra.GetAsync($"/facturas/{factura}/pdf")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        (await LeerAsync(lee, "/disenos-impresos")).EnumerateArray().Should().ContainSingle();
        (await PdfAsync(lee, $"/facturas/{factura}/pdf?diseno={diseno}")).Should().Contain("Diseñopropio");
        foreach (var peticion in new[]
        {
            lee.GetAsync($"/disenos-impresos/{diseno}"), lee.PostAsJsonAsync("/disenos-impresos", new { Tipo = "Factura", Nombre = "Otro" }), AsignarAsync(lee, diseno), lee.DeleteAsync($"/disenos-impresos/{diseno}"),
            lee.GetAsync("/disenos-impresos/imagenes"), lee.PostAsJsonAsync("/disenos-impresos/vista-previa", new { Tipo = "Factura" }),
        })
        {
            (await peticion).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }
    }

    private async Task<HttpClient> EntrarAsync(string email, JsonElement invitado, Guid empresa)
    {
        var c = _fabrica.CreateClient();
        (await c.PostAsJsonAsync("/auth/restablecer", new { Token = invitado.GetProperty("enlaceContrasena").GetString(), NuevaContrasena = "contrasena123" })).EnsureSuccessStatusCode();
        foreach (var ruta in new[] { "/auth/login", $"/empresas/{empresa}/seleccionar" })
        {
            var r = await c.PostAsJsonAsync(ruta, new { Email = email, Contrasena = "contrasena123" });
            r.EnsureSuccessStatusCode();
            c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString());
        }

        return c;
    }

    private sealed class CorreoCapturado : IServicioCorreo
    {
        public List<MensajeCorreo> Mensajes { get; } = [];

        public Task EnviarAsync(MensajeCorreo mensaje, CancellationToken ct = default)
        {
            Mensajes.Add(mensaje);
            return Task.CompletedTask;
        }
    }
}
