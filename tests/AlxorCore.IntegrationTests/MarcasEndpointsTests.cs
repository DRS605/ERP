using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Marcas y fabricantes (A7c1): maestros del grupo que se crean solos al escribirlos en un artículo o en un fichero, cambian de
/// nombre en todos sus artículos, se unifican si están repetidos y filtran artículos y precios.
/// </summary>
public sealed class MarcasEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public MarcasEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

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

    private static Task<JsonElement> ArticuloAsync(HttpClient c, string codigo, string? marca = null, string? fabricante = null, Guid? marcaId = null) =>
        CrearAsync(c, "/productos", new { Nombre = $"Artículo {codigo}", Referencia = codigo, Tipo = "Bien", PrecioUnitario = 10m, PrecioCompra = 6m, CodigoIva = "IVA21", Marca = marca, Fabricante = fabricante, MarcaId = marcaId });

    private static List<string?> Nombres(JsonElement lista) => lista.EnumerateArray().Select(x => Texto(x, "nombre")).ToList();

    [Fact]
    public async Task La_marca_escrita_en_un_articulo_se_crea_y_no_se_duplica()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var uno = await ArticuloAsync(c, "A1", "Bonnysa", "Bonnysa Agroalimentaria");
        var dos = await ArticuloAsync(c, "A2", " BONNYSA ");
        Texto(dos, "marca").Should().Be("Bonnysa");
        dos.GetProperty("marcaId").GetGuid().Should().Be(uno.GetProperty("marcaId").GetGuid());

        var marca = (await LeerAsync(c, "/marcas")).EnumerateArray().Should().ContainSingle().Subject;
        marca.GetProperty("articulos").GetInt32().Should().Be(2);
        var fabricante = (await LeerAsync(c, "/fabricantes")).EnumerateArray().Should().ContainSingle().Subject;
        fabricante.GetProperty("articulos").GetInt32().Should().Be(1);
        fabricante.GetProperty("datosPendientes").EnumerateArray().Select(x => x.GetString()).Should().Equal("dirección postal", "email o web");

        // Cambiar el nombre lo cambia en sus artículos; el fabricante de la marca lo toman los que se le pongan después.
        await CambiarAsync(c, $"/marcas/{Id(marca)}", new { Nombre = "Bonny", Sinonimos = "Bonnysa", FabricanteId = Id(fabricante) });
        Texto(await LeerAsync(c, $"/productos/{Id(dos)}"), "marca").Should().Be("Bonny");
        var tres = await ArticuloAsync(c, "A3", "bonnysa");
        (Texto(tres, "marca"), Texto(tres, "fabricante")).Should().Be(("Bonny", "Bonnysa Agroalimentaria"));
        await CambiarAsync(c, $"/fabricantes/{Id(fabricante)}", new { Nombre = "Bonnysa SAT" });
        Texto(await LeerAsync(c, $"/productos/{Id(tres)}"), "fabricante").Should().Be("Bonnysa SAT");

        var uso = await LeerAsync(c, $"/marcas/{Id(marca)}/articulos");
        uso.GetProperty("total").GetInt32().Should().Be(3);
        uso.GetProperty("articulos").EnumerateArray().Select(a => Texto(a, "codigo")).Should().Equal("A1", "A2", "A3");
    }

    [Fact]
    public async Task En_la_ficha_del_articulo_se_cambia_por_su_nombre_o_por_su_id_y_se_quita()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var beta = Id(await CrearAsync(c, "/marcas", new { Nombre = "Beta" }));
        var ruta = $"/productos/{Id(await ArticuloAsync(c, "A1", "Alfa"))}";

        Texto(await CambiarAsync(c, ruta, new { MarcaId = beta }), "marca").Should().Be("Beta");
        Texto(await CambiarAsync(c, ruta, new { Marca = "Alfa" }), "marca").Should().Be("Alfa");
        Texto(await CambiarAsync(c, ruta, new { Nombre = "Otro nombre" }), "marca").Should().Be("Alfa", "lo que no se envía se conserva");
        var sin = await CambiarAsync(c, ruta, new { Marca = (string?)null });
        sin.GetProperty("marcaId").ValueKind.Should().Be(JsonValueKind.Null);
        (await CodigoErrorAsync(await c.PutAsJsonAsync(ruta, new { MarcaId = Guid.NewGuid() }))).Should().Be("producto.marca_no_valida");

        // Un artículo que no se llega a guardar no deja una marca suelta.
        (await c.PostAsJsonAsync("/productos", new { Nombre = "Repetido", Referencia = "A1", PrecioUnitario = 1m, Marca = "Gamma" })).StatusCode.Should().Be(HttpStatusCode.Conflict);
        Nombres(await LeerAsync(c, "/marcas")).Should().Equal("Alfa", "Beta");
    }

    [Fact]
    public async Task No_se_repiten_ni_se_eliminan_en_uso_y_de_baja_no_se_ofrecen()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var fabricante = Id(await CrearAsync(c, "/fabricantes", new { Nombre = "Papelera del Ebro", Sinonimos = "PDE" }));
        var marca = Id(await CrearAsync(c, "/marcas", new { Nombre = "Fólia", FabricanteId = fabricante, Propia = true, Web = "folia.example" }));
        (await CodigoErrorAsync(await c.PostAsJsonAsync("/marcas", new { Nombre = "FOLIA" }))).Should().Be("marca.duplicada");
        (await CodigoErrorAsync(await c.PostAsJsonAsync("/fabricantes", new { Nombre = "pde" }))).Should().Be("fabricante.duplicado");
        (await CodigoErrorAsync(await c.PostAsJsonAsync("/marcas", new { Nombre = "Otra", FabricanteId = Guid.NewGuid() }))).Should().Be("marca.fabricante_no_valido");

        var articulo = Id(await ArticuloAsync(c, "A1", marcaId: marca));
        (await CodigoErrorAsync(await c.DeleteAsync($"/marcas/{marca}"))).Should().Be("marca.en_uso");
        (await CodigoErrorAsync(await c.DeleteAsync($"/fabricantes/{fabricante}"))).Should().Be("fabricante.en_uso");
        await CambiarAsync(c, $"/productos/{articulo}", new { Fabricante = "" });
        var enUso = await JsonAsync(await c.DeleteAsync($"/fabricantes/{fabricante}"), HttpStatusCode.Conflict);
        Texto(enUso, "title").Should().Contain("es el de la marca Fólia");

        (await JsonAsync(await c.PostAsync($"/marcas/{marca}/baja", null))).GetProperty("activa").GetBoolean().Should().BeFalse();
        (await LeerAsync(c, "/marcas?soloActivas=true")).GetArrayLength().Should().Be(0);
        (await CodigoErrorAsync(await c.PostAsJsonAsync("/productos", new { Nombre = "Nuevo", PrecioUnitario = 1m, Marca = "Fólia" }))).Should().Be("marca.de_baja");
        Texto(await CambiarAsync(c, $"/productos/{articulo}", new { Marca = "Fólia", PrecioUnitario = 11m }), "marca").Should().Be("Fólia", "ya la llevaba");
        (await JsonAsync(await c.PostAsync($"/marcas/{marca}/reactivar", null))).GetProperty("activa").GetBoolean().Should().BeTrue();

        await CambiarAsync(c, $"/productos/{articulo}", new { Marca = "" });
        (await c.DeleteAsync($"/marcas/{marca}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await c.DeleteAsync($"/fabricantes/{fabricante}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Las_repetidas_se_unifican_y_se_reconocen_por_los_dos_nombres()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var a = await ArticuloAsync(c, "A1", "Coca-Cola", "Coca Cola Europacific");
        var b = await ArticuloAsync(c, "A2", "Coca Cola", "CCEP");
        var (mala, buena) = (b.GetProperty("marcaId").GetGuid(), a.GetProperty("marcaId").GetGuid());
        var (malo, bueno) = (b.GetProperty("fabricanteId").GetGuid(), a.GetProperty("fabricanteId").GetGuid());
        await CambiarAsync(c, $"/marcas/{mala}", new { FabricanteId = malo });

        (await CodigoErrorAsync(await c.PostAsync($"/marcas/{mala}/unificar/{mala}", null))).Should().Be("marca.unificar_misma");
        var fabricante = await JsonAsync(await c.PostAsync($"/fabricantes/{malo}/unificar/{bueno}", null));
        fabricante.GetProperty("articulos").GetInt32().Should().Be(2);
        fabricante.GetProperty("marcas").EnumerateArray().Select(x => x.GetString()).Should().Equal("Coca Cola");
        var marca = await JsonAsync(await c.PostAsync($"/marcas/{mala}/unificar/{buena}", null));
        (Texto(marca, "sinonimos"), marca.GetProperty("articulos").GetInt32()).Should().Be(("Coca Cola", 2));

        (await c.GetAsync($"/marcas/{mala}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        var pasado = await LeerAsync(c, $"/productos/{Id(b)}");
        (Texto(pasado, "marca"), Texto(pasado, "fabricante")).Should().Be(("Coca-Cola", "Coca Cola Europacific"));
        Texto(await ArticuloAsync(c, "A3", "coca cola", "ccep"), "marca").Should().Be("Coca-Cola");
        (await LeerAsync(c, "/fabricantes")).GetArrayLength().Should().Be(1);
    }

    [Fact]
    public async Task El_fabricante_se_actualiza_por_partes_y_dice_lo_que_le_falta()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var ruta = $"/fabricantes/{Id(await CrearAsync(c, "/fabricantes", new { Nombre = "Anatolia Textil", Pais = "tr", Direccion = "Sanayi Cad. 12", Poblacion = "Bursa", Email = "info@anatolia.example" }))}";
        var f = await LeerAsync(c, ruta);
        f.GetProperty("fueraDeLaUe").GetBoolean().Should().BeTrue();
        f.GetProperty("datosPendientes").EnumerateArray().Select(x => x.GetString()).Should().Equal("responsable en la UE");

        f = await CambiarAsync(c, ruta, new { ResponsableNombre = "EU Rep GmbH", ResponsableDireccion = "Hauptstr. 5, 53111 Bonn", ResponsableEmail = "rep@eurep.example" });
        f.GetProperty("datosPendientes").GetArrayLength().Should().Be(0);
        Texto(f, "poblacion").Should().Be("Bursa");
        (await CodigoErrorAsync(await c.PutAsJsonAsync(ruta, new { ResponsableNombre = (string?)null }))).Should().Be("fabricante.responsable_sin_nombre");
        (await c.PutAsJsonAsync(ruta, new { Email = "sin arroba" })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Filtran_los_articulos_la_lista_de_precios_y_el_calculo_de_la_tarifa()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var a1 = await ArticuloAsync(c, "A1", "Alfa", "Uno SA");
        await ArticuloAsync(c, "A2", "Beta", "Uno SA");
        await ArticuloAsync(c, "A3");
        var (alfa, uno) = (a1.GetProperty("marcaId").GetGuid(), a1.GetProperty("fabricanteId").GetGuid());
        async Task<List<string?>> BuscarAsync(string filtro) =>
            (await LeerAsync(c, $"/productos/buscar?{filtro}")).GetProperty("elementos").EnumerateArray().Select(x => Texto(x, "referencia")).ToList();
        (await BuscarAsync($"marcaId={alfa}")).Should().Equal("A1");
        (await BuscarAsync($"fabricanteId={uno}")).Should().Equal("A1", "A2");
        (await BuscarAsync("texto=beta")).Should().Equal("A2");

        var precios = await LeerAsync(c, $"/informes/precios-venta?marca={alfa}");
        precios.GetProperty("grupos").EnumerateArray().SelectMany(g => g.GetProperty("precios").EnumerateArray()).Select(p => Texto(p, "referencia")).Should().Equal("A1");
        precios.GetProperty("filtros").EnumerateArray().Select(x => x.GetString()).Should().Equal("Marca: Alfa");

        var tarifa = Id(await JsonAsync(await c.PostAsJsonAsync("/tarifas", new { Nombre = "PVP" })));
        var calculo = await JsonAsync(await c.PostAsJsonAsync($"/tarifas/{tarifa}/calcular",
            new { Partida = "Ficha", Modo = "Porcentaje", Valor = 10m, Desde = Ayudas.Hoy, AnadirNuevos = true, MarcaId = alfa, Previsualizar = false }));
        calculo.GetProperty("lineas").EnumerateArray().Select(l => Texto(l, "codigo")).Should().Equal("A1");
    }

    [Fact]
    public async Task Un_fichero_y_las_variantes_las_llevan_bien()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var csv = "referencia;nombre;precio;iva;marca;fabricante;peso neto;peso bruto;alto;país de origen;código Intrastat\nX1;Uno;1;21;Orlando;Heinz;0,4;0,45;11;ES;20029031\nX2;Dos;2;21;ORLANDO;heinz;;;;;\nX3;Tres;3;21;;;;;;;";
        (await JsonAsync(await c.PostAsJsonAsync("/productos/importar", new { Contenido = csv, Previsualizar = true }))).GetProperty("errores").GetArrayLength().Should().Be(0);
        (await LeerAsync(c, "/marcas")).GetArrayLength().Should().Be(0, "previsualizar no guarda nada");
        await JsonAsync(await c.PostAsJsonAsync("/productos/importar", new { Contenido = csv, Previsualizar = false }));
        var marca = (await LeerAsync(c, "/marcas")).EnumerateArray().Should().ContainSingle().Subject;
        (Texto(marca, "nombre"), marca.GetProperty("articulos").GetInt32()).Should().Be(("Orlando", 2));
        (await LeerAsync(c, "/fabricantes")).EnumerateArray().Should().ContainSingle().Which.GetProperty("articulos").GetInt32().Should().Be(2);

        var x1 = (await LeerAsync(c, "/productos/buscar?texto=X1")).GetProperty("elementos")[0];
        (x1.GetProperty("pesoNeto").GetDecimal(), x1.GetProperty("pesoBruto").GetDecimal(), x1.GetProperty("alto").GetDecimal()).Should().Be((0.4m, 0.45m, 11m));
        (Texto(x1, "paisOrigen"), Texto(x1, "codigoIntrastat")).Should().Be(("ES", "20029031"));

        var padre = Id(await ArticuloAsync(c, "CAM", "Basic"));
        var talla = Id(await CrearAsync(c, $"/productos/{padre}/variantes", new { Atributos = new[] { new { Nombre = "Talla", Valor = "M" } } }));
        var otra = Id(await CrearAsync(c, $"/productos/{padre}/variantes", new { Atributos = new[] { new { Nombre = "Talla", Valor = "L" } } }));
        Texto(await LeerAsync(c, $"/productos/{talla}"), "marca").Should().Be("Basic");

        // Cambiar la de la plantilla la cambia en las variantes que llevaban la misma.
        await CambiarAsync(c, $"/productos/{otra}", new { Marca = "Especial" });
        await CambiarAsync(c, $"/productos/{padre}", new { Marca = "Premium" });
        Texto(await LeerAsync(c, $"/productos/{talla}"), "marca").Should().Be("Premium");
        Texto(await LeerAsync(c, $"/productos/{otra}"), "marca").Should().Be("Especial");
    }

    [Fact]
    public async Task Son_de_cada_grupo_y_sin_permiso_solo_se_leen()
    {
        var (a, empresa) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (b, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var marca = Id(await CrearAsync(a, "/marcas", new { Nombre = "Suya" }));
        (await LeerAsync(b, "/marcas")).GetArrayLength().Should().Be(0);
        (await b.GetAsync($"/marcas/{marca}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await b.PostAsJsonAsync("/marcas", new { Nombre = "Suya" })).StatusCode.Should().Be(HttpStatusCode.Created);

        var email = Ayudas.EmailUnico();
        var usuario = _fabrica.CreateClient();
        await usuario.PostAsJsonAsync("/auth/registro", new { Email = email, Nombre = "Consulta", Contrasena = "contrasena123" });
        (await a.PostAsJsonAsync("/usuarios/invitar", new { Email = email, Nombre = "Consulta", Rol = "solo_lectura" })).IsSuccessStatusCode.Should().BeTrue();
        var login = await (await usuario.PostAsJsonAsync("/auth/login", new { Email = email, Contrasena = "contrasena123" })).Content.ReadFromJsonAsync<TokenResp>();
        usuario.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login!.Token);
        var seleccion = await (await usuario.PostAsync(new Uri($"/empresas/{empresa}/seleccionar", UriKind.Relative), null)).Content.ReadFromJsonAsync<TokenResp>();
        usuario.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", seleccion!.Token);
        (await usuario.GetAsync("/marcas")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await usuario.PostAsJsonAsync("/marcas", new { Nombre = "Otra" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await usuario.DeleteAsync($"/marcas/{marca}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}
