using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using UglyToad.PdfPig;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Artículos compuestos: el escandallo de varios niveles con su coste, su precio y su peso, dónde se usa un artículo, y los kits, que se
/// venden como un solo artículo y sacan del almacén sus componentes en todo el circuito de venta.
/// </summary>
public sealed class CompuestosTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public CompuestosTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private static async Task<JsonElement> JsonAsync(Task<HttpResponseMessage> peticion, HttpStatusCode? esperado = null)
    {
        var r = await peticion;
        var texto = await r.Content.ReadAsStringAsync();
        (esperado is { } e ? r.StatusCode == e : r.IsSuccessStatusCode).Should().BeTrue($"{(int)r.StatusCode} {texto}");
        using var json = JsonDocument.Parse(texto);
        return json.RootElement.Clone();
    }

    private static Task<JsonElement> CrearAsync(HttpClient c, string ruta, object cuerpo) => JsonAsync(c.PostAsJsonAsync(ruta, cuerpo));

    private static Task<JsonElement> LeerAsync(HttpClient c, string ruta) => JsonAsync(c.GetAsync(new Uri(ruta, UriKind.Relative)));

    private static async Task<string?> ErrorAsync(Task<HttpResponseMessage> peticion, HttpStatusCode esperado = HttpStatusCode.BadRequest) => Texto(await JsonAsync(peticion, esperado), "codigo");

    private static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();

    private static string? Texto(JsonElement e, string campo) => e.GetProperty(campo).GetString();

    private static decimal? Numero(JsonElement e, string campo) => e.GetProperty(campo) is { ValueKind: JsonValueKind.Number } n ? n.GetDecimal() : null;

    private static List<JsonElement> Lista(JsonElement e, string campo) => e.GetProperty(campo).EnumerateArray().ToList();

    private static async Task<Guid> ArticuloAsync(HttpClient c, string nombre, decimal precio, decimal coste, decimal? stock = null, decimal? peso = null) => Id(await CrearAsync(c, "/productos", new
    {
        Nombre = nombre, PrecioUnitario = precio, PrecioCompra = coste, Tipo = "Bien", Unidad = "ud", CodigoIva = "IVA21", PesoNeto = peso, ControlarStock = stock is not null, StockInicial = stock ?? 0m,
    }));

    private static Task<HttpResponseMessage> ComponerAsync(HttpClient c, Guid id, object componentes, string tipo = "Fabricacion", object? reglas = null)
    {
        var cuerpo = new Dictionary<string, object?> { ["componentes"] = componentes, ["tipo"] = tipo };
        foreach (var p in reglas?.GetType().GetProperties() ?? [])
        {
            cuerpo[p.Name] = p.GetValue(reglas);
        }

        return c.PutAsJsonAsync($"/productos/{id}/composicion", cuerpo);
    }

    private static object De(Guid id, decimal cantidad, decimal merma = 0m, decimal ajuste = 0m) => new { ComponenteId = id, Cantidad = cantidad, Merma = merma, AjustePrecio = ajuste };

    private static async Task<decimal?> StockAsync(HttpClient c, Guid id) => Numero(await LeerAsync(c, $"/productos/{id}"), "stock");

    private static async Task<decimal> ReservadoAsync(HttpClient c, Guid id) =>
        (await LeerAsync(c, $"/inventario/reservas?productoId={id}&estado=Activa")).GetProperty("reservas").EnumerateArray().Sum(r => Numero(r, "cantidad") ?? 0m);

    private static async Task<string> PdfAsync(HttpClient c, string ruta)
    {
        var r = await c.GetAsync(new Uri(ruta, UriKind.Relative));
        r.StatusCode.Should().Be(HttpStatusCode.OK);
        using var pdf = PdfDocument.Open(await r.Content.ReadAsByteArrayAsync());
        return new string(string.Concat(pdf.GetPages().Select(p => p.Text)).Where(ch => !char.IsWhiteSpace(ch)).ToArray());
    }

    private sealed record Caso(HttpClient Api, Guid Cliente, Guid Aceite, Guid Vino, Guid Pack);

    // Un pack de 2 aceites y 1 vino, un 10 % más barato que por separado: 36 €. Hay 10 aceites y 4 vinos.
    private async Task<Caso> ConPackAsync(bool desglosar = true)
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = Id(await CrearAsync(c, "/clientes", new { Nombre = "Tienda Gourmet SL", NifFiscal = "B44123453", Calle = "C/ Mayor 1", CodigoPostal = "44001", Poblacion = "Teruel" }));
        await CrearAsync(c, "/inventario/almacenes", new { Codigo = "CEN", Nombre = "Central" });
        var aceite = await ArticuloAsync(c, "Aceite 1 l", 10m, 6m, 10m, 0.92m);
        var vino = await ArticuloAsync(c, "Vino tinto", 20m, 9m, 4m, 1.2m);
        var pack = await ArticuloAsync(c, "Pack regalo", 0m, 0m);
        await JsonAsync(ComponerAsync(c, pack, new[] { De(aceite, 2m), De(vino, 1m) }, "Kit", new { precioSegunComponentes = true, ajustePrecio = -10m, desglosarEnDocumentos = desglosar }));
        return new Caso(c, cliente, aceite, vino, pack);
    }

    private static object Linea(Guid producto, decimal cantidad, string descripcion = "Pack regalo") => new { ProductoId = producto, Cantidad = cantidad, Descripcion = descripcion };

    private static async Task DebeHaberAsync(Caso k, decimal aceite, decimal vino, string motivo = "") =>
        (await StockAsync(k.Api, k.Aceite), await StockAsync(k.Api, k.Vino)).Should().Be((aceite, vino), motivo);

    [Fact]
    public async Task Un_escandallo_de_varios_niveles_calcula_coste_peso_y_materiales_con_la_merma_y_no_admite_circulos()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var caja = await ArticuloAsync(c, "Caja cartón", 0.5m, 0.30m, 40m, 0.2m);
        var etiqueta = await ArticuloAsync(c, "Etiqueta", 0.05m, 0.02m, peso: 0.001m);
        var naranja = await ArticuloAsync(c, "Naranja granel", 1.5m, 0.80m, 100m, 1m);
        var cajaEtiquetada = await ArticuloAsync(c, "Caja etiquetada", 0m, 0m);
        var cajaNaranja = await ArticuloAsync(c, "Caja naranja 10 kg", 25m, 0m);

        await JsonAsync(ComponerAsync(c, cajaEtiquetada, new[] { De(etiqueta, 1m), De(caja, 1m) }, reglas: new { costeSegunComponentes = true }));
        var e = await JsonAsync(ComponerAsync(c, cajaNaranja, new[] { De(naranja, 10m, 5m), De(cajaEtiquetada, 1m) }, reglas: new { costeSegunComponentes = true }));

        (Texto(e, "tipo"), Numero(e, "niveles"), Numero(e, "costeTotal")).Should().Be(("Fabricacion", 2m, 8.72m), "10 kg y su 5 % de merma a 0,80 € y la caja etiquetada a 0,32 €");
        (Numero(e, "pesoNeto"), e.GetProperty("pesoIncompleto").GetBoolean()).Should().Be((10.201m, false), "lo que se pierde no pesa en la caja");
        Lista(e, "componentes").Select(x => Texto(x, "nombre")).Should().Equal("Naranja granel", "Caja etiquetada");
        Lista(Lista(e, "componentes")[1], "componentes").Select(x => Texto(x, "nombre")).Should().Equal("Etiqueta", "Caja cartón");
        Lista(e, "materiales").Select(x => (Texto(x, "nombre"), Numero(x, "cantidad"))).Should().Equal(("Naranja granel", 10.5m), ("Etiqueta", 1m), ("Caja cartón", 1m));
        Numero(e, "disponible").Should().Be(9m, "la caja etiquetada no lleva existencias, y con 100 kg salen 9 cajas de 10,5");
        (await StockAsync(c, cajaNaranja)).Should().Be(0m, "un artículo que se fabrica tiene sus propias existencias");
        Numero(await LeerAsync(c, $"/productos/{cajaNaranja}"), "precioCompra").Should().Be(8.72m);

        (await ErrorAsync(ComponerAsync(c, cajaEtiquetada, new[] { De(caja, 1m), De(cajaNaranja, 1m) }))).Should().Be("composicion.circular");
        (await ErrorAsync(ComponerAsync(c, cajaEtiquetada, new[] { De(cajaEtiquetada, 1m) }))).Should().Be("composicion.autorreferencia");
        (await ErrorAsync(ComponerAsync(c, cajaEtiquetada, new[] { De(Guid.NewGuid(), 1m) }))).Should().Be("composicion.componente_desconocido");

        // Dónde se usa la caja: en la etiquetada y, dentro de ella, en la de naranja.
        (await LeerAsync(c, $"/productos/{caja}/usos")).EnumerateArray().Select(u => (Texto(u, "nombre"), Numero(u, "nivel"), Numero(u, "cantidad"))).Should()
            .Equal(("Caja etiquetada", 1m, 1m), ("Caja naranja 10 kg", 2m, 1m));

        // Antes de crear otro igual se sabe que ya lo hay, aunque se escriba en otro orden.
        (await CrearAsync(c, "/productos/composiciones/iguales", new[] { De(caja, 1m), De(etiqueta, 1m) })).EnumerateArray().Select(Id).Should().Equal(cajaEtiquetada);
        (await CrearAsync(c, "/productos/composiciones/iguales", new[] { De(caja, 2m), De(etiqueta, 1m) })).GetArrayLength().Should().Be(0);

        // Sube la etiqueta: cambian el coste de la caja y, a través de ella, el de la de naranja.
        await JsonAsync(c.PutAsJsonAsync($"/productos/{etiqueta}", new { PrecioCompra = 0.05m }));
        Numero(await LeerAsync(c, $"/productos/{cajaEtiquetada}"), "precioCompra").Should().Be(0.35m);
        Numero(await LeerAsync(c, $"/productos/{cajaNaranja}"), "precioCompra").Should().Be(8.75m);

        // Sin componentes deja de ser compuesto.
        (await JsonAsync(ComponerAsync(c, cajaNaranja, Array.Empty<object>()))).GetProperty("esCompuesto").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task Montar_un_compuesto_gasta_la_merma_y_un_kit_no_se_monta()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var almacen = Id(await CrearAsync(c, "/inventario/almacenes", new { Codigo = "CEN", Nombre = "Central" }));
        var uva = await ArticuloAsync(c, "Uva", 1m, 0.5m, 100m);
        var zumo = await ArticuloAsync(c, "Zumo de uva", 3m, 0m, 0m);
        await JsonAsync(ComponerAsync(c, zumo, new[] { De(uva, 2m, 10m) }));

        await CrearAsync(c, "/inventario/montaje", new { ProductoId = zumo, Cantidad = 5m, AlmacenId = almacen });

        (await StockAsync(c, uva), await StockAsync(c, zumo)).Should().Be((89m, 5m), "5 zumos de 2 kg con un 10 % de merma gastan 11 kg");

        (await ErrorAsync(ComponerAsync(c, zumo, new[] { De(uva, 2m) }, "Kit"), HttpStatusCode.Conflict)).Should().Be("composicion.kit_con_existencias");
        var lote = await ArticuloAsync(c, "Lote de uva", 5m, 0m);
        await JsonAsync(ComponerAsync(c, lote, new[] { De(uva, 3m) }, "Kit"));
        (await c.PostAsJsonAsync("/inventario/montaje", new { ProductoId = lote, Cantidad = 1m, AlmacenId = almacen })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task El_precio_y_las_unidades_de_un_kit_salen_de_sus_componentes()
    {
        var k = await ConPackAsync();
        var e = await LeerAsync(k.Api, $"/productos/{k.Pack}/composicion");

        (Texto(e, "tipo"), Numero(e, "precioComponentes"), Numero(e, "precioCalculado"), Numero(e, "costeTotal"), Numero(e, "disponible")).Should()
            .Be(("Kit", 40m, 36m, 21m, 4m), "hay vino para 4 packs y aceite para 5");
        var ficha = await LeerAsync(k.Api, $"/productos/{k.Pack}");
        (Numero(ficha, "precioUnitario"), Numero(ficha, "precioCompra"), Numero(ficha, "stock"), Texto(ficha, "composicion"), ficha.GetProperty("controlarStock").GetBoolean()).Should()
            .Be((36m, 21m, 4m, "Kit", false));

        // Su precio no se escribe a mano: guardar la ficha con otro no lo cambia. El de un componente sí lo cambia.
        await JsonAsync(k.Api.PutAsJsonAsync($"/productos/{k.Pack}", new { PrecioUnitario = 99m, PrecioCompra = 99m, ControlarStock = true }));
        ficha = await LeerAsync(k.Api, $"/productos/{k.Pack}");
        (Numero(ficha, "precioUnitario"), Numero(ficha, "precioCompra"), ficha.GetProperty("controlarStock").GetBoolean()).Should().Be((36m, 21m, false));
        await JsonAsync(k.Api.PutAsJsonAsync($"/productos/{k.Aceite}", new { PrecioUnitario = 12m }));
        Numero(await LeerAsync(k.Api, $"/productos/{k.Pack}"), "precioUnitario").Should().Be(39.6m);
    }

    [Fact]
    public async Task Una_factura_de_un_kit_saca_sus_componentes_y_al_rectificarla_o_anularla_vuelven_los_que_se_vendieron()
    {
        var k = await ConPackAsync();
        var factura = await CrearAsync(k.Api, "/facturas", new { ClienteId = k.Cliente, Lineas = new[] { Linea(k.Pack, 3m), Linea(k.Aceite, 1m, "Aceite suelto") } });
        await DebeHaberAsync(k, 3m, 1m, "3 packs llevan 6 aceites y 3 vinos, y va otro aceite suelto");
        Numero(await LeerAsync(k.Api, $"/productos/{k.Pack}"), "stock").Should().Be(1m);

        var pdf = await PdfAsync(k.Api, $"/facturas/{Id(factura)}/pdf");
        pdf.Should().Contain("6ud·Aceite1l").And.Contain("3ud·Vinotinto");

        // El pack cambia: lleva solo un aceite. Lo que ya se vendió sigue siendo lo que era.
        await JsonAsync(ComponerAsync(k.Api, k.Pack, new[] { De(k.Aceite, 1m) }, "Kit"));
        var rectificativa = await CrearAsync(k.Api, $"/facturas/{Id(factura)}/rectificar", new
        {
            Motivo = "Devuelve un pack", Lineas = new[] { new { ProductoId = k.Pack, Cantidad = 2m, Descripcion = "Pack regalo", PrecioUnitario = 36m, CodigoIva = "IVA21" }, new { ProductoId = k.Aceite, Cantidad = 1m, Descripcion = "Aceite", PrecioUnitario = 10m, CodigoIva = "IVA21" } },
        });
        await DebeHaberAsync(k, 5m, 2m, "vuelven los 2 aceites y el vino del pack devuelto");
        Lista(rectificativa, "lineas")[0].GetProperty("kit").GetProperty("componentes").GetArrayLength().Should().Be(2);

        var otra = await CrearAsync(k.Api, "/facturas", new { ClienteId = k.Cliente, Lineas = new[] { Linea(k.Pack, 1m) } });
        await DebeHaberAsync(k, 4m, 2m, "el pack de ahora lleva un aceite");
        await JsonAsync(k.Api.PostAsJsonAsync($"/facturas/{Id(otra)}/anular", new { Motivo = "Error" }));
        await DebeHaberAsync(k, 5m, 2m);
    }

    [Fact]
    public async Task Un_kit_sin_desglosar_no_imprime_lo_que_lleva_pero_lo_descuenta()
    {
        var k = await ConPackAsync(desglosar: false);
        var ticket = await CrearAsync(k.Api, "/tickets", new { Lineas = new[] { new { ProductoId = k.Pack, Cantidad = 1m, Descripcion = "Pack regalo", PrecioUnitario = 36m, CodigoIva = "IVA21" } } });

        await DebeHaberAsync(k, 8m, 3m);
        (await PdfAsync(k.Api, $"/facturas/{Id(ticket)}/pdf")).Should().Contain("Packregalo").And.NotContain("Vinotinto");
    }

    [Fact]
    public async Task Del_presupuesto_a_la_factura_el_kit_lleva_lo_ofertado_y_reserva_y_sirve_sus_componentes()
    {
        var k = await ConPackAsync();
        var presupuesto = await CrearAsync(k.Api, "/presupuestos", new { ClienteId = k.Cliente, Lineas = new[] { Linea(k.Pack, 3m) } });
        (await PdfAsync(k.Api, $"/presupuestos/{Id(presupuesto)}/pdf")).Should().Contain("6ud·Aceite1l");

        // Se cambia el pack entre la oferta y el pedido: se sirve lo que se ofertó.
        await JsonAsync(ComponerAsync(k.Api, k.Pack, new[] { De(k.Vino, 5m) }, "Kit"));
        var pedido = await CrearAsync(k.Api, "/pedidos-venta/desde-presupuesto", new { PresupuestoId = Id(presupuesto) });
        await JsonAsync(k.Api.PostAsync(new Uri($"/pedidos-venta/{Id(pedido)}/confirmar", UriKind.Relative), null));
        (await ReservadoAsync(k.Api, k.Aceite), await ReservadoAsync(k.Api, k.Vino), await ReservadoAsync(k.Api, k.Pack)).Should().Be((6m, 3m, 0m));
        (await PdfAsync(k.Api, $"/pedidos-venta/{Id(pedido)}/pdf")).Should().Contain("6ud·Aceite1l");

        var albaran = await CrearAsync(k.Api, $"/pedidos-venta/{Id(pedido)}/entregar", new { Lineas = new[] { new { LineaPedidoId = Id(Lista(pedido, "lineas")[0]), Cantidad = 2m } } });
        await DebeHaberAsync(k, 6m, 2m, "2 de los 3 packs");
        (await ReservadoAsync(k.Api, k.Aceite), await ReservadoAsync(k.Api, k.Vino)).Should().Be((2m, 1m), "queda reservado el pack que falta");
        (await PdfAsync(k.Api, $"/albaranes-venta/{Id(albaran)}/pdf")).Should().Contain("4ud·Aceite1l").And.Contain("2ud·Vinotinto");

        // La carta de porte: el pack no tiene peso en su ficha, así que van sus componentes.
        var carta = (await LeerAsync(k.Api, $"/cartas-porte/propuesta?albaranId={Id(albaran)}")).GetProperty("carta");
        Lista(carta, "lineas").Select(l => (Texto(l, "descripcion"), Numero(l, "cantidad"), Numero(l, "pesoKg"))).Should().Equal(("Aceite 1 l", 4m, 3.68m), ("Vino tinto", 2m, 2.4m));

        var factura = await CrearAsync(k.Api, $"/pedidos-venta/{Id(pedido)}/facturar", new { });
        await DebeHaberAsync(k, 6m, 2m, "lo servido ya salió con el albarán");
        (await PdfAsync(k.Api, $"/facturas/{Id(factura)}/pdf")).Should().Contain("4ud·Aceite1l");
    }

    [Fact]
    public async Task Un_kit_puede_llevar_otro_kit_y_lo_que_se_fabrica_sale_de_sus_existencias()
    {
        var k = await ConPackAsync();
        var uva = await ArticuloAsync(k.Api, "Uva", 1m, 0.5m, 50m);
        var mosto = await ArticuloAsync(k.Api, "Mosto", 4m, 1m, 10m);
        await JsonAsync(ComponerAsync(k.Api, mosto, new[] { De(uva, 2m) }));
        var cesta = await ArticuloAsync(k.Api, "Cesta de Navidad", 90m, 0m);
        await JsonAsync(ComponerAsync(k.Api, cesta, new[] { De(k.Pack, 2m), De(mosto, 1m), De(k.Vino, 0m + 1m) }, "Kit"));

        var factura = await CrearAsync(k.Api, "/facturas", new { ClienteId = k.Cliente, Lineas = new[] { Linea(cesta, 1m, "Cesta") } });

        await DebeHaberAsync(k, 6m, 1m, "2 packs con 2 aceites y 1 vino, y otro vino");
        (await StockAsync(k.Api, mosto), await StockAsync(k.Api, uva)).Should().Be((9m, 50m), "el mosto ya estaba hecho");
        Lista(Lista(factura, "lineas")[0].GetProperty("kit"), "componentes").Select(c => (Texto(c, "descripcion"), Numero(c, "cantidad"))).Should()
            .Equal(("Aceite 1 l", 4m), ("Vino tinto", 3m), ("Mosto", 1m));
    }
}
