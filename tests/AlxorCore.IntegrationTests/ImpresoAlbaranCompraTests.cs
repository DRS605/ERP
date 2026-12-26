using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using FluentAssertions;
using UglyToad.PdfPig;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// C3: el albarán de compra en papel, valorado o sin precios para el almacén, con los lotes y el pedido de cada línea y con el diseño que se le haya asignado; y con qué se empieza uno
/// nuevo desde los pedidos de un proveedor.
/// </summary>
public sealed class ImpresoAlbaranCompraTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public ImpresoAlbaranCompraTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    // ------------------------------------------------------------------------- Ayudas

    private static async Task<JsonElement> JsonAsync(Task<HttpResponseMessage> peticion, HttpStatusCode estado = HttpStatusCode.OK)
    {
        var r = await peticion;
        var texto = await r.Content.ReadAsStringAsync();
        r.StatusCode.Should().Be(estado, "{0}", texto);
        return texto.Length == 0 ? default : JsonSerializer.Deserialize<JsonElement>(texto);
    }

    private static async Task HechoAsync(Task<HttpResponseMessage> peticion)
    {
        var r = await peticion;
        r.IsSuccessStatusCode.Should().BeTrue("{0}", await r.Content.ReadAsStringAsync());
    }

    private static Task<JsonElement> CrearAsync(HttpClient c, string ruta, object datos) => JsonAsync(c.PostAsJsonAsync(ruta, datos), HttpStatusCode.Created);

    private static async Task<string> RechazoAsync(Task<HttpResponseMessage> peticion, HttpStatusCode estado) => (await JsonAsync(peticion, estado)).GetProperty("codigo").GetString()!;

    private static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();

    private static string Compactar(string texto) => new(texto.Where(ch => !char.IsWhiteSpace(ch)).ToArray());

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

    private static void Lleva(string papel, params string[] textos) => textos.Should().OnlyContain(t => papel.Contains(Compactar(t), StringComparison.Ordinal), "el papel dice: {0}", papel);

    private static void NoLleva(string papel, params string[] textos) => textos.Should().NotContain(t => papel.Contains(Compactar(t), StringComparison.Ordinal), "el papel dice: {0}", papel);

    private static async Task<Guid> ProveedorAsync(HttpClient c, string nombre = "Semillas del Sur SL") => Id(await CrearAsync(c, "/proveedores", new
    {
        Nombre = nombre, NifFiscal = Ayudas.GenerarNif(), Calle = "Carretera de Málaga 7", CodigoPostal = "04740", Poblacion = "Roquetas de Mar", Provincia = "Almería", Pais = "ES",
    }));

    private static Task<JsonElement> PedidoAsync(HttpClient c, Guid proveedor, object cabecera, params object[] lineas)
    {
        var datos = JsonSerializer.SerializeToNode(cabecera)!.AsObject();
        datos["ProveedorId"] = proveedor;
        datos["Confirmar"] = true;
        datos["Lineas"] = JsonSerializer.SerializeToNode(lineas);
        return CrearAsync(c, "/compras/pedidos", datos);
    }

    private static Guid Linea(JsonElement documento, int n = 0) => Id(documento.GetProperty("lineas")[n]);

    private static object Bandejas => new { Descripcion = "Bandejas", Cantidad = 100m, PrecioUnitario = 0.35m, CodigoIva = "IVA21", ReferenciaProveedor = "BJ-7" };

    private static async Task<JsonElement> DirectoAsync(HttpClient c, Guid proveedor) => await CrearAsync(c, "/compras/albaranes",
        new { ProveedorId = proveedor, Referencia = "ALB-9", Lineas = new[] { new { Descripcion = "Bandejas", Cantidad = 100m, PrecioUnitario = 0.35m, CodigoIva = "IVA21" } } });

    // ------------------------------------------------------------------------- El papel

    [Fact]
    public async Task Lleva_lo_de_cada_pedido_con_sus_lotes_valorado_o_sin_precios()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var proveedor = await ProveedorAsync(c);
        var tomate = Id(await CrearAsync(c, "/productos", new { Nombre = "Semilla de tomate", Tipo = "Bien", ControlarStock = true, Unidad = "sobre", PrecioCompra = 2m, PrecioVenta = 4m, CodigoIva = "IVA10", Seguimiento = "Lote" }));
        var uno = await PedidoAsync(c, proveedor, new { }, new { ProductoId = tomate, Cantidad = 30m, PrecioUnitario = 2.5m, CodigoIva = "IVA10" });
        var dos = await PedidoAsync(c, proveedor, new { }, Bandejas);
        var caduca = Ayudas.Hoy.AddMonths(9);
        var albaran = await CrearAsync(c, "/compras/albaranes", new
        {
            ProveedorId = proveedor, Referencia = "ALB-551", Matricula = "4821 LKM", Bultos = 7, Observaciones = "Una caja abierta.",
            Lineas = new object[]
            {
                new { LineaPedidoId = Linea(uno), Cantidad = 30m, Lotes = new object[] { new { Codigo = "T-1", Cantidad = 18m, Caducidad = caduca }, new { Codigo = "T-2", Cantidad = 12m, Caducidad = caduca } } },
                new { LineaPedidoId = Linea(dos), Cantidad = 60m }, new { Descripcion = "Expositor", Cantidad = 1m, SinPrecio = true, CodigoIva = "IVA21" },
            },
            Conceptos = new[] { new { Concepto = "Portes", Valor = 12m, CodigoIva = "IVA21" } },
        });
        var numero = albaran.GetProperty("numeroCompleto").GetString()!;
        string[] siempre = ["Albarán de compra", numero, "Semillas del Sur SL", "04740 Roquetas de Mar", "ALB-551", "4821 LKM", $"Pedido {uno.GetProperty("numeroCompleto").GetString()}", $"Pedido {dos.GetProperty("numeroCompleto").GetString()}",
            "Semilla de tomate", "Lote T-1: 18", "Lote T-2: 12", caduca.ToString("dd/MM/yyyy"), "30 sobre", "BJ-7", "Una caja abierta.", "Recibido por"];

        var valorado = await PdfAsync(c, $"/compras/albaranes/{Id(albaran)}/pdf");
        // 75 + 21 + 12 = 108, con 7,50 y 6,93 de impuestos.
        Lleva(valorado, [.. siempre, "2,50", "75,00", "21,00", "Portes", "12,00", "108,00", "122,43"]);
        var almacen = await PdfAsync(c, $"/compras/albaranes/{Id(albaran)}/pdf?valorado=false");
        Lleva(almacen, siempre);
        NoLleva(almacen, "75,00", "108,00", "122,43", "Portes", "Transferencia");
        Lleva(await PdfAsync(c, $"/compras/albaranes/{Id(albaran)}/pdf?idioma=en"), "Goods received note", numero, "Batch T-1: 18", "Expiry date");
        (await RechazoAsync(c.GetAsync($"/compras/albaranes/{Id(albaran)}/pdf?idioma=xx"), HttpStatusCode.BadRequest)).Should().NotBeNullOrEmpty();

        // Anulado se puede sacar en papel, y lo dice con su motivo.
        await JsonAsync(c.PostAsJsonAsync($"/compras/albaranes/{Id(albaran)}/anular", new { Motivo = "Mercancía equivocada" }));
        Lleva(await PdfAsync(c, $"/compras/albaranes/{Id(albaran)}/pdf"), "ANULADO", "Mercancía equivocada", numero);
    }

    [Fact]
    public async Task Lleva_el_transporte_internacional_y_el_origen_de_la_mercancia()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var proveedor = Id(await CrearAsync(c, "/proveedores", new { Nombre = "Emballages du Midi SARL", Pais = "FR", NifIva = "FR40303265045", RegimenIva = "Intracomunitario", Idioma = "fr" }));
        var film = Id(await CrearAsync(c, "/productos", new { Nombre = "Film", Tipo = "Bien", ControlarStock = true, Unidad = "bobina", PrecioCompra = 90m, PrecioVenta = 120m, CodigoIva = "IVA21", PaisOrigen = "IT" }));
        object Datos(object? internacional, string? origen) => new
        {
            ProveedorId = proveedor, Referencia = "BL-77", Internacional = internacional, Lineas = new object[] { new { ProductoId = film, Cantidad = 5m, PrecioUnitario = 90m, PaisOrigen = origen }, new { Descripcion = "Palés", Cantidad = 2m, PrecioUnitario = 4m } },
        };

        var r = await c.PostAsJsonAsync("/compras/albaranes", Datos(new { Modo = "1", Contenedor = "csqu 305438-3; TGHU1234560", Precinto = "SL-9", Medio = "MSC Aurora", Conocimiento = "BL-2026-88", LugarCarga = "Marsella", LugarDescarga = "Algeciras", PaisExpedicion = "ma" }, "tn"));
        r.StatusCode.Should().Be(HttpStatusCode.Created, "{0}", await r.Content.ReadAsStringAsync());
        Uri.UnescapeDataString(string.Join('|', r.Headers.GetValues("X-Avisos"))).Should().Contain("TGHU1234560").And.NotContain("CSQU3054383", "su dígito de control es el que le corresponde");
        var albaran = await JsonAsync(c.GetAsync($"/compras/albaranes/{Id(JsonSerializer.Deserialize<JsonElement>(await r.Content.ReadAsStringAsync()))}"));
        var suyo = albaran.GetProperty("internacional");
        (suyo.GetProperty("modo").GetString(), suyo.GetProperty("contenedor").GetString(), suyo.GetProperty("paisExpedicion").GetString(), suyo.GetProperty("naturaleza").GetString()).Should().Be(("1", "CSQU3054383, TGHU1234560", "MA", null));
        albaran.GetProperty("lineas").EnumerateArray().Select(l => l.GetProperty("paisOrigen").GetString()).Should().Equal("TN", null);

        var ruta = $"/compras/albaranes/{Id(albaran)}";
        Lleva(await PdfAsync(c, $"{ruta}/pdf"), "Marítimo", "CSQU3054383, TGHU1234560", "SL-9", "MSC Aurora", "BL-2026-88", "Marsella", "Algeciras", "Marruecos", "País de origen: Túnez");
        Lleva(await PdfAsync(c, $"{ruta}/pdf?idioma=fr"), "Conteneur", "Maritime", "Lieu de chargement", "Maroc", "Pays d'origine : Tunisie");
        foreach (var busqueda in new[] { "CSQU3054383", "BL-2026-88" })
        {
            (await JsonAsync(c.GetAsync($"/compras/albaranes?texto={busqueda}"))).GetRawText().Should().Contain(albaran.GetProperty("numeroCompleto").GetString()!);
        }

        // Lo que no vale se rechaza, y lo que se quita desaparece.
        (await RechazoAsync(c.PutAsJsonAsync(ruta, Datos(new { Modo = "6" }, null)), HttpStatusCode.BadRequest)).Should().Be("albaran.modo_transporte");
        (await RechazoAsync(c.PutAsJsonAsync(ruta, Datos(new { Naturaleza = "13" }, null)), HttpStatusCode.BadRequest)).Should().Be("albaran.naturaleza");
        (await RechazoAsync(c.PutAsJsonAsync(ruta, Datos(new { PaisExpedicion = "ZZ" }, null)), HttpStatusCode.BadRequest)).Should().Be("albaran.pais");
        (await RechazoAsync(c.PutAsJsonAsync(ruta, Datos(null, "Italia")), HttpStatusCode.BadRequest)).Should().Be("albaran.pais");
        var sinEl = await JsonAsync(c.PutAsJsonAsync(ruta, Datos(null, "")));
        sinEl.GetProperty("internacional").ValueKind.Should().Be(JsonValueKind.Null);
        NoLleva(await PdfAsync(c, $"{ruta}/pdf"), "Marítimo", "MSC Aurora", "Túnez", "Contenedor");
    }

    [Fact]
    public async Task Varios_en_un_solo_pdf_y_ninguno_de_otra_empresa()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (uno, dos) = (Id(await DirectoAsync(c, await ProveedorAsync(c))), Id(await DirectoAsync(c, await ProveedorAsync(c, "Plásticos Marín SL"))));
        var r = await c.PostAsJsonAsync("/compras/albaranes/impresion", new { Ids = new[] { dos, uno, dos }, Valorado = false });
        var papel = Texto(await r.Content.ReadAsByteArrayAsync());
        papel.IndexOf("PlásticosMarín", StringComparison.Ordinal).Should().BeInRange(0, papel.IndexOf("SemillasdelSur", StringComparison.Ordinal));
        NoLleva(papel, "35,00");
        var valorados = await c.PostAsJsonAsync("/compras/albaranes/impresion", new { Ids = new[] { uno } });
        Lleva(Texto(await valorados.Content.ReadAsByteArrayAsync()), "35,00");
        (await RechazoAsync(c.PostAsJsonAsync("/compras/albaranes/impresion", new { Ids = Array.Empty<Guid>() }), HttpStatusCode.BadRequest)).Should().Be("albaran.cuantos_imprimir");

        var (otra, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await RechazoAsync(otra.GetAsync($"/compras/albaranes/{uno}/pdf"), HttpStatusCode.NotFound)).Should().Be("albaran.no_encontrado");
        (await RechazoAsync(otra.PostAsJsonAsync("/compras/albaranes/impresion", new { Ids = new[] { uno } }), HttpStatusCode.NotFound)).Should().Be("albaran.no_encontrado");
    }

    [Fact]
    public async Task Se_disena_y_se_asigna_a_todos_o_a_un_proveedor()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (suyo, otro) = (await ProveedorAsync(c), await ProveedorAsync(c, "Plásticos Marín SL"));
        var (albaran, deOtro) = (Id(await DirectoAsync(c, suyo)), Id(await DirectoAsync(c, otro)));
        var definicion = await JsonAsync(c.GetAsync("/disenos-impresos/definicion/AlbaranCompra"));
        async Task<Guid> AltaAsync(string nombre, string texto)
        {
            var contenido = JsonNode.Parse(definicion.GetProperty("estandar").GetRawText())!.AsObject();
            contenido["cuerpo"]!.AsArray().Insert(0, JsonSerializer.SerializeToNode(new { Columnas = new[] { new { Elementos = new[] { new { Id = "propio", Tipo = "Texto", Texto = texto } } } } },
                new JsonSerializerOptions(JsonSerializerDefaults.Web)));
            var alta = await CrearAsync(c, "/disenos-impresos", new { Tipo = "AlbaranCompra", Nombre = nombre, Contenido = contenido });
            alta.GetProperty("datos").GetProperty("correcto").GetBoolean().Should().BeTrue("{0}", alta.GetProperty("reparos").GetRawText());
            return Id(alta.GetProperty("datos"));
        }

        var (general, propio) = (await AltaAsync("General", "Entrada de mercancía"), await AltaAsync("Semillas", "Control de semillas de {Referencia}"));
        await HechoAsync(c.PutAsJsonAsync("/disenos-impresos/asignaciones", new { Tipo = "AlbaranCompra", DisenoId = general }));
        await HechoAsync(c.PutAsJsonAsync("/disenos-impresos/asignaciones", new { Tipo = "AlbaranCompra", ProveedorId = suyo, DisenoId = propio }));
        Lleva(await PdfAsync(c, $"/compras/albaranes/{albaran}/pdf"), "Control de semillas de ALB-9");
        Lleva(await PdfAsync(c, $"/compras/albaranes/{deOtro}/pdf"), "Entrada de mercancía");
        NoLleva(await PdfAsync(c, $"/compras/albaranes/{albaran}/pdf?diseno=estandar"), "Control de semillas", "Entrada de mercancía");

        // La vista previa del diseñador, con un ejemplo o con uno de verdad.
        foreach (var documento in new Guid?[] { null, albaran })
        {
            var vista = await JsonAsync(c.PostAsJsonAsync("/disenos-impresos/vista-previa", new { Tipo = "AlbaranCompra", Contenido = JsonNode.Parse(definicion.GetProperty("estandar").GetRawText()), DocumentoId = documento }));
            vista.GetProperty("esEjemplo").GetBoolean().Should().Be(documento is null);
            vista.GetProperty("paginas").GetArrayLength().Should().BePositive();
        }
    }

    // ------------------------------------------------------------------------- Con qué se empieza

    [Fact]
    public async Task Uno_nuevo_empieza_con_los_pedidos_por_recibir_y_lo_que_su_cabecera_dice_de_como_llegan()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var proveedor = await ProveedorAsync(c);
        var (almacen, transportista) = (Id(await CrearAsync(c, "/inventario/almacenes", new { Codigo = "TDA", Nombre = "Tienda" })), Id(await CrearAsync(c, "/transportistas", new { Nombre = "Exprés Levante" })));
        var pedido = await PedidoAsync(c, proveedor, new { AlmacenId = almacen, TransportistaId = transportista, Portes = "Pagados", Incoterm = "DAP", Referencia = "OF-3", FechaPrevista = Ayudas.Hoy.AddDays(4), Observaciones = "Descarga por el muelle 2" },
            Bandejas, new { Descripcion = "Precinto", Cantidad = 5m, PrecioUnitario = 1.2m, CodigoIva = "IVA21" });
        var servido = await PedidoAsync(c, proveedor, new { }, Bandejas);
        await CrearAsync(c, $"/compras/pedidos/{Id(servido)}/recibir", new { Lineas = new[] { new { LineaPedidoId = Linea(servido), Cantidad = 100m } } });
        await CrearAsync(c, $"/compras/pedidos/{Id(pedido)}/recibir", new { Lineas = new[] { new { LineaPedidoId = Linea(pedido), Cantidad = 40m } } });

        var inicio = await JsonAsync(c.GetAsync($"/compras/albaranes/nuevo?proveedorId={proveedor}"));
        var suyo = inicio.GetProperty("pedidos").EnumerateArray().Should().ContainSingle("el otro ya está servido").Subject;
        (suyo.GetProperty("numeroCompleto").GetString(), suyo.GetProperty("referencia").GetString(), suyo.GetProperty("incoterm").GetString(), suyo.GetProperty("portes").GetString())
            .Should().Be((pedido.GetProperty("numeroCompleto").GetString(), "OF-3", "DAP", "Pagados"));
        (Id(suyo.GetProperty("almacen")), Id(suyo.GetProperty("transportista"))).Should().Be((almacen, transportista));
        suyo.GetProperty("observaciones").GetString().Should().Be("Descarga por el muelle 2");
        suyo.GetProperty("fechaPrevista").GetString().Should().Be(Ayudas.Hoy.AddDays(4).ToString("yyyy-MM-dd"));
        suyo.GetProperty("lineas").EnumerateArray().Select(l => (l.GetProperty("pendiente").GetDecimal(), l.GetProperty("pedida").GetDecimal(), l.GetProperty("precioUnitario").GetDecimal())).Should().Equal((60m, 100m, 0.35m), (5m, 5m, 1.2m));
    }

    [Fact]
    public async Task Si_los_precios_recibidos_son_los_del_proveedor_lo_dice_la_empresa_y_lo_puede_decir_cada_albaran()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var proveedor = await ProveedorAsync(c);
        var tomate = Id(await CrearAsync(c, "/productos", new { Nombre = "Semilla de tomate", Tipo = "Bien", ControlarStock = true, PrecioCompra = 2m, PrecioVenta = 4m, CodigoIva = "IVA10" }));
        async Task<decimal> PrecioAsync() => (await JsonAsync(c.GetAsync($"/compras/precio?productoId={tomate}&proveedorId={proveedor}&cantidad=1"))).GetProperty("precio").GetDecimal();
        async Task<bool> SeActualizanAsync() => (await JsonAsync(c.GetAsync($"/compras/albaranes/nuevo?proveedorId={proveedor}"))).GetProperty("actualizarPrecios").GetBoolean();
        Task<JsonElement> RecibirAsync(decimal precio, bool? actualizar) => CrearAsync(c, "/compras/albaranes",
            new { ProveedorId = proveedor, ActualizarPrecios = actualizar, Lineas = new[] { new { ProductoId = tomate, Cantidad = 10m, PrecioUnitario = precio } } });

        var deLaEmpresa = await SeActualizanAsync();
        await RecibirAsync(2.6m, false);
        (await PrecioAsync()).Should().Be(2m);
        await RecibirAsync(2.7m, true);
        (await PrecioAsync()).Should().Be(2.7m);
        await HechoAsync(c.PutAsJsonAsync("/parametros/ajustes", new[] { new { Clave = "compras.precio_proveedor_al_recibir", Ambito = "empresa", Valor = deLaEmpresa ? "false" : "true" } }));
        (await SeActualizanAsync()).Should().Be(!deLaEmpresa);
        var albaran = await RecibirAsync(2.9m, null);
        (await PrecioAsync()).Should().Be(deLaEmpresa ? 2.7m : 2.9m);
        (await JsonAsync(c.GetAsync($"/compras/albaranes/{Id(albaran)}"))).GetProperty("actualizarPrecios").GetBoolean().Should().Be(!deLaEmpresa);
    }
}
