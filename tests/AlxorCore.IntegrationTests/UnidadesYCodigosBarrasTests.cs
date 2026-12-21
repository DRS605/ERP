using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Unidades de medida y códigos de barras (A2): maestro con la lista estándar, unidades y envases de cada artículo, un
/// código por unidad, lectura por código y compras en la unidad de compra.
/// </summary>
public sealed class UnidadesYCodigosBarrasTests : IClassFixture<FabricaApiPruebas>
{
    private const string Ean = "8412345678905";
    private const string DunCaja = "18412345678902";
    private readonly FabricaApiPruebas _fabrica;

    public UnidadesYCodigosBarrasTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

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

    private static async Task<Dictionary<string, JsonElement>> UnidadesAsync(HttpClient c) =>
        (await LeerAsync(c, "/unidades-medida")).EnumerateArray().ToDictionary(u => Texto(u, "codigo")!);

    private static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();

    private static string? Texto(JsonElement e, string campo) => e.GetProperty(campo).GetString();

    private static decimal Numero(JsonElement e, string campo) => e.GetProperty(campo).GetDecimal();

    // Agua en botellas, con caja de 6 (EAN en la botella, DUN-14 en la caja) y palé de 80 cajas; se compra por cajas.
    private static object Agua(string referencia = "AGUA", Guid? proveedor = null) => new
    {
        Nombre = "Agua 1,5 l", Referencia = referencia, PrecioUnitario = 0.6m, PrecioCompra = 0.25m, Tipo = "Bien", CodigoIva = "IVA10", Unidad = "Botellas", ControlarStock = true,
        ProveedorHabitualId = proveedor, PesoNeto = 1.5m, PesoBruto = 1.55m, UnidadCompra = "Cajas", FactorCompra = 6m,
        Unidades = new object[] { new { Unidad = "cj", Cantidad = 6m, Tara = 0.3m }, new { Unidad = "Pallet", Cantidad = 80m, EnUnidad = "caja", Tara = 25m } },
        CodigosBarras = new object[] { new { Codigo = Ean, Principal = true }, new { Codigo = DunCaja, Unidad = "Caja" } },
    };

    [Fact]
    public async Task El_maestro_se_siembra_solo_y_admite_unidades_propias()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var unidades = await UnidadesAsync(c);
        unidades.Should().HaveCount(43);
        unidades["ud"].GetProperty("porDefecto").GetBoolean().Should().BeTrue();
        Texto(unidades["kg"], "codigoEdi").Should().Be("KGM");

        var barqueta = await CrearAsync(c, "/unidades-medida", new { Codigo = "barqueta", Nombre = "Barqueta", Sinonimos = "bqt", Magnitud = "Envase" });
        barqueta.GetProperty("estandar").GetBoolean().Should().BeFalse();
        (await CodigoErrorAsync(await c.PostAsJsonAsync("/unidades-medida", new { Codigo = "BQT", Nombre = "Otra" }))).Should().Be("unidad.duplicada");
        (await CodigoErrorAsync(await c.PostAsJsonAsync("/unidades-medida", new { Codigo = "kilogramos", Nombre = "Otra" }))).Should().Be("unidad.duplicada");

        // PUT parcial: lo que no se envía se conserva.
        var cambiada = await JsonAsync(await c.PutAsJsonAsync($"/unidades-medida/{Id(barqueta)}", new { Nombre = "Barqueta 500 g" }));
        Texto(cambiada, "sinonimos").Should().Be("bqt");
        Texto(cambiada, "nombre").Should().Be("Barqueta 500 g");

