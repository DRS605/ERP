using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Características de los artículos: tipos de dato, las que lleva cada familia, el valor de cada artículo con su histórico, las
/// variantes por combinación de valores y la búsqueda por ellas.
/// </summary>
public sealed class CaracteristicasCompletasTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public CaracteristicasCompletasTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage r, HttpStatusCode esperado = HttpStatusCode.OK)
    {
        var texto = await r.Content.ReadAsStringAsync();
        r.StatusCode.Should().Be(esperado, texto);
        return JsonDocument.Parse(texto).RootElement.Clone();
    }

    private static async Task<JsonElement> LeerAsync(HttpClient c, string ruta) => await JsonAsync(await c.GetAsync(new Uri(ruta, UriKind.Relative)));

    private static async Task<string> ErrorAsync(HttpResponseMessage r, HttpStatusCode estado, string codigo)
    {
        var problema = await JsonAsync(r, estado);
        problema.GetProperty("codigo").GetString().Should().Be(codigo);
        return problema.GetProperty("title").GetString()!;
    }

    private static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();

    private static string? Texto(JsonElement e, string campo) => e.GetProperty(campo) is { ValueKind: not JsonValueKind.Null } v ? v.ToString() : null;

    private static async Task<Guid> CaracteristicaAsync(HttpClient c, object datos) => Id(await JsonAsync(await c.PostAsJsonAsync("/caracteristicas", datos)));

    private static Task<Guid> ListaAsync(HttpClient c, string nombre, params string[] valores) => CaracteristicaAsync(c, new { Nombre = nombre, Valores = valores });

    private static async Task<Guid> ArticuloAsync(HttpClient c, string codigo, Guid? familia = null, string? nombre = null) =>
        Id(await JsonAsync(await c.PostAsJsonAsync("/productos", new { Referencia = codigo, Nombre = nombre ?? $"Artículo {codigo}", Tipo = "Bien", PrecioUnitario = 10m, PrecioCompra = 6m, CodigoIva = "IVA21", FamiliaId = familia }), HttpStatusCode.Created));

    private static async Task<Guid> FamiliaAsync(HttpClient c, string nombre, Guid? padre, params (Guid Id, bool Obligatoria)[] caracteristicas) =>
        Id(await JsonAsync(await c.PostAsJsonAsync("/familias", new { Nombre = nombre, PadreId = padre, Caracteristicas = caracteristicas.Select(x => new { CaracteristicaId = x.Id, x.Obligatoria }) }), HttpStatusCode.Created));

    private static Task<HttpResponseMessage> PonerAsync(HttpClient c, Guid articulo, string? desde, params (Guid Id, string? Valor)[] valores) =>
        c.PutAsJsonAsync($"/productos/{articulo}/caracteristicas", new { Desde = desde, Valores = valores.Select(v => new { CaracteristicaId = v.Id, v.Valor }) });

    private static async Task<List<JsonElement>> DelArticuloAsync(HttpClient c, Guid articulo) => (await LeerAsync(c, $"/productos/{articulo}/caracteristicas")).EnumerateArray().ToList();

    private static async Task<List<string>> BuscarAsync(HttpClient c, string filtro) =>
        (await LeerAsync(c, $"/productos/buscar?{filtro}")).GetProperty("elementos").EnumerateArray().Select(p => p.GetProperty("referencia").GetString()!).Order(StringComparer.Ordinal).ToList();

    private static Uri Ruta(string ruta) => new(ruta, UriKind.Relative);

    [Fact]
    public async Task Cada_tipo_guarda_su_definicion_y_solo_cambia_lo_que_se_envia()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var brix = await CaracteristicaAsync(c, new { Nombre = "Grados Brix", Tipo = "Numero", Unidad = "°Brix", Decimales = 1, Minimo = 5, Maximo = 20, Observaciones = "En recepción" });

        var cambiada = await JsonAsync(await c.PutAsJsonAsync($"/caracteristicas/{brix}", new { Maximo = 25 }));
        new[] { "nombre", "tipo", "unidad", "decimales", "maximo", "observaciones", "activa", "articulos", "familias" }.Select(x => Texto(cambiada, x))
            .Should().Equal("Grados Brix", "Numero", "°Brix", "1", "25", "En recepción", "True", "0", "0");

        (await ErrorAsync(await c.PostAsJsonAsync("/caracteristicas", new { Nombre = "GRADOS BRÍX" }), HttpStatusCode.Conflict, "caracteristica.nombre_duplicado"))
            .Should().Be("Ya hay una característica «Grados Brix».");
        await ErrorAsync(await c.PutAsJsonAsync($"/caracteristicas/{brix}", new { Minimo = 30 }), HttpStatusCode.BadRequest, "caracteristica.limites_no_validos");
        await ErrorAsync(await c.PutAsJsonAsync($"/caracteristicas/{Guid.NewGuid()}", new { Minimo = 30 }), HttpStatusCode.NotFound, "caracteristica.no_encontrada");
    }

    [Fact]
    public async Task Los_articulos_llevan_las_de_su_familia_en_orden_y_las_obligatorias_no_pueden_faltar()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var variedad = await ListaAsync(c, "Variedad", "Navelina", "Lane Late");
        var calibre = await CaracteristicaAsync(c, new { Nombre = "Calibre", Tipo = "Numero", Unidad = "mm", Decimales = 0 });
        var ecologico = await CaracteristicaAsync(c, new { Nombre = "Ecológico", Tipo = "SiNo" });
        var notas = await CaracteristicaAsync(c, new { Nombre = "Notas de cata", Tipo = "Texto" });
        var fruta = await FamiliaAsync(c, "Fruta", null, (variedad, true), (ecologico, false));
        var citricos = await FamiliaAsync(c, "Cítricos", fruta, (calibre, false));

        var familia = await LeerAsync(c, $"/familias/{citricos}");
        familia.GetProperty("caracteristicas").EnumerateArray().Select(x => x.GetProperty("caracteristicaId").GetGuid()).Should().Equal(calibre);
        familia.GetProperty("caracteristicasEfectivas").EnumerateArray().Select(x => (x.GetProperty("caracteristicaId").GetGuid(), x.GetProperty("familiaId").GetGuid()))
            .Should().Equal((variedad, fruta), (ecologico, fruta), (calibre, citricos));

        var naranja = await ArticuloAsync(c, "NAR", citricos);
        (await DelArticuloAsync(c, naranja)).Select(x => (Texto(x, "nombre"), Texto(x, "origen"), Texto(x, "obligatoria"), Texto(x, "valor")))
            .Should().Equal(("Variedad", "Familia", "True", null), ("Ecológico", "Familia", "False", null), ("Calibre", "Familia", "False", null));

        (await ErrorAsync(await PonerAsync(c, naranja, null, (calibre, "72")), HttpStatusCode.BadRequest, "caracteristica.obligatoria")).Should().Be("Falta «Variedad»: es obligatoria en su familia.");
        await JsonAsync(await PonerAsync(c, naranja, null, (calibre, "72"), (variedad, "lane late"), (ecologico, "si"), (notas, "Dulce")));
        (await DelArticuloAsync(c, naranja)).Select(x => (Texto(x, "nombre"), Texto(x, "texto"), Texto(x, "origen")))
            .Should().Equal(("Variedad", "Lane Late", "Familia"), ("Ecológico", "Sí", "Familia"), ("Calibre", "72 mm", "Familia"), ("Notas de cata", "Dulce", "Articulo"));

        // De baja, no se exige ni sale en los artículos que no la tienen; el que la tiene la conserva.
        await JsonAsync(await c.PostAsync(Ruta($"/caracteristicas/{variedad}/baja"), null));
        var otra = await ArticuloAsync(c, "MAN", citricos);
        (await DelArticuloAsync(c, otra)).Select(x => Texto(x, "nombre")).Should().Equal("Ecológico", "Calibre");
        await JsonAsync(await PonerAsync(c, otra, null, (calibre, "60")));
        await ErrorAsync(await PonerAsync(c, otra, null, (variedad, "Navelina")), HttpStatusCode.BadRequest, "caracteristica.de_baja");
        (await DelArticuloAsync(c, naranja)).Select(x => Texto(x, "nombre")).Should().StartWith("Variedad");

        // Y no se añade a otra familia, aunque la que ya la tenía se puede seguir guardando.
        await ErrorAsync(await c.PostAsJsonAsync("/familias", new { Nombre = "Hortaliza", Caracteristicas = new[] { new { CaracteristicaId = variedad } } }), HttpStatusCode.BadRequest, "familia.caracteristica_de_baja");
        await JsonAsync(await c.PutAsJsonAsync($"/familias/{fruta}", new { Observaciones = "Fresca" }));
        (await LeerAsync(c, $"/familias/{fruta}")).GetProperty("caracteristicas").GetArrayLength().Should().Be(2);
    }

    [Fact]
    public async Task El_valor_cambia_desde_una_fecha_y_el_anterior_queda_en_el_historico()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var certificado = await ListaAsync(c, "Certificado", "GlobalGAP", "Ecológico");
        var articulo = await ArticuloAsync(c, "TOM");

        await JsonAsync(await PonerAsync(c, articulo, "2024-01-01", (certificado, "GlobalGAP")));
        await JsonAsync(await PonerAsync(c, articulo, "2025-06-01", (certificado, "GlobalGAP")));   // El que ya valía: no añade nada.
        await JsonAsync(await PonerAsync(c, articulo, "2026-02-01", (certificado, "Ecológico")));
        await JsonAsync(await PonerAsync(c, articulo, "2199-01-01", (certificado, null)));

        var fila = (await DelArticuloAsync(c, articulo)).Single();
        (Texto(fila, "valor"), Texto(fila, "desde")).Should().Be(("Ecológico", "2026-02-01"));
        fila.GetProperty("historico").EnumerateArray().Select(h => (Texto(h, "desde"), Texto(h, "valor")))
            .Should().Equal(("2199-01-01", null), ("2026-02-01", "Ecológico"), ("2024-01-01", "GlobalGAP"));

        // El histórico se corrige entero.
        var ruta = $"/productos/{articulo}/caracteristicas/{certificado}";
        await ErrorAsync(await c.PutAsJsonAsync(ruta, new { Valores = new[] { new { Desde = "2025-01-01", Valor = "GlobalGAP" }, new { Desde = "2025-01-01", Valor = "Ecológico" } } }), HttpStatusCode.BadRequest, "caracteristica.fecha_repetida");
        await ErrorAsync(await c.PutAsJsonAsync(ruta, new { Valores = new[] { new { Desde = "2025-01-01", Valor = "Demeter" } } }), HttpStatusCode.BadRequest, "caracteristica.valor_no_admitido");
        await JsonAsync(await c.PutAsJsonAsync(ruta, new { Valores = new[] { new { Desde = "2025-01-01", Valor = "GlobalGAP" }, new { Desde = "2023-01-01", Valor = "Ecológico" } } }));
        fila = (await DelArticuloAsync(c, articulo)).Single();
        Texto(fila, "valor").Should().Be("GlobalGAP");
        fila.GetProperty("historico").GetArrayLength().Should().Be(2);

        await JsonAsync(await c.PutAsJsonAsync(ruta, new { Valores = Array.Empty<object>() }));
        (await DelArticuloAsync(c, articulo)).Should().BeEmpty();

        // Poner y quitar el mismo día no deja rastro.
        await JsonAsync(await PonerAsync(c, articulo, null, (certificado, "Ecológico")));
        await JsonAsync(await PonerAsync(c, articulo, null, (certificado, "")));
        (await DelArticuloAsync(c, articulo)).Should().BeEmpty();
    }

    [Fact]
    public async Task Con_valores_en_uso_no_cambia_de_tipo_ni_los_pierde_y_un_valor_se_cambia_en_todos_los_articulos()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var color = await ListaAsync(c, "Color", "Rjo", "Verde", "Azul");
        var suelto = await ArticuloAsync(c, "CIN");
        await JsonAsync(await PonerAsync(c, suelto, "2024-01-01", (color, "Rjo")));
        await JsonAsync(await PonerAsync(c, suelto, "2025-01-01", (color, "Verde")));
        var camiseta = await ArticuloAsync(c, "CAM", nombre: "Camiseta");
        await JsonAsync(await c.PostAsJsonAsync($"/productos/{camiseta}/variantes/combinar", new { Ejes = new[] { new { CaracteristicaId = color, Valores = new[] { "Rjo", "Azul" } } } }));

        await ErrorAsync(await c.PutAsJsonAsync($"/caracteristicas/{color}", new { Tipo = "Texto" }), HttpStatusCode.Conflict, "caracteristica.tipo_en_uso");
        (await ErrorAsync(await c.PutAsJsonAsync($"/caracteristicas/{color}", new { Valores = new[] { "Verde", "Azul" } }), HttpStatusCode.Conflict, "caracteristica.valor_en_uso"))
            .Should().Be("«Rjo» no se puede eliminar: lo tienen o lo han tenido 2 artículos. Cámbialo por otro valor.");

        var cambio = await JsonAsync(await c.PostAsJsonAsync($"/caracteristicas/{color}/valores/cambiar", new { De = "rjo", A = "Rojo" }));
        (Texto(cambio, "valor"), Texto(cambio, "articulos")).Should().Be(("Rojo", "2"));
        cambio.GetProperty("caracteristica").GetProperty("valores").EnumerateArray().Select(v => v.GetString()).Should().Equal("Rojo", "Verde", "Azul");
        (await DelArticuloAsync(c, suelto)).Single().GetProperty("historico").EnumerateArray().Select(h => Texto(h, "valor")).Should().Equal("Verde", "Rojo");
        (await LeerAsync(c, $"/productos/{camiseta}/variantes")).EnumerateArray().Select(v => (Texto(v, "nombre"), Texto(v, "variante")))
            .Should().BeEquivalentTo([("Camiseta Rojo", "Rojo"), ("Camiseta Azul", "Azul")]);

        // Unir dos valores no puede dejar dos variantes iguales.
        await ErrorAsync(await c.PostAsJsonAsync($"/caracteristicas/{color}/valores/cambiar", new { De = "Rojo", A = "Azul" }), HttpStatusCode.Conflict, "variante.repetida");
        (await LeerAsync(c, $"/caracteristicas/{color}")).GetProperty("valores").GetArrayLength().Should().Be(3);

        // El nombre nuevo de la característica llega a las variantes.
        await JsonAsync(await c.PutAsJsonAsync($"/caracteristicas/{color}", new { Nombre = "Tono" }));
        (await LeerAsync(c, $"/productos/{camiseta}/variantes")).EnumerateArray().SelectMany(v => v.GetProperty("atributos").EnumerateArray()).Select(a => Texto(a, "nombre")).Should().AllBe("Tono");
    }

    [Fact]
    public async Task Las_variantes_salen_del_catalogo_y_se_crean_todas_las_combinaciones_que_faltan()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var talla = await ListaAsync(c, "Talla", "S", "M", "L");
        var color = await ListaAsync(c, "Color", "Rojo", "Azul");
        var material = await ListaAsync(c, "Material", "Algodón");
        var peso = await CaracteristicaAsync(c, new { Nombre = "Gramaje", Tipo = "Numero" });
        var camiseta = await ArticuloAsync(c, "CAM", await FamiliaAsync(c, "Textil", null, (talla, true), (material, true)), "Camiseta");
        await JsonAsync(await PonerAsync(c, camiseta, "2025-01-01", (material, "Algodón"), (talla, "M")));

        var una = await JsonAsync(await c.PostAsJsonAsync($"/productos/{camiseta}/variantes", new { Atributos = new object[] { new { Nombre = "TALLA", Valor = "m" }, new { CaracteristicaId = color, Valor = "Rojo" } } }), HttpStatusCode.Created);
        (Texto(una, "referencia"), Texto(una, "nombre"), Texto(una, "variante")).Should().Be(("CAM-0001", "Camiseta M / Rojo", "M · Rojo"));

        var rutaVariantes = $"/productos/{camiseta}/variantes";
        foreach (var (atributos, estado, codigo) in new (object[], HttpStatusCode, string)[]
        {
            ([new { Nombre = "Color", Valor = "Rojo" }, new { Nombre = "Talla", Valor = "M" }], HttpStatusCode.Conflict, "variante.repetida"),
            ([new { Nombre = "Talla", Valor = "XXL" }], HttpStatusCode.BadRequest, "caracteristica.valor_no_admitido"),
            ([new { Nombre = "Talla", Valor = "S" }, new { CaracteristicaId = talla, Valor = "M" }], HttpStatusCode.BadRequest, "variante.atributo_repetido"),
            ([new { CaracteristicaId = peso, Valor = "180" }], HttpStatusCode.BadRequest, "variante.no_es_lista"),
        })
        {
            await ErrorAsync(await c.PostAsJsonAsync(rutaVariantes, new { Atributos = atributos }), estado, codigo);
        }

        var ejes = new[] { new { CaracteristicaId = talla, Valores = new[] { "S", "M", "L" } }, new { CaracteristicaId = color, Valores = new[] { "Rojo", "Azul" } } };
        var creadas = await JsonAsync(await c.PostAsJsonAsync($"{rutaVariantes}/combinar", new { Ejes = ejes, PrecioUnitario = 12m }));
        creadas.GetProperty("creadas").EnumerateArray().Select(v => (Texto(v, "referencia"), Texto(v, "variante"), v.GetProperty("precioUnitario").GetDecimal())).Should().Equal(
            ("CAM-0002", "S · Rojo", 12m), ("CAM-0003", "S · Azul", 12m), ("CAM-0004", "M · Azul", 12m), ("CAM-0005", "L · Rojo", 12m), ("CAM-0006", "L · Azul", 12m));
        creadas.GetProperty("yaExistian").EnumerateArray().Select(x => x.GetString()).Should().Equal("M · Rojo");
        // En el orden de los valores de la lista, no en el alfabético.
        (await LeerAsync(c, rutaVariantes)).EnumerateArray().Select(v => Texto(v, "variante")).Should().Equal("S · Rojo", "S · Azul", "M · Rojo", "M · Azul", "L · Rojo", "L · Azul");
        await ErrorAsync(await c.PostAsJsonAsync($"{rutaVariantes}/combinar", new { Ejes = Array.Empty<object>() }), HttpStatusCode.BadRequest, "variante.sin_atributos");

        // La variante hereda el material y se distingue por lo demás; en la plantilla, talla y color son de cada variante.
        (await DelArticuloAsync(c, Id(una))).Select(x => (Texto(x, "nombre"), Texto(x, "origen"), Texto(x, "texto")))
            .Should().Equal(("Talla", "Variante", "M"), ("Color", "Variante", "Rojo"), ("Material", "Familia", "Algodón"));
        (await DelArticuloAsync(c, camiseta)).Select(x => (Texto(x, "nombre"), Texto(x, "origen"))).Should().Equal(("Material", "Familia"), ("Color", "Plantilla"), ("Talla", "Plantilla"));
        await ErrorAsync(await PonerAsync(c, Id(una), null, (talla, "L")), HttpStatusCode.BadRequest, "caracteristica.de_variante");
        await ErrorAsync(await PonerAsync(c, camiseta, null, (color, "Azul")), HttpStatusCode.BadRequest, "caracteristica.de_variantes");

        // Un atributo que no está en el catálogo lo da de alta, abierto a valores nuevos.
        var taza = await ArticuloAsync(c, "TAZ", nombre: "Taza");
        await JsonAsync(await c.PostAsJsonAsync($"/productos/{taza}/variantes", new { Atributos = new[] { new { Nombre = "Capacidad", Valor = "33 cl" } } }), HttpStatusCode.Created);
        await JsonAsync(await c.PostAsJsonAsync($"/productos/{taza}/variantes", new { Atributos = new[] { new { Nombre = "capacidad", Valor = "50 cl" } } }), HttpStatusCode.Created);
        var capacidad = (await LeerAsync(c, "/caracteristicas")).EnumerateArray().Single(x => Texto(x, "nombre") == "Capacidad");
        capacidad.GetProperty("valores").EnumerateArray().Select(v => v.GetString()).Should().Equal("33 cl", "50 cl");
        (Texto(capacidad, "admiteValoresNuevos"), Texto(capacidad, "articulos")).Should().Be(("True", "2"));
    }

    [Fact]
    public async Task Se_buscan_articulos_por_sus_caracteristicas_de_hoy_y_por_lo_que_distingue_a_sus_variantes()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var color = await ListaAsync(c, "Color", "Rojo", "Azul");
        var calibre = await CaracteristicaAsync(c, new { Nombre = "Calibre", Tipo = "Numero", Decimales = 1 });
        var notas = await CaracteristicaAsync(c, new { Nombre = "Notas", Tipo = "Texto" });
        var cosecha = await CaracteristicaAsync(c, new { Nombre = "Cosecha", Tipo = "Fecha" });
        var (a, b, d) = (await ArticuloAsync(c, "A"), await ArticuloAsync(c, "B"), await ArticuloAsync(c, "D"));
        await JsonAsync(await PonerAsync(c, a, "2025-01-01", (color, "Rojo"), (calibre, "9,5"), (notas, "Muy dulce"), (cosecha, "15/10/2025")));
        await JsonAsync(await PonerAsync(c, b, "2025-01-01", (color, "Rojo"), (calibre, "10")));
        await JsonAsync(await PonerAsync(c, b, "2025-06-01", (color, "Azul"), (cosecha, "2026-01-02")));
        await JsonAsync(await c.PostAsJsonAsync($"/productos/{d}/variantes/combinar", new { Ejes = new[] { new { CaracteristicaId = color, Valores = new[] { "Rojo", "Azul" } } } }));

        (await BuscarAsync(c, $"caracteristica={color}:rojo")).Should().Equal("A", "D-0001");
        (await BuscarAsync(c, $"caracteristica={color}")).Should().Equal("A", "B", "D-0001", "D-0002");
        (await BuscarAsync(c, $"caracteristica={color}:Azul&caracteristica={calibre}:10")).Should().Equal("B");
        (await BuscarAsync(c, $"caracteristica={calibre}:9,5..20")).Should().Equal("A", "B");
        (await BuscarAsync(c, $"caracteristica={calibre}:..9,75")).Should().Equal("A");
        (await BuscarAsync(c, $"caracteristica={notas}:DULCE")).Should().Equal("A");
        (await BuscarAsync(c, $"caracteristica={cosecha}:01/11/2025..")).Should().Equal("B");
        await ErrorAsync(await c.GetAsync(Ruta($"/productos/buscar?caracteristica={color}:Verde")), HttpStatusCode.BadRequest, "caracteristica.valor_no_admitido");
        await ErrorAsync(await c.GetAsync(Ruta("/productos/buscar?caracteristica=color")), HttpStatusCode.NotFound, "caracteristica.no_encontrada");

        (await LeerAsync(c, $"/caracteristicas/{color}/articulos")).EnumerateArray().Select(x => (Texto(x, "referencia"), Texto(x, "texto"), Texto(x, "desde")))
            .Should().Equal(("A", "Rojo", "2025-01-01"), ("B", "Azul", "2025-06-01"), ("D-0002", "Azul", null), ("D-0001", "Rojo", null));
        var uso = await LeerAsync(c, $"/caracteristicas/{color}/uso");
        (Texto(uso, "articulos"), uso.GetProperty("valores").EnumerateArray().Select(v => $"{Texto(v, "valor")} {Texto(v, "articulos")}").Aggregate((x, y) => $"{x}, {y}")).Should().Be(("4", "Rojo 3, Azul 2"));
    }

    [Fact]
    public async Task Solo_se_elimina_la_que_no_se_usa_y_los_valores_se_van_con_el_articulo()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var marca = await ListaAsync(c, "Marca", "Sol");
        var familia = await FamiliaAsync(c, "Conservas", null, (marca, false));
        (await ErrorAsync(await c.DeleteAsync(Ruta($"/caracteristicas/{marca}")), HttpStatusCode.Conflict, "caracteristica.en_uso")).Should().Contain("Conservas");
        await JsonAsync(await c.PutAsJsonAsync($"/familias/{familia}", new { Caracteristicas = Array.Empty<object>() }));

        var articulo = await ArticuloAsync(c, "ATU");
        await JsonAsync(await PonerAsync(c, articulo, null, (marca, "Sol")));
        (await ErrorAsync(await c.DeleteAsync(Ruta($"/caracteristicas/{marca}")), HttpStatusCode.Conflict, "caracteristica.en_uso")).Should().Contain("1 artículo");

        await JsonAsync(await c.DeleteAsync(Ruta($"/productos/{articulo}")));
        (await c.DeleteAsync(Ruta($"/caracteristicas/{marca}"))).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await LeerAsync(c, "/caracteristicas")).GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task Otro_grupo_no_ve_ni_toca_los_valores()
    {
        var (a, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var color = await ListaAsync(a, "Color", "Rojo");
        var articulo = await ArticuloAsync(a, "A");
        await JsonAsync(await PonerAsync(a, articulo, null, (color, "Rojo")));

        var (b, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await ErrorAsync(await b.GetAsync(Ruta($"/caracteristicas/{color}")), HttpStatusCode.NotFound, "caracteristica.no_encontrada");
        await ErrorAsync(await b.GetAsync(Ruta($"/productos/{articulo}/caracteristicas")), HttpStatusCode.NotFound, "producto.no_encontrado");
        await ErrorAsync(await PonerAsync(b, await ArticuloAsync(b, "B"), null, (color, "Rojo")), HttpStatusCode.NotFound, "caracteristica.no_encontrada");
        await ErrorAsync(await b.PostAsJsonAsync("/familias", new { Nombre = "X", Caracteristicas = new[] { new { CaracteristicaId = color } } }), HttpStatusCode.BadRequest, "familia.caracteristica_desconocida");
    }
}
