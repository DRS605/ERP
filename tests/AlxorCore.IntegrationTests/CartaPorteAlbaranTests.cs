using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using UglyToad.PdfPig;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// La carta de porte que sale de un albarán de venta: destinatario, transporte y mercancía con sus lotes, bultos, peso, volumen y ADR; el
/// cálculo de un artículo suelto y los albaranes que aún no tienen carta.
/// </summary>
public sealed class CartaPorteAlbaranTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public CartaPorteAlbaranTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage r, HttpStatusCode esperado = HttpStatusCode.OK)
    {
        var texto = await r.Content.ReadAsStringAsync();
        r.StatusCode.Should().Be(esperado, texto);
        using var json = JsonDocument.Parse(texto);
        return json.RootElement.Clone();
    }

    private static async Task<JsonElement> CrearAsync(HttpClient c, string ruta, object cuerpo) => await JsonAsync(await c.PostAsJsonAsync(ruta, cuerpo), HttpStatusCode.Created);

    private static async Task<JsonElement> LeerAsync(HttpClient c, string ruta) => await JsonAsync(await c.GetAsync(ruta));

    private static async Task<string?> CodigoErrorAsync(HttpResponseMessage r) => Texto(await JsonAsync(r, HttpStatusCode.BadRequest), "codigo");

    private static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();

    private static string? Texto(JsonElement e, string campo) => e.GetProperty(campo).GetString();

    private static decimal? Numero(JsonElement e, string campo) => e.GetProperty(campo) is { ValueKind: JsonValueKind.Number } n ? n.GetDecimal() : null;

    private static List<string?> Pendientes(JsonElement carta) => carta.GetProperty("datosPendientes").EnumerateArray().Select(x => x.GetString()).ToList();

    private static List<JsonElement> Lineas(JsonElement carta) => carta.GetProperty("lineas").EnumerateArray().ToList();

    private sealed record Caso(HttpClient Api, Guid Cliente, Guid Transportista, Guid Pintura, Guid Fertilizante, Guid Montaje);

    // Un cliente, un transportista con un conductor con certificado ADR, pintura en botes de 4 l (cajas de 4), un fertilizante por lotes en sacos y un servicio.
    private async Task<Caso> PrepararAsync(DateOnly? certificado = null)
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = Id(await CrearAsync(c, "/clientes", new { Nombre = "Pinturas del Sur SL", NifFiscal = "B12345674", Calle = "C/ Asunción 20", CodigoPostal = "41011", Poblacion = "Sevilla" }));
        var transportista = Id(await CrearAsync(c, "/transportistas", new
        {
            Nombre = "Transportes Bajo Aragón SL", NifFiscal = Ayudas.GenerarNif(), Tipo = "Carretera",
            Vehiculos = new[] { new { Matricula = "4521KBD", Tipo = "Rigido", MarcaModelo = "Volvo FE", EquipoAdr = true, Activo = true } },
            Conductores = new[] { new { Nombre = "Javier Lahoz Pina", Documento = "12345678Z", AdrHasta = certificado, Activo = true } },
        }));
        var onu = Id(await CrearAsync(c, "/mercancias-peligrosas", new { NumeroOnu = "1263", Designacion = "PINTURA", Clase = "3", GrupoEmbalaje = "II", CategoriaTransporte = 2, CodigoTunel = "D/E", CantidadLimitada = "5 L" }));
        var pintura = Id(await CrearAsync(c, "/productos", new
        {
            Nombre = "Esmalte 4 l", Referencia = "ESM", Tipo = "Bien", PrecioUnitario = 30m, CodigoIva = "IVA21", Unidad = "bote", PesoNeto = 4.8m, PesoBruto = 5.2m, Volumen = 5.5m, UnidadVenta = "caja", ControlarStock = true,
            Unidades = new[] { new { Unidad = "caja", Cantidad = 4, Tara = 0.4m, Volumen = 25m } }, MercanciaPeligrosaId = onu, AdrRegimen = "Completo", AdrCantidad = 4m,
        }));
        var fertilizante = Id(await CrearAsync(c, "/productos", new { Nombre = "Sulfato potásico 25 kg", Referencia = "SOP", Tipo = "Bien", PrecioUnitario = 18m, CodigoIva = "IVA10", Unidad = "saco", PesoBruto = 25.1m, ControlarStock = true, Seguimiento = "Lote" }));
        var montaje = Id(await CrearAsync(c, "/productos", new { Nombre = "Montaje", Referencia = "MON", Tipo = "Servicio", PrecioUnitario = 50m, CodigoIva = "IVA21" }));
        var almacen = Id(await JsonDeAsync(c.PostAsJsonAsync("/inventario/almacenes", new { Codigo = "CEN", Nombre = "Central" })));
        await JsonDeAsync(c.PostAsJsonAsync("/inventario/entrada", new { ProductoId = pintura, AlmacenId = almacen, Cantidad = 500m }));
        await JsonDeAsync(c.PostAsJsonAsync("/inventario/entrada", new { ProductoId = fertilizante, AlmacenId = almacen, Cantidad = 6m, Lote = "S-1", Caducidad = Ayudas.Hoy.AddDays(200) }));
        await JsonDeAsync(c.PostAsJsonAsync("/inventario/entrada", new { ProductoId = fertilizante, AlmacenId = almacen, Cantidad = 50m, Lote = "S-2", Caducidad = Ayudas.Hoy.AddDays(400) }));
        return new Caso(c, cliente, transportista, pintura, fertilizante, montaje);
    }

    private static async Task<JsonElement> JsonDeAsync(Task<HttpResponseMessage> peticion)
    {
        var r = await peticion;
        r.IsSuccessStatusCode.Should().BeTrue(await r.Content.ReadAsStringAsync());
        using var json = JsonDocument.Parse(await r.Content.ReadAsStringAsync());
        return json.RootElement.Clone();
    }

    // Pedido confirmado y servido entero: devuelve su albarán.
    private static async Task<JsonElement> ServirAsync(Caso k, (Guid? Articulo, string Descripcion, decimal Cantidad)[] lineas, object? cabecera = null)
    {
        var pedido = await JsonDeAsync(k.Api.PostAsJsonAsync("/pedidos-venta", new
        {
            ClienteId = k.Cliente, Lineas = lineas.Select(l => new { ProductoId = l.Articulo, l.Descripcion, l.Cantidad, PrecioUnitario = 10m, CodigoIva = "IVA21" }),
        }));
        await JsonDeAsync(k.Api.PostAsync($"/pedidos-venta/{Id(pedido)}/confirmar", null));
        var cuerpo = new Dictionary<string, object?>
        {
            ["lineas"] = pedido.GetProperty("lineas").EnumerateArray().Select(l => new { LineaPedidoId = Id(l), Cantidad = Numero(l, "cantidad") }).ToList(),
        };
        foreach (var p in cabecera?.GetType().GetProperties() ?? [])
        {
            cuerpo[p.Name] = p.GetValue(cabecera);
        }

        return await JsonDeAsync(k.Api.PostAsJsonAsync($"/pedidos-venta/{Id(pedido)}/entregar", cuerpo));
    }

    [Fact]
    public async Task La_carta_de_un_albaran_trae_su_destinatario_su_transporte_y_su_mercancia_con_lotes_bultos_peso_volumen_y_ADR()
    {
        var k = await PrepararAsync(Ayudas.Hoy.AddYears(1));
        var albaran = await ServirAsync(k, [(k.Pintura, "Esmalte blanco 4 l", 9m), (k.Fertilizante, "Sulfato potásico", 10m), (k.Montaje, "Montaje", 1m), (null, "Expositor de cartón", 2m), (k.Pintura, "Esmalte rojo 4 l", 5m)],
            new { DireccionEnvio = "Pol. La Vega, nave 7\n41014 Sevilla", k.Transportista, TransportistaId = k.Transportista, TransportistaNombre = "Transportes Bajo Aragón SL", Portes = "Debidos", Matricula = "4521 KBD", Conductor = "javier lahoz pina" });

        var propuesta = await LeerAsync(k.Api, $"/cartas-porte/propuesta?albaranId={Id(albaran)}");
        propuesta.GetProperty("yaEmitidas").GetArrayLength().Should().Be(0);
        var carta = propuesta.GetProperty("carta");
        (Texto(carta, "destinatarioNombre"), Texto(carta, "lugarDestino"), Texto(carta, "portes"), Texto(carta, "albaranNumero")).Should()
            .Be(("Pinturas del Sur SL", "Pol. La Vega, nave 7, 41014 Sevilla", "Debidos", Texto(albaran, "numeroCompleto")));
        (Texto(carta, "matricula"), Texto(carta, "vehiculoDescripcion"), Texto(carta, "conductorNombre"), Texto(carta, "conductorDocumento"), Texto(carta, "conductorAdrHasta")).Should()
            .Be(("4521KBD", "Camión rígido · Volvo FE", "Javier Lahoz Pina", "12345678Z", Ayudas.Hoy.AddYears(1).ToString("yyyy-MM-dd")));
        Texto(carta, "fechaCarga").Should().Be(Ayudas.Hoy.ToString("yyyy-MM-dd"));

        var lineas = Lineas(carta);
        lineas.Select(l => Texto(l, "descripcion")).Should().Equal(["Esmalte blanco 4 l", "Sulfato potásico", "Expositor de cartón"], "el servicio no se transporta y el mismo artículo va junto");
        (Numero(lineas[0], "cantidad"), Texto(lineas[0], "unidad"), Numero(lineas[0], "bultos"), Texto(lineas[0], "embalaje"), Numero(lineas[0], "pesoKg"), Numero(lineas[0], "volumenM3")).Should()
            .Be((14m, "botes", 4m, "caja", 74.4m, 0.1m), "14 botes de 5,2 kg en 4 cajas de 0,4 kg y 25 dm³");
        var adr = lineas[0].GetProperty("adr");
        (Texto(adr, "texto"), Texto(adr, "numeroOnu"), Numero(adr, "categoria"), Numero(adr, "cantidad"), Texto(adr, "medida"), Texto(adr, "regimen")).Should().Be(("UN 1263 PINTURA, 3, II, (D/E)", "1263", 2m, 56m, "Litros", "Completo"));
        (Texto(lineas[1], "lote"), Numero(lineas[1], "bultos"), Numero(lineas[1], "pesoKg")).Should().Be(("S-1 (6), S-2 (4)", 10m, 251m));
        (Numero(lineas[2], "bultos"), Numero(lineas[2], "cantidad"), lineas[2].GetProperty("productoId").ValueKind).Should().Be((0m, 2m, JsonValueKind.Null));
        Numero(carta.GetProperty("adr"), "puntos").Should().Be(168m);
        Pendientes(carta).Should().Contain("peso de Expositor de cartón").And.NotContain(p => p!.Contains("ADR"));

        // Sin guardar no gasta número ni deja de estar pendiente.
        (await LeerAsync(k.Api, "/cartas-porte")).GetArrayLength().Should().Be(0);
        var pendiente = (await LeerAsync(k.Api, "/cartas-porte/albaranes")).EnumerateArray().Single();
        (Id(pendiente), Texto(pendiente, "clienteNombre"), Numero(pendiente, "lineas")).Should().Be((Id(albaran), "Pinturas del Sur SL", 5m));

        // Guardada con lo que se indica encima; lo demás, del albarán.
        var guardada = await CrearAsync(k.Api, "/cartas-porte", new { AlbaranId = Id(albaran), Temperatura = "5 a 25 °C" });
        (Lineas(guardada).Count, Texto(guardada, "matricula"), Texto(guardada, "temperatura"), Texto(guardada, "albaranNumero")).Should().Be((3, "4521KBD", "5 a 25 °C", Texto(albaran, "numeroCompleto")));
        (await LeerAsync(k.Api, "/cartas-porte/albaranes")).GetArrayLength().Should().Be(0);
        var ya = (await LeerAsync(k.Api, $"/cartas-porte/propuesta?albaranId={Id(albaran)}")).GetProperty("yaEmitidas").EnumerateArray().Single();
        Texto(ya, "numeroCompleto").Should().Be(Texto(guardada, "numeroCompleto"));
        var enLista = (await LeerAsync(k.Api, "/cartas-porte")).EnumerateArray().Single();
        (Texto(enLista, "albaranNumero"), enLista.GetProperty("llevaAdr").GetBoolean()).Should().Be((Texto(albaran, "numeroCompleto"), true));

        // El artículo ya no se puede eliminar y, si se anula la carta, el albarán vuelve a estar pendiente.
        (await k.Api.DeleteAsync($"/productos/{k.Pintura}")).StatusCode.Should().Be(HttpStatusCode.Conflict);
        await JsonAsync(await k.Api.PostAsJsonAsync($"/cartas-porte/{Id(guardada)}/anular", new { Motivo = "Sale mañana" }));
        (await LeerAsync(k.Api, "/cartas-porte/albaranes")).GetArrayLength().Should().Be(1);
    }

    [Fact]
    public async Task Lo_que_se_indica_manda_sobre_el_albaran_y_lo_que_no_cambia_se_conserva()
    {
        var k = await PrepararAsync();
        var albaran = await ServirAsync(k, [(k.Pintura, "Esmalte", 4m)], new { TransportistaId = k.Transportista, Matricula = "4521KBD", Conductor = "Javier Lahoz Pina", DireccionEnvio = "Obra de Écija" });

        var carta = await CrearAsync(k.Api, "/cartas-porte", new { AlbaranId = Id(albaran), DestinatarioNombre = "Otra empresa", LugarDestino = "Cádiz", TransportistaNombre = "Autónomo Pérez" });
        (Texto(carta, "destinatarioNombre"), Texto(carta, "lugarDestino"), Texto(carta, "transportistaNombre"), Texto(carta, "matricula"), Texto(carta, "conductorNombre")).Should()
            .Be(("Otra empresa", "Cádiz", "Autónomo Pérez", null, null), "el vehículo del albarán es de su transportista");

        // Corregir otra cosa no toca la mercancía ni el albarán.
        var corregida = await JsonAsync(await k.Api.PutAsJsonAsync($"/cartas-porte/{Id(carta)}", new { Observaciones = "Con grúa", ConductorNombre = "Ana Gil", ConductorAdrHasta = Ayudas.Hoy.AddDays(30) }));
        (Texto(corregida, "albaranNumero"), Texto(corregida, "conductorAdrHasta")).Should().Be((Texto(albaran, "numeroCompleto"), Ayudas.Hoy.AddDays(30).ToString("yyyy-MM-dd")));
        var (antes, despues) = (Lineas(carta)[0], Lineas(corregida)[0]);
        foreach (var campo in new[] { "cantidad", "bultos", "pesoKg", "volumenM3" })
        {
            Numero(despues, campo).Should().Be(Numero(antes, campo), campo);
        }

        (Texto(despues, "productoId"), Texto(despues, "unidad"), Texto(despues.GetProperty("adr"), "texto"), Numero(despues.GetProperty("adr"), "cantidad")).Should().Be((k.Pintura.ToString(), "botes", "UN 1263 PINTURA, 3, II, (D/E)", 16m));

        (await CodigoErrorAsync(await k.Api.GetAsync($"/cartas-porte/propuesta?albaranId={Guid.NewGuid()}"))).Should().Be("cartaporte.albaran_no_existe");
        (await CodigoErrorAsync(await k.Api.PostAsJsonAsync("/cartas-porte", new { AlbaranId = Guid.NewGuid() }))).Should().Be("cartaporte.albaran_no_existe");
    }

    [Fact]
    public async Task Un_albaran_de_servicios_no_da_carta_y_un_transportista_de_baja_no_se_propone()
    {
        var k = await PrepararAsync();
        var servicios = await ServirAsync(k, [(k.Montaje, "Montaje", 1m)]);
        (await CodigoErrorAsync(await k.Api.GetAsync($"/cartas-porte/propuesta?albaranId={Id(servicios)}"))).Should().Be("cartaporte.albaran_sin_mercancia");

        var albaran = await ServirAsync(k, [(k.Pintura, "Esmalte", 4m)], new { TransportistaId = k.Transportista, Matricula = "4521KBD" });
        await JsonDeAsync(k.Api.PostAsync($"/transportistas/{k.Transportista}/baja", null));
        var carta = (await LeerAsync(k.Api, $"/cartas-porte/propuesta?albaranId={Id(albaran)}")).GetProperty("carta");
        (carta.GetProperty("transportistaId").ValueKind, Texto(carta, "matricula")).Should().Be((JsonValueKind.Null, null));
    }

    [Fact]
    public async Task Un_articulo_suelto_se_calcula_tambien_a_granel_y_los_servicios_no_salen()
    {
        var k = await PrepararAsync();
        var granel = Id(await CrearAsync(k.Api, "/productos", new { Nombre = "Trigo", Referencia = "TRI", Tipo = "Bien", PrecioUnitario = 0.3m, CodigoIva = "IVA4", Unidad = "kg", PesoNeto = 1m }));
        var r = await JsonAsync(await k.Api.PostAsJsonAsync("/cartas-porte/calcular", new
        {
            Lineas = new object[] { new { ProductoId = k.Pintura, Cantidad = 5m }, new { ProductoId = k.Montaje, Cantidad = 1m }, new { ProductoId = granel, Cantidad = 24000m }, new { ProductoId = granel, Cantidad = 24000m, AGranel = true }, new { ProductoId = Guid.NewGuid(), Cantidad = 1m } },
        }));
        r.EnumerateArray().Select(l => (Texto(l, "descripcion"), Numero(l, "bultos"), Texto(l, "embalaje"), Numero(l, "pesoKg"))).Should()
            .Equal(("Esmalte 4 l", 2m, "caja", 26.8m), ("Trigo", 0m, null, 24000m), ("Trigo", 0m, "Granel", 24000m));

        (await CodigoErrorAsync(await k.Api.PostAsJsonAsync("/cartas-porte/calcular", new { Lineas = new[] { new { ProductoId = k.Pintura, Cantidad = -1m } } }))).Should().Be("cartaporte.calculo_no_valido");
    }

    [Fact]
    public async Task Pasado_el_limite_el_conductor_ha_de_tener_el_certificado_ADR_y_el_impreso_lo_cuenta()
    {
        var k = await PrepararAsync(Ayudas.Hoy.AddDays(-1));
        var albaran = await ServirAsync(k, [(k.Pintura, "Esmalte", 100m)], new { TransportistaId = k.Transportista, Matricula = "4521KBD", Conductor = "Javier Lahoz Pina" });
        var carta = await CrearAsync(k.Api, "/cartas-porte", new { AlbaranId = Id(albaran) });
        var adr = carta.GetProperty("adr");
        (Numero(adr, "puntos"), adr.GetProperty("pideAdr").GetBoolean()).Should().Be((1200m, true));
        Pendientes(carta).Should().Contain($"certificado ADR del conductor en vigor (caduca el {Ayudas.Hoy.AddDays(-1):dd/MM/yyyy})");

        var pdf = await k.Api.GetAsync($"/cartas-porte/{Id(carta)}/pdf");
        using var documento = PdfDocument.Open(await pdf.Content.ReadAsByteArrayAsync());
        var texto = new string(string.Concat(documento.GetPages().Select(p => p.Text)).Where(ch => !char.IsWhiteSpace(ch)).ToArray());
        texto.Should().Contain("UN1263PINTURA,3,II,(D/E)·400litros").And.Contain("Categoríadetransporte2:400litros·valorcalculado1.200").And.Contain("Superaloslímites").And.Contain("Vol.(m³)")
            .And.Contain($"Albarán:{Texto(albaran, "numeroCompleto")}");
    }
}