        (await CodigoErrorAsync(await c.PostAsync($"/unidades-medida/{Id(unidades["ud"])}/baja", null))).Should().Be("unidad.por_defecto");
        (await CodigoErrorAsync(await c.DeleteAsync($"/unidades-medida/{Id(unidades["kg"])}"))).Should().Be("unidad.estandar");
        (await c.DeleteAsync($"/unidades-medida/{Id(barqueta)}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await UnidadesAsync(c)).Should().HaveCount(43);
    }

    [Fact]
    public async Task El_articulo_toma_las_unidades_del_maestro_y_calcula_la_cadena()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var agua = await CrearAsync(c, "/productos", Agua());

        Texto(agua, "unidad").Should().Be("botella");
        Texto(agua, "unidadCompra").Should().Be("caja");
        var unidades = agua.GetProperty("unidades").EnumerateArray().ToDictionary(u => Texto(u, "unidad")!);
        unidades.Keys.Should().BeEquivalentTo("caja", "palé");
        Numero(unidades["palé"], "factor").Should().Be(480m);
        Numero(unidades["caja"], "pesoBruto").Should().Be(9.6m);
        Numero(unidades["palé"], "pesoBruto").Should().Be(793m);

        // Una unidad que no está en el maestro entra como propia; una de baja no se puede elegir.
        await CrearAsync(c, "/productos", new { Nombre = "Fresa", PrecioUnitario = 2m, Tipo = "Bien", Unidad = "tarrina 500" });
        var maestro = await UnidadesAsync(c);
        maestro["tarrina 500"].GetProperty("estandar").GetBoolean().Should().BeFalse();
        Numero(maestro["caja"], "articulos").Should().Be(1m);
        await JsonAsync(await c.PostAsync($"/unidades-medida/{Id(maestro["saco"])}/baja", null));
        (await CodigoErrorAsync(await c.PostAsJsonAsync("/productos", new { Nombre = "Pienso", PrecioUnitario = 2m, Tipo = "Bien", Unidad = "saco" }))).Should().Be("unidad.de_baja");

        // Una unidad en uso no se elimina, y su uso se puede ver.
        (await CodigoErrorAsync(await c.DeleteAsync($"/unidades-medida/{Id(maestro["tarrina 500"])}"))).Should().Be("unidad.en_uso");
        var uso = await LeerAsync(c, $"/unidades-medida/{Id(maestro["caja"])}/uso");
        uso.GetProperty("total").GetInt32().Should().Be(1);
        uso.GetProperty("articulos")[0].GetProperty("esCompra").GetBoolean().Should().BeTrue();

        // Sin unidad, la de los ajustes.
        Texto(await CrearAsync(c, "/productos", new { Nombre = "Sin unidad", PrecioUnitario = 2m }), "unidad").Should().Be("ud");
    }

    [Fact]
    public async Task Renombrar_o_unificar_una_unidad_cambia_sus_articulos()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var id = Id(await CrearAsync(c, "/productos", new { Nombre = "Naranja", PrecioUnitario = 1m, Tipo = "Bien", Unidad = "kg", UnidadVenta = "bto", FactorVenta = 15m }));
        var maestro = await UnidadesAsync(c);

        await JsonAsync(await c.PutAsJsonAsync($"/unidades-medida/{Id(maestro["bto"])}", new { Codigo = "bulto" }));
        Texto(await LeerAsync(c, $"/productos/{id}"), "unidadVenta").Should().Be("bulto");

        // El código anterior queda como otra forma de escribirla.
        Texto(await CrearAsync(c, "/productos", new { Nombre = "Limón", PrecioUnitario = 1m, Tipo = "Bien", Unidad = "bto" }), "unidad").Should().Be("bulto");

        var caja = await JsonAsync(await c.PostAsync($"/unidades-medida/{Id(maestro["bto"])}/unificar/{Id(maestro["caja"])}", null));
        Texto(caja, "sinonimos").Should().Contain("bulto");
        var naranja = await LeerAsync(c, $"/productos/{id}");
        Texto(naranja, "unidadVenta").Should().Be("caja");
        Numero(naranja, "factorVenta").Should().Be(15m);
        (await UnidadesAsync(c)).Should().NotContainKey("bulto");

