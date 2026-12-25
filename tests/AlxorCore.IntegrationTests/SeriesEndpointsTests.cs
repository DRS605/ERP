using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Las series: su ficha, de quién es cada una, el número que dan y el repaso de los que faltan.</summary>
public sealed class SeriesEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private static readonly int Anio = Ayudas.Hoy.Year;

    private readonly FabricaApiPruebas _fabrica;

    public SeriesEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    // ------------------------------------------------------------------ Ayudas

    private static async Task<JsonElement> BienAsync(HttpResponseMessage resp, HttpStatusCode estado = HttpStatusCode.OK)
    {
        resp.StatusCode.Should().Be(estado, await resp.Content.ReadAsStringAsync());
        return estado == HttpStatusCode.NoContent ? default : await resp.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<string> RechazoAsync(HttpResponseMessage resp, HttpStatusCode estado = HttpStatusCode.Conflict)
    {
        resp.StatusCode.Should().Be(estado, await resp.Content.ReadAsStringAsync());
        return (await resp.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("codigo").GetString()!;
    }

    private static Uri Ruta(string ruta) => new(ruta, UriKind.Relative);

    private static string T(JsonElement e, string nombre) => e.GetProperty(nombre).GetString()!;

    private static Guid Id(JsonElement e, string nombre = "id") => e.GetProperty(nombre).GetGuid();

    private static async Task<Guid> CrearAsync(HttpClient c, string ruta, object cuerpo) => Id(await BienAsync(await c.PostAsJsonAsync(ruta, cuerpo), HttpStatusCode.Created));

    private static async Task<JsonElement[]> SeriesAsync(HttpClient c, string tipo) =>
        (await c.GetFromJsonAsync<JsonElement>("/series")).EnumerateArray().Where(s => T(s, "tipoDocumento") == tipo).ToArray();

    private static async Task<JsonElement> SerieAsync(HttpClient c, string tipo, string prefijo) => (await SeriesAsync(c, tipo)).Single(s => T(s, "prefijo") == prefijo);

    private static object Factura(Guid clienteId, string? serie = null, DateOnly? fecha = null, Guid? centro = null) => new
    {
        ClienteId = clienteId, Serie = serie, FechaEmision = fecha, CentroCosteId = centro,
        Lineas = new[] { new { Cantidad = 1m, Descripcion = "Servicio", PrecioUnitario = 100m, CodigoIva = "IVA21" } },
    };

    private static async Task<string> FacturarAsync(HttpClient c, Guid clienteId, string? serie = null, DateOnly? fecha = null, Guid? centro = null) =>
        T(await BienAsync(await c.PostAsJsonAsync("/facturas", Factura(clienteId, serie, fecha, centro)), HttpStatusCode.Created), "numeroCompleto");

    private async Task<(HttpClient Cliente, Guid ClienteId)> ConClienteAsync()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        return (c, await CrearAsync(c, "/clientes", new { Nombre = "Cliente Serie", NifFiscal = "B12345674" }));
    }

    // ------------------------------------------------------------------ Las que hay y las que se hacen

    [Fact]
    public async Task La_empresa_tiene_desde_el_primer_dia_una_serie_de_cada_documento()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var series = (await c.GetFromJsonAsync<JsonElement>("/series")).EnumerateArray().ToList();

        series.Should().HaveCount(15).And.OnlyContain(s => s.GetProperty("general").GetBoolean() && s.GetProperty("activa").GetBoolean() && s.GetProperty("siguienteNumero").GetInt64() == 1);
        series.Select(s => T(s, "siguiente")).Should().Contain([$"FA{Anio}/000001", $"R{Anio}/000001", $"T{Anio}/000001", $"PV{Anio}/00001", $"CP{Anio}/00001", $"FC{Anio}/00001"]);
        T(series[0], "nombre").Should().Be("Facturas");
    }

    [Fact]
    public async Task Cada_serie_lleva_su_propia_cuenta()
    {
        var (c, cliente) = await ConClienteAsync();
        await CrearAsync(c, "/series", new { TipoDocumento = "Factura", Prefijo = "tie", Nombre = "Facturas de la tienda" });

        var numeros = new[] { await FacturarAsync(c, cliente), await FacturarAsync(c, cliente, "TIE"), await FacturarAsync(c, cliente), await FacturarAsync(c, cliente, "tie") };

        numeros.Should().Equal($"FA{Anio}/000001", $"TIE{Anio}/000001", $"FA{Anio}/000002", $"TIE{Anio}/000002");
        var tienda = await SerieAsync(c, "Factura", "TIE");
        (T(tienda, "nombre"), T(tienda, "siguiente"), tienda.GetProperty("documentos").GetInt32(), tienda.GetProperty("faltan").GetInt64(), tienda.GetProperty("general").GetBoolean())
            .Should().Be(("Facturas de la tienda", $"TIE{Anio}/000003", 2, 0L, false));
    }

    [Fact]
    public async Task Una_factura_no_se_numera_con_una_serie_que_no_hay_ni_con_la_de_los_tickets()
    {
        var (c, cliente) = await ConClienteAsync();

        (await RechazoAsync(await c.PostAsJsonAsync("/facturas", Factura(cliente, "NADA")), HttpStatusCode.BadRequest)).Should().Be("serie.no_existe");
        (await RechazoAsync(await c.PostAsJsonAsync("/facturas", Factura(cliente, "T")))).Should().Be("serie.de_otro_documento");
        (await RechazoAsync(await c.PostAsJsonAsync("/series", new { TipoDocumento = "Factura", Prefijo = "R" }))).Should().Be("serie.de_otro_documento");
        (await RechazoAsync(await c.PostAsJsonAsync("/series", new { TipoDocumento = "Factura", Prefijo = "FA" }))).Should().Be("serie.duplicada");
        (await RechazoAsync(await c.PostAsJsonAsync("/series", new { TipoDocumento = "Factura", Prefijo = "F/A" }), HttpStatusCode.BadRequest)).Should().Be("serie.prefijo_no_valido");

        // Con el mismo prefijo, los de documentos que no se mezclan.
        await CrearAsync(c, "/series", new { TipoDocumento = "PedidoVenta", Prefijo = "FA" });
        (await FacturarAsync(c, cliente)).Should().Be($"FA{Anio}/000001", "lo que no ha salido no ha gastado número");
    }

    [Fact]
    public async Task Quien_viene_de_otro_programa_sigue_por_donde_iba()
    {
        var (c, cliente) = await ConClienteAsync();
        var fa = Id(await SerieAsync(c, "Factura", "FA"));

        var cambiada = await BienAsync(await c.PutAsJsonAsync($"/series/{fa}", new { Inicios = new[] { new { Ejercicio = Anio, PrimerNumero = 1201 } } }));

        (T(cambiada, "siguiente"), T(cambiada, "nombre"), cambiada.GetProperty("general").GetBoolean()).Should().Be(($"FA{Anio}/001201", "Facturas", true), "lo que no se dice se queda como estaba");
        (await FacturarAsync(c, cliente)).Should().Be($"FA{Anio}/001201");
        (await FacturarAsync(c, cliente)).Should().Be($"FA{Anio}/001202");
        (await RechazoAsync(await c.PutAsJsonAsync($"/series/{fa}", new { Inicios = new[] { new { Ejercicio = Anio, PrimerNumero = 1300 } } }))).Should().Be("serie.ya_empezada");
        (await SerieAsync(c, "Factura", "FA")).GetProperty("faltan").GetInt64().Should().Be(0, "los de antes están en el otro programa");
    }

    [Fact]
    public async Task La_que_no_se_reinicia_sigue_la_cuenta_del_anio_anterior()
    {
        var (c, _) = await ConClienteAsync();
        await CrearAsync(c, "/series", new { TipoDocumento = "ReclamacionVenta", Prefijo = "Q", ReiniciaCadaAnio = false, General = true });
        await CrearAsync(c, "/series", new { TipoDocumento = "PedidoVenta", Prefijo = "OV", ReiniciaCadaAnio = false, General = true });
        var cliente = await CrearAsync(c, "/clientes", new { Nombre = "Otro", NifFiscal = "A28123453" });

        async Task<string> PedirAsync(DateOnly fecha) => T(await BienAsync(await c.PostAsJsonAsync("/pedidos-venta", new
        {
            ClienteId = cliente, Fecha = fecha, Lineas = new[] { new { Descripcion = "Naranja", Cantidad = 1m, PrecioUnitario = 2m, CodigoIva = "IVA4" } },
        }), HttpStatusCode.Created), "numeroCompleto");

        (await PedirAsync(new DateOnly(Anio - 1, 6, 1))).Should().Be($"OV{Anio - 1}/00001");
        (await PedirAsync(new DateOnly(Anio - 1, 6, 2))).Should().Be($"OV{Anio - 1}/00002");
        (await PedirAsync(Ayudas.Hoy)).Should().Be($"OV{Anio}/00003");
        T(await SerieAsync(c, "PedidoVenta", "OV"), "siguiente").Should().Be($"OV{Anio}/00004");
    }

    [Fact]
    public async Task El_prefijo_se_cambia_y_la_serie_se_borra_solo_si_no_ha_numerado_nada()
    {
        var (c, cliente) = await ConClienteAsync();
        var id = await CrearAsync(c, "/series", new { TipoDocumento = "Factura", Prefijo = "EXP" });

        T(await BienAsync(await c.PutAsJsonAsync($"/series/{id}", new { Prefijo = "EXT", Nombre = "Exportación" })), "prefijo").Should().Be("EXT");
        (await FacturarAsync(c, cliente, "EXT")).Should().Be($"EXT{Anio}/000001");

        (await RechazoAsync(await c.PutAsJsonAsync($"/series/{id}", new { Prefijo = "EXP" }))).Should().Be("serie.con_documentos");
        (await RechazoAsync(await c.DeleteAsync(Ruta($"/series/{id}")))).Should().Be("serie.con_documentos");

        // De baja no se usa más, pero sus facturas siguen ahí.
        (await BienAsync(await c.PutAsJsonAsync($"/series/{id}", new { Activa = false }))).GetProperty("activa").GetBoolean().Should().BeFalse();
        (await RechazoAsync(await c.PostAsJsonAsync("/facturas", Factura(cliente, "EXT")))).Should().Be("serie.de_baja");

        var otra = await CrearAsync(c, "/series", new { TipoDocumento = "Factura", Prefijo = "SOBRA" });
        await BienAsync(await c.DeleteAsync(Ruta($"/series/{otra}")), HttpStatusCode.NoContent);
        (await RechazoAsync(await c.GetAsync(Ruta($"/series/{otra}")), HttpStatusCode.NotFound)).Should().Be("serie.no_encontrada");
    }

    // ------------------------------------------------------------------ De quién es

    [Fact]
    public async Task Gana_la_elegida_despues_la_del_cliente_la_del_centro_y_la_general()
    {
        var (c, deLaCasa) = await ConClienteAsync();
        var suelto = await CrearAsync(c, "/clientes", new { Nombre = "Suelto", NifFiscal = "A28123453" });
        var centro = await Ayudas.CrearCentroAsync(c, "NOR", "Delegación norte");
        await CrearAsync(c, "/series", new { TipoDocumento = "Factura", Prefijo = "GEN", General = true });
        async Task PonerAsync(string ambito, Guid quien, string prefijo) =>
            await BienAsync(await c.PutAsJsonAsync("/series/asignaciones", new { TipoDocumento = "Factura", Ambito = ambito, TerceroId = quien, Prefijo = prefijo }));
        await PonerAsync("Cliente", deLaCasa, "CLI");
        await PonerAsync("Centro", centro, "NOR");

        (await FacturarAsync(c, deLaCasa, "FA", centro: centro)).Should().StartWith("FA");
        (await FacturarAsync(c, deLaCasa, centro: centro)).Should().StartWith("CLI");
        (await FacturarAsync(c, suelto, centro: centro)).Should().StartWith("NOR");
        (await FacturarAsync(c, suelto)).Should().StartWith("GEN");

        var elegibles = await c.GetFromJsonAsync<JsonElement>($"/series/elegibles?tipo=Factura&terceroId={suelto}&centroId={centro}");
        T(elegibles, "porDefecto").Should().Be("NOR");
        elegibles.GetProperty("series").EnumerateArray().Select(s => T(s, "prefijo")).Should().Equal("CLI", "FA", "GEN", "NOR");

        // Su ficha dice de quién es, y no se puede quitar mientras lo sea.
        var clienteSerie = Id(await SerieAsync(c, "Factura", "CLI"));
        var ficha = await c.GetFromJsonAsync<JsonElement>($"/series/{clienteSerie}");
        T(ficha.GetProperty("asignadas").EnumerateArray().Single(), "nombre").Should().Be("Cliente Serie");
        (await RechazoAsync(await c.PutAsJsonAsync($"/series/{clienteSerie}", new { Activa = false }))).Should().Be("serie.en_uso");
        (await RechazoAsync(await c.PutAsJsonAsync($"/series/{Id(await SerieAsync(c, "Factura", "GEN"))}", new { Activa = false }))).Should().Be("serie.es_la_general");

        // Todos los suyos pasan a otra de una vez, y entonces sí.
        var norte = Id(await SerieAsync(c, "Factura", "NOR"));
        (await BienAsync(await c.PostAsJsonAsync($"/series/{clienteSerie}/pasar", new { SerieId = norte }))).GetProperty("cuantos").GetInt32().Should().Be(1);
        (await FacturarAsync(c, deLaCasa)).Should().StartWith("NOR");
        await BienAsync(await c.PutAsJsonAsync($"/series/{clienteSerie}", new { Activa = false }));

        // Sin serie propia vuelve a la general.
        await BienAsync(await c.PutAsJsonAsync("/series/asignaciones", new { TipoDocumento = "Factura", Ambito = "Cliente", TerceroId = deLaCasa, Prefijo = "" }), HttpStatusCode.NoContent);
        (await FacturarAsync(c, deLaCasa)).Should().StartWith("GEN");
    }

    [Fact]
    public async Task La_que_no_se_elige_solo_la_llevan_los_suyos()
    {
        var (c, cliente) = await ConClienteAsync();
        await CrearAsync(c, "/series", new { TipoDocumento = "Factura", Prefijo = "SOC", SeElige = false });
        await BienAsync(await c.PutAsJsonAsync("/series/asignaciones", new { TipoDocumento = "Factura", Ambito = "Cliente", TerceroId = cliente, Prefijo = "SOC" }));

        async Task<IEnumerable<string>> ElegiblesAsync(string quien) =>
            (await c.GetFromJsonAsync<JsonElement>($"/series/elegibles?tipo=Factura{quien}")).GetProperty("series").EnumerateArray().Select(s => T(s, "prefijo"));

        (await ElegiblesAsync(string.Empty)).Should().Equal("FA");
        (await ElegiblesAsync($"&terceroId={cliente}")).Should().Equal("FA", "SOC");
        (await FacturarAsync(c, cliente)).Should().StartWith("SOC");
    }

    [Fact]
    public async Task Una_serie_puesta_en_una_caja_no_se_puede_quitar_y_la_caja_estrena_la_que_no_esta()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await CrearAsync(c, "/cajas", new { Codigo = "01", Nombre = "Tienda", SerieTickets = "TN", SerieFacturas = "FN" });

        var tickets = await SerieAsync(c, "Ticket", "TN");
        var ficha = await c.GetFromJsonAsync<JsonElement>($"/series/{Id(tickets)}");

        ficha.GetProperty("usos").EnumerateArray().Select(u => $"{T(u, "que")} {T(u, "nombre")}").Should().Equal("Caja Tienda");
        (await RechazoAsync(await c.DeleteAsync(Ruta($"/series/{Id(tickets)}")))).Should().Be("serie.en_uso");
        (await RechazoAsync(await c.PostAsJsonAsync("/cajas", new { Codigo = "02", Nombre = "Otra", SerieTickets = "R" }))).Should().Be("serie.de_otro_documento");
        (await RechazoAsync(await c.PostAsJsonAsync("/cajas", new { Codigo = "02", Nombre = "Otra", SerieTickets = "FN" }))).Should().Be("serie.de_otro_documento");
    }

    // ------------------------------------------------------------------ Los números

    [Fact]
    public async Task El_repaso_dice_las_que_llevan_una_fecha_anterior_y_al_emitirlas_se_avisa()
    {
        var (c, cliente) = await ConClienteAsync();
        var ayer = Ayudas.Hoy.AddDays(-1);
        if (ayer.Year != Anio)
        {
            return; // el 1 de enero, ayer es de otro año y de otra cuenta
        }

        (await FacturarAsync(c, cliente)).Should().EndWith("000001");
        var tarde = await c.PostAsJsonAsync("/facturas", Factura(cliente, fecha: ayer));
        await BienAsync(tarde, HttpStatusCode.Created);

        JsonSerializer.Deserialize<List<string>>(Uri.UnescapeDataString(tarde.Headers.GetValues("X-Avisos").Single())).Should().Contain(a => a.Contains("ya va por el", StringComparison.Ordinal));
        var repaso = (await c.GetFromJsonAsync<JsonElement>($"/series/{Id(await SerieAsync(c, "Factura", "FA"))}/numeracion")).EnumerateArray().Single();
        (repaso.GetProperty("documentos").GetInt32(), repaso.GetProperty("faltan").GetInt64(), repaso.GetProperty("totalDesordenados").GetInt32()).Should().Be((2, 0L, 1));
        T(repaso.GetProperty("desordenados").EnumerateArray().Single(), "numero").Should().Be($"FA{Anio}/000002");
    }

    [Fact]
    public async Task Varias_personas_a_la_vez_no_dejan_huecos_ni_repiten_numero()
    {
        var (c, cliente) = await ConClienteAsync();

        // La mitad no llega a salir: la serie no existe o le falta algo.
        var respuestas = await Task.WhenAll(Enumerable.Range(0, 12).Select(i => i % 2 == 0
            ? c.PostAsJsonAsync("/facturas", Factura(cliente))
            : c.PostAsJsonAsync("/facturas", new { ClienteId = cliente, Lineas = new[] { new { Cantidad = 1m, Descripcion = "Servicio", PrecioUnitario = 100m, CodigoIva = "IVA99" } } })));

        respuestas.Count(r => r.StatusCode == HttpStatusCode.Created).Should().Be(6);
        var repaso = (await c.GetFromJsonAsync<JsonElement>($"/series/{Id(await SerieAsync(c, "Factura", "FA"))}/numeracion")).EnumerateArray().Single();
        (T(repaso, "primero"), T(repaso, "ultimo"), repaso.GetProperty("documentos").GetInt32(), repaso.GetProperty("faltan").GetInt64(), repaso.GetProperty("repetidos").GetArrayLength())
            .Should().Be(($"FA{Anio}/000001", $"FA{Anio}/000006", 6, 0L, 0));
    }

    [Fact]
    public async Task Los_pedidos_y_los_albaranes_llevan_la_cuenta_por_serie_y_se_puede_elegir()
    {
        var (c, cliente) = await ConClienteAsync();
        await CrearAsync(c, "/series", new { TipoDocumento = "PedidoVenta", Prefijo = "FER" });
        await CrearAsync(c, "/series", new { TipoDocumento = "AlbaranVenta", Prefijo = "AF" });
        await CrearAsync(c, "/series", new { TipoDocumento = "Presupuesto", Prefijo = "OF" });
        async Task<string> HacerAsync(string ruta, string? serie) => T(await BienAsync(await c.PostAsJsonAsync(ruta, new
        {
            ClienteId = cliente, Serie = serie, Lineas = new[] { new { Descripcion = "Naranja", Cantidad = 1m, PrecioUnitario = 2m, CodigoIva = "IVA4" } },
        }), HttpStatusCode.Created), "numeroCompleto");

        foreach (var (ruta, normal, elegida, cifras) in new[] { ("/pedidos-venta", "PV", "FER", "D5"), ("/albaranes-venta", "AV", "AF", "D5"), ("/presupuestos", "P", "OF", "D6") })
        {
            var numeros = new[] { await HacerAsync(ruta, null), await HacerAsync(ruta, elegida), await HacerAsync(ruta, null) };
            string N(string prefijo, int n) => $"{prefijo}{Anio}/{n.ToString(cifras, System.Globalization.CultureInfo.InvariantCulture)}";
            numeros.Should().Equal(N(normal, 1), N(elegida, 1), N(normal, 2));
        }

        (await RechazoAsync(await c.PostAsJsonAsync("/pedidos-venta", new { ClienteId = cliente, Serie = "OF", Lineas = new[] { new { Descripcion = "X", Cantidad = 1m, PrecioUnitario = 2m, CodigoIva = "IVA4" } } }),
            HttpStatusCode.BadRequest)).Should().Be("serie.no_existe");
    }

    [Fact]
    public async Task Los_pedidos_de_compra_no_repiten_numero_de_un_proveedor_a_otro()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var numeros = new List<string>();
        foreach (var nombre in new[] { "Suministros Ebro", "Cartonajes Turia", "Suministros Ebro 2" })
        {
            var proveedor = await CrearAsync(c, "/proveedores", new { Nombre = nombre });
            numeros.Add(T(await BienAsync(await c.PostAsJsonAsync("/compras/pedidos", new { ProveedorId = proveedor, Lineas = new[] { new { Descripcion = "Cajas", Cantidad = 10m, PrecioUnitario = 2m } } }),
                HttpStatusCode.Created), "numeroCompleto"));
        }

        numeros.Should().Equal($"PC{Anio}/00001", $"PC{Anio}/00002", $"PC{Anio}/00003");
    }

    [Fact]
    public async Task Cada_empresa_lleva_sus_series_y_solo_las_toca_quien_lleva_los_ajustes()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (ajeno, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var id = await CrearAsync(c, "/series", new { TipoDocumento = "Factura", Prefijo = "MIA" });

        (await SeriesAsync(ajeno, "Factura")).Select(s => T(s, "prefijo")).Should().Equal("FA");
        (await RechazoAsync(await ajeno.GetAsync(Ruta($"/series/{id}")), HttpStatusCode.NotFound)).Should().Be("serie.no_encontrada");
        (await RechazoAsync(await ajeno.PutAsJsonAsync($"/series/{id}", new { Nombre = "Mía" }), HttpStatusCode.NotFound)).Should().Be("serie.no_encontrada");
        (await RechazoAsync(await ajeno.DeleteAsync(Ruta($"/series/{id}")), HttpStatusCode.NotFound)).Should().Be("serie.no_encontrada");
    }
}