        // Con las dos en un artículo no se pueden juntar: serían la misma con dos contenidos.
        await CrearAsync(c, "/productos", new { Nombre = "Mandarina", PrecioUnitario = 1m, Tipo = "Bien", Unidad = "kg", UnidadCompra = "cajón", FactorCompra = 20m, UnidadVenta = "caja", FactorVenta = 10m });
        maestro = await UnidadesAsync(c);
        var r = await c.PostAsync($"/unidades-medida/{Id(maestro["cajón"])}/unificar/{Id(maestro["caja"])}", null);
        r.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await CodigoErrorAsync(r)).Should().Be("unidad.articulos_con_las_dos");
    }

    [Fact]
    public async Task Los_codigos_de_barras_son_unicos_y_se_comprueban()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var agua = await CrearAsync(c, "/productos", Agua());
        Texto(agua, "codigoBarras").Should().Be(Ean);

        (await CodigoErrorAsync(await c.PostAsJsonAsync("/productos", new { Nombre = "Otra", PrecioUnitario = 1m, CodigoBarras = DunCaja }))).Should().Be("producto.codigo_barras_duplicado");
        (await CodigoErrorAsync(await c.PostAsJsonAsync("/productos", new { Nombre = "Otra", PrecioUnitario = 1m, CodigoBarras = "8412345678901" }))).Should().Be("producto.codigo_barras_control");
        (await CodigoErrorAsync(await c.PutAsJsonAsync($"/productos/{Id(agua)}", new { CodigosBarras = new[] { new { Codigo = Ean, Unidad = "saco" } } }))).Should().Be("producto.codigo_barras_unidad");

        // Cambiar otra cosa no toca los códigos; el suelto cambia solo el principal.
        await JsonAsync(await c.PutAsJsonAsync($"/productos/{Id(agua)}", new { Nombre = "Agua mineral" }));
        var cambiada = await JsonAsync(await c.PutAsJsonAsync($"/productos/{Id(agua)}", new { CodigoBarras = "4006381333931" }));
        cambiada.GetProperty("codigosBarras").EnumerateArray().Select(x => Texto(x, "codigo")).Should().BeEquivalentTo("4006381333931", DunCaja);

        // El que ha quedado libre lo puede llevar otro artículo.
        await CrearAsync(c, "/productos", new { Nombre = "Otra", PrecioUnitario = 1m, CodigoBarras = Ean });
    }

    [Fact]
    public async Task Leer_un_codigo_da_el_articulo_la_unidad_y_el_lote()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await CrearAsync(c, "/productos", Agua());
        Task<JsonElement> Leer(string codigo, string mas = "") => LeerAsync(c, $"/productos/por-codigo?codigo={Uri.EscapeDataString(codigo)}{mas}");

        var botella = await Leer(Ean);
        Texto(botella, "unidad").Should().Be("botella");
        Numero(botella, "cantidad").Should().Be(1m);

        var caja = await Leer(DunCaja);
        Texto(caja, "unidad").Should().Be("caja");
        Numero(caja, "cantidad").Should().Be(6m);
        Texto(caja.GetProperty("producto"), "referencia").Should().Be("AGUA");

        var etiqueta = await Leer($"]C1011841234567890217280331{"10"}L-55\u001d372");
        Texto(etiqueta, "lote").Should().Be("L-55");
        Texto(etiqueta, "caducidad").Should().Be("2028-03-31");
        Numero(etiqueta, "cantidad").Should().Be(12m, "son 2 cajas de 6");

        Numero(await Leer("agua"), "factor").Should().Be(1m);

        var no = await c.GetAsync("/productos/por-codigo?codigo=9999");
        no.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await CodigoErrorAsync(no)).Should().Be("producto.codigo_no_encontrado");

        await CrearAsync(c, "/productos", new { Nombre = "Solo compra", Referencia = "MP", PrecioUnitario = 1m, SeVende = false });
        (await CodigoErrorAsync(await c.GetAsync("/productos/por-codigo?codigo=MP&uso=Venta"))).Should().Be("producto.no_se_vende");
        Texto(await Leer("MP", "&uso=Compra"), "codigo").Should().Be("MP");
    }

    [Fact]
    public async Task El_pedido_de_compra_fija_la_unidad_y_lo_que_contiene()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var agua = Id(await CrearAsync(c, "/productos", Agua()));
        object Pedido(string? unidad, decimal cantidad, decimal precio) => new
        {
            ProveedorTexto = "Manantial SA",
            Lineas = new[] { new { ProductoId = agua, Descripcion = "Agua", Cantidad = cantidad, PrecioUnitario = precio, Unidad = unidad } },
        };

        // Sin decirla, la de compra de la ficha; se puede pedir en otra del artículo, pero no en una que no tiene.
        var pedido = await CrearAsync(c, "/compras/pedidos", Pedido(null, 2m, 1.5m));
        Texto(pedido.GetProperty("lineas")[0], "unidad").Should().Be("caja");
        Numero(pedido.GetProperty("lineas")[0], "factorUnidad").Should().Be(6m);
        Numero((await CrearAsync(c, "/compras/pedidos", Pedido("Palet", 1m, 110m))).GetProperty("lineas")[0], "factorUnidad").Should().Be(480m);
        Numero((await CrearAsync(c, "/compras/pedidos", Pedido("botella", 5m, 0.3m))).GetProperty("lineas")[0], "factorUnidad").Should().Be(1m);
        (await CodigoErrorAsync(await c.PostAsJsonAsync("/compras/pedidos", Pedido("saco", 1m, 1m)))).Should().Be("pedido.unidad_desconocida");

        // Si la caja pasa a 12 después de pedir, lo pedido entra con las 6 que tenía.
        await JsonAsync(await c.PostAsync($"/compras/pedidos/{Id(pedido)}/confirmar", null));
        await JsonAsync(await c.PutAsJsonAsync($"/productos/{agua}", new { FactorCompra = 12m }));
        await JsonAsync(await c.PostAsJsonAsync($"/compras/pedidos/{Id(pedido)}/recibir", new { Lineas = new[] { new { LineaPedidoId = Id(pedido.GetProperty("lineas")[0]), Cantidad = 2m } } }), HttpStatusCode.Created);
        Numero(await LeerAsync(c, $"/productos/{agua}"), "stock").Should().Be(12m);

        var sugeridos = await LeerAsync(c, $"/compras/sugerencias/articulo/{agua}/proveedores");
        sugeridos.EnumerateArray().Should().BeEmpty("el pedido no llevaba un proveedor del maestro");
    }

    [Fact]
    public async Task Los_encargos_y_la_reposicion_piden_en_la_unidad_de_compra()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var proveedor = Id(await CrearAsync(c, "/proveedores", new { Nombre = "Manantial SA" }));
        var cliente = Id(await CrearAsync(c, "/clientes", new { Nombre = "Bar Central", NifFiscal = Ayudas.GenerarNif() }));
        var agua = Id(await CrearAsync(c, "/productos", Agua(proveedor: proveedor)));
        await c.PutAsJsonAsync($"/productos/{agua}/niveles-stock", new { Minimo = 20m, Maximo = 50m });

        // Reposición: faltan 50 botellas, que son 9 cajas (8,33 al alza) a 1,50 €.
        var rep = (await LeerAsync(c, "/productos/reposicion")).EnumerateArray().Single(r => r.GetProperty("productoId").GetGuid() == agua);
        Numero(rep, "cantidadSugerida").Should().Be(50m);
        Texto(rep, "unidadCompra").Should().Be("caja");
        Numero(rep, "cantidadCompra").Should().Be(9m);
        Numero(rep, "precioUnidadCompra").Should().Be(1.5m);

        // Un pedido de venta de 24 botellas se encarga como 4 cajas: antes se pedían 24 cajas (144 botellas).
        var venta = await CrearAsync(c, "/pedidos-venta", new
        {
            ClienteId = cliente,
            Lineas = new[] { new { ProductoId = agua, Descripcion = "Agua", Cantidad = 24m, PrecioUnitario = 0.6m, CodigoIva = "IVA10", PorcentajeDescuento = 0m } },
        });
        await JsonAsync(await c.PostAsync($"/pedidos-venta/{Id(venta)}/confirmar", null));
        var necesidad = (await LeerAsync(c, "/compras/necesidades-venta")).EnumerateArray().Single();
        Numero(necesidad, "aComprar").Should().Be(24m);
        Texto(necesidad, "unidad").Should().Be("botella");
        Numero(necesidad, "cantidadCompra").Should().Be(4m);

        var encargo = (await JsonAsync(await c.PostAsJsonAsync("/compras/necesidades-venta/generar", new { }))).GetProperty("pedidos")[0];
        var linea = encargo.GetProperty("lineas")[0];
        Numero(linea, "cantidad").Should().Be(4m);
        Texto(linea, "unidad").Should().Be("caja");
        Numero(linea, "precioUnitario").Should().Be(1.5m);
        Numero(encargo, "total").Should().Be(6m);

        // Lo pendiente de recibir también cuenta en botellas: ya no falta nada.
        await JsonAsync(await c.PostAsync($"/compras/pedidos/{Id(encargo)}/confirmar", null));
        (await LeerAsync(c, "/compras/necesidades-venta")).EnumerateArray().Should().BeEmpty();
        (await LeerAsync(c, $"/compras/sugerencias/articulo/{agua}/proveedores"))[0].GetProperty("unidad").GetString().Should().Be("caja");
    }

    [Fact]
    public async Task Importar_por_codigo_de_barras_encuentra_el_articulo_y_no_borra_su_ficha()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var agua = Id(await CrearAsync(c, "/productos", Agua()));
        static string Csv(string texto) => Convert.ToBase64String(Encoding.UTF8.GetBytes(texto));

        // El precio de la caja (7,92 € con IVA del 10 %) deja la botella a 1,20 €.
        var precios = await JsonAsync(await c.PostAsJsonAsync("/importar/precios-venta", new { ContenidoBase64 = Csv($"ean;pvp\n{DunCaja};7,92\n"), Previsualizar = false, PreciosConIva = true }));
        precios.GetProperty("correctas").GetInt32().Should().Be(1);
        var ficha = await LeerAsync(c, $"/productos/{agua}");
        Numero(ficha, "precioUnitario").Should().Be(1.2m);
        Numero(ficha, "pesoNeto").Should().Be(1.5m, "importar precios no puede borrar la ficha");
        ficha.GetProperty("codigosBarras").GetArrayLength().Should().Be(2);
        ficha.GetProperty("unidades").GetArrayLength().Should().Be(2);

        // Una factura con el código de la caja: 3 cajas son 18 botellas; el código nuevo repetido crea un solo artículo.
        await JsonAsync(await c.PostAsJsonAsync("/importar/factura-proveedor", new
        {
            ContenidoBase64 = Csv($"ean;descripcion;cantidad;coste;iva\n{DunCaja};Agua caja 6;3;1,50;10\n4006381333931;Bolígrafo;10;0,20;21\n4006381333931;Bolígrafo;5;0,20;21\n"),
            Previsualizar = false, ProveedorTexto = "Manantial SA",
        }));
        Numero(await LeerAsync(c, $"/productos/{agua}"), "stock").Should().Be(18m);
        var boligrafo = (await LeerAsync(c, "/productos")).EnumerateArray().Single(p => Texto(p, "nombre") == "Bolígrafo");
        Texto(boligrafo, "codigoBarras").Should().Be("4006381333931");
        Numero(boligrafo, "stock").Should().Be(15m);
        (await LeerAsync(c, "/gastos")).EnumerateArray().Sum(g => Numero(g, "baseImponible")).Should().Be(7.5m);
    }

    [Fact]
    public async Task El_csv_de_articulos_trae_unidades_y_codigo_de_barras()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var csv = "codigo;nombre;precio;unidad;unidad compra;factor compra;ean\n"
            + $"A1;Agua;0,60;Botella;Cajas;6;{Ean}\n"
            + $"A2;Repetido;0,60;ud;;;{Ean}\n"
            + "A3;Mal control;0,60;ud;;;8412345678901\n"
            + "A4;Sin código;0,60;ud;;;\n";
        var r = await JsonAsync(await c.PostAsJsonAsync("/productos/importar", new { Contenido = csv, Previsualizar = false }));
        r.GetProperty("importadas").GetInt32().Should().Be(2);
        r.GetProperty("errores").EnumerateArray().Select(e => e.GetProperty("fila").GetInt32()).Should().HaveCount(2);

        var agua = (await LeerAsync(c, $"/productos/por-codigo?codigo={Ean}")).GetProperty("producto");
        Texto(agua, "referencia").Should().Be("A1");
        Texto(agua, "unidad").Should().Be("botella");
        Texto(agua, "unidadCompra").Should().Be("caja");
        Numero(agua, "factorCompra").Should().Be(6m);

        // Un fichero que solo trae el EAN lo usa también como código del artículo, como hasta ahora.
        await JsonAsync(await c.PostAsJsonAsync("/productos/importar", new { Contenido = "ean;nombre;precio\n4006381333931;Bolígrafo;1\nLIBRE-1;Otro;1\n", Previsualizar = false }));
        Texto((await LeerAsync(c, "/productos/por-codigo?codigo=4006381333931")).GetProperty("producto"), "referencia").Should().Be("4006381333931");
        Texto((await LeerAsync(c, "/productos/por-codigo?codigo=LIBRE-1")).GetProperty("producto"), "nombre").Should().Be("Otro");
    }

    // Recuento de arranque con el lector: cajas por su DUN-14 y botellas sueltas por su EAN suman las botellas que hay. Un
    // ticket del mostrador, que lleva el artículo en la línea, las descuenta.
    [Fact]
    public async Task Las_existencias_iniciales_se_cuentan_por_codigo_y_el_mostrador_las_descuenta()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var agua = Id(await CrearAsync(c, "/productos", Agua()));
        var fichero = ImportacionExcelEndpointsTests.XlsxBase64([["ean", "cantidad"], [DunCaja, "4"], [Ean, "3"], ["4006381333931", "9"]]);

        var previa = await JsonAsync(await c.PostAsJsonAsync("/importar/stock", new { ContenidoBase64 = fichero, Previsualizar = true }));
        previa.GetProperty("correctas").GetInt32().Should().Be(2);
        previa.GetProperty("errores").GetInt32().Should().Be(1);
        var mensajes = previa.GetProperty("mensajes").EnumerateArray().Select(m => m.GetString()!).ToList();
        mensajes.Should().Contain(m => m.Contains("27", StringComparison.Ordinal)).And.Contain(m => m.Contains("4006381333931", StringComparison.Ordinal));
        Numero(await LeerAsync(c, $"/productos/{agua}"), "stock").Should().Be(0m);

        await JsonAsync(await c.PostAsJsonAsync("/importar/stock", new { ContenidoBase64 = fichero, Previsualizar = false }));
        Numero(await LeerAsync(c, $"/productos/{agua}"), "stock").Should().Be(27m);

        await CrearAsync(c, "/tickets", new { Lineas = new[] { new { ProductoId = agua, Descripcion = "Agua 1,5 l", Cantidad = 6m, PrecioUnitario = 0.6m, CodigoIva = "IVA10" } } });
        Numero(await LeerAsync(c, $"/productos/{agua}"), "stock").Should().Be(21m);
    }
}
