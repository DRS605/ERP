using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AlxorCore.Documentos.Aplicacion;
using FluentAssertions;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using UglyToad.PdfPig;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Las peticiones de oferta: a quién se mandan, qué contesta cada proveedor, cómo se comparan y los pedidos en los que acaban.</summary>
public sealed class PeticionesOfertaEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private const string Ruta = "/compras/peticiones-oferta";
    private readonly FabricaApiPruebas _fabrica;

    public PeticionesOfertaEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private static string T(JsonElement e, string campo) => e.GetProperty(campo).ValueKind is JsonValueKind.Null ? "" : e.GetProperty(campo).ToString();

    private static decimal N(JsonElement e, string campo) => e.GetProperty(campo).GetDecimal();

    private static bool Es(JsonElement e, string campo) => e.GetProperty(campo).GetBoolean();

    private static List<JsonElement> Lista(JsonElement e, string campo) => e.GetProperty(campo).EnumerateArray().ToList();

    private static async Task<JsonElement> BienAsync(HttpResponseMessage r)
    {
        var texto = await r.Content.ReadAsStringAsync();
        r.IsSuccessStatusCode.Should().BeTrue(texto);
        return JsonDocument.Parse(texto).RootElement;
    }

    private static async Task<string> ProblemaAsync(HttpResponseMessage r, HttpStatusCode estado, string codigo)
    {
        var texto = await r.Content.ReadAsStringAsync();
        r.StatusCode.Should().Be(estado, texto);
        var e = JsonDocument.Parse(texto).RootElement;
        T(e, "codigo").Should().Be(codigo, texto);
        return T(e, "title");
    }

    private static async Task<Guid> CrearAsync(HttpClient c, string ruta, object datos) => (await BienAsync(await c.PostAsJsonAsync(ruta, datos))).GetProperty("id").GetGuid();

    private static Task<Guid> ProveedorAsync(HttpClient c, string nombre, string? email = null, string? idioma = null, string? divisa = null) =>
        CrearAsync(c, "/proveedores", new { Nombre = nombre, NifFiscal = Ayudas.GenerarNif(), Email = email, Idioma = idioma, Divisa = divisa, PlazoEntregaDias = 7 });

    private static async Task<JsonElement> PedirAsync(HttpClient c, object datos) => await BienAsync(await c.PostAsJsonAsync(Ruta, datos));

    private static async Task<JsonElement> LeerAsync(HttpClient c, JsonElement p) => await BienAsync(await c.GetAsync($"{Ruta}/{T(p, "id")}"));

    private static JsonElement De(JsonElement p, string proveedor) => Lista(p, "ofertas").Single(o => T(o, "proveedor") == proveedor);

    private static Task<HttpResponseMessage> OfertaAsync(HttpClient c, JsonElement p, string proveedor, object datos) => c.PutAsJsonAsync($"{Ruta}/{T(p, "id")}/proveedores/{T(De(p, proveedor), "id")}/oferta", datos);

    private static Task<HttpResponseMessage> HacerAsync(HttpClient c, JsonElement p, string que, object? cuerpo = null) => c.PostAsJsonAsync($"{Ruta}/{T(p, "id")}/{que}", cuerpo ?? new { });

    private static string Linea(JsonElement p, int i) => T(Lista(p, "lineas")[i], "id");

    private static string Texto(byte[] pdf)
    {
        using var documento = PdfDocument.Open(pdf);
        return new(string.Concat(documento.GetPages().Select(p => p.Text)).Where(ch => !char.IsWhiteSpace(ch)).ToArray());
    }

    private static async Task<string> PdfAsync(HttpClient c, string ruta)
    {
        var r = await c.GetAsync(ruta);
        r.StatusCode.Should().Be(HttpStatusCode.OK, "{0}", r.IsSuccessStatusCode ? "" : await r.Content.ReadAsStringAsync());
        return Texto(await r.Content.ReadAsByteArrayAsync());
    }

    private static string Junto(string texto) => texto.Replace(" ", "", StringComparison.Ordinal);

    /// <summary>Dos artículos pedidos a dos proveedores: «Film» (cajas de 25) y «Cinta».</summary>
    private static async Task<(JsonElement Peticion, Guid Film, Guid Cinta, Guid Sur, Guid Norte)> DosPorDosAsync(HttpClient c)
    {
        var (sur, norte) = (await ProveedorAsync(c, "Plásticos Sur"), await ProveedorAsync(c, "Embalajes Norte"));
        var film = await CrearAsync(c, "/productos", new
        {
            Nombre = "Film", Tipo = "Bien", Unidad = "ud", ControlarStock = true, PrecioCompra = 4m, UnidadCompra = "caja", Unidades = new[] { new { Unidad = "caja", Cantidad = 25m } }, ProveedorHabitualId = sur,
        });
        var cinta = await CrearAsync(c, "/productos", new { Nombre = "Cinta", Tipo = "Bien", Unidad = "ud", PrecioCompra = 2m });
        var p = await PedirAsync(c, new
        {
            Asunto = "Campaña de invierno", FechaLimite = Ayudas.Hoy.AddDays(7), FechaNecesaria = Ayudas.Hoy.AddDays(20),
            Lineas = new object[] { new { ProductoId = film, Cantidad = 10m, Especificaciones = "200 galgas" }, new { ProductoId = cinta, Cantidad = 40m } },
            Proveedores = new[] { new { ProveedorId = sur }, new { ProveedorId = norte } },
        });
        return (p, film, cinta, sur, norte);
    }

    // ------------------------------------------------------------------ La petición

    [Fact]
    public async Task Se_numera_y_propone_unidad_precio_de_referencia_y_proveedores_de_cada_articulo()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (p, film, cinta, sur, norte) = await DosPorDosAsync(c);

        (T(p, "numero"), T(p, "situacion"), T(p, "comprador")).Should().Be(($"PO{Ayudas.Hoy.Year}/00001", "Borrador", "Ana"));
        Lista(p, "lineas").Select(l => (T(l, "descripcion"), T(l, "unidad"), N(l, "factorUnidad"), N(l, "precioReferencia"), N(l, "pendiente"))).Should().Equal(("Film", "caja", 25m, 100m, 10m), ("Cinta", "ud", 1m, 2m, 40m));
        Lista(p, "ofertas").Select(o => (T(o, "proveedor"), T(o, "estado"), T(o, "proveedorId"))).Should().Equal(("Plásticos Sur", "SinEnviar", sur.ToString()), ("Embalajes Norte", "SinEnviar", norte.ToString()));

        var sirven = (await BienAsync(await c.GetAsync($"{Ruta}/proveedores?articulo={film}&articulo={cinta}"))).EnumerateArray().Select(x => (T(x, "nombre"), Es(x, "habitual"))).ToList();
        sirven.Should().Equal([("Plásticos Sur", true)], "es el único que tiene alguno de los dos");

        var lista = await BienAsync(await c.GetAsync($"{Ruta}/lista?pendientes=true&texto=invierno"));
        var fila = Lista(lista, "peticiones").Single();
        (T(fila, "numero"), fila.GetProperty("lineas").GetInt32(), fila.GetProperty("respuestas").GetInt32()).Should().Be((T(p, "numero"), 2, 0));
        fila.GetProperty("proveedores").EnumerateArray().Select(x => x.GetString()).Should().Equal("Plásticos Sur", "Embalajes Norte");
        Lista(await BienAsync(await c.GetAsync($"{Ruta}/lista?proveedorId={sur}&situacion=Borrador")), "peticiones").Should().ContainSingle();
        Lista(await BienAsync(await c.GetAsync($"{Ruta}/lista?situacion=Enviada")), "peticiones").Should().BeEmpty();
        Lista(await BienAsync(await c.GetAsync($"{Ruta}/lista?texto=embalajes%20nor")), "peticiones").Should().ContainSingle();
        Lista(await BienAsync(await c.GetAsync($"{Ruta}/lista?texto=100%25")), "peticiones").Should().BeEmpty();
    }

    [Fact]
    public async Task Se_modifica_entera_y_el_proveedor_sin_ficha_vale_con_su_nombre()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (p, film, _, sur, _) = await DosPorDosAsync(c);
        await BienAsync(await HacerAsync(c, p, "marcar-enviada", new { Via = "Telefono" }));

        var cambiada = await BienAsync(await c.PutAsJsonAsync($"{Ruta}/{T(p, "id")}", new
        {
            Asunto = "Campaña de verano",
            Lineas = new object[] { new { Id = Linea(p, 0), ProductoId = film, Cantidad = 12m }, new { Descripcion = "Portarrollos", Cantidad = 2m } },
            Proveedores = new object[] { new { Id = T(De(p, "Plásticos Sur"), "id"), ProveedorId = sur }, new { Nombre = "Films Levante", Email = "ofertas@levante.es" } },
        }));

        Lista(cambiada, "lineas").Select(l => (T(l, "id"), T(l, "descripcion"), N(l, "cantidad"))).Should().Equal((Linea(p, 0), "Film", 12m), (Linea(cambiada, 1), "Portarrollos", 2m));
        Lista(cambiada, "ofertas").Select(o => (T(o, "proveedor"), T(o, "estado"), Es(o, "desactualizada"))).Should().Equal(("Plásticos Sur", "Enviada", true), ("Films Levante", "SinEnviar", false));
        (T(cambiada, "situacion"), T(De(cambiada, "Plásticos Sur"), "enviadaPor")).Should().Be(("Enviada", "Telefono"));

        await ProblemaAsync(await c.PostAsJsonAsync(Ruta, new { Lineas = Array.Empty<object>() }), HttpStatusCode.BadRequest, "peticion_oferta.sin_lineas");
        await ProblemaAsync(await c.PostAsJsonAsync(Ruta, new { Lineas = new[] { new { Descripcion = "X", Cantidad = 1m } }, Fecha = Ayudas.Hoy.AddDays(1) }), HttpStatusCode.BadRequest, "peticion_oferta.fecha");
        await ProblemaAsync(await c.PostAsJsonAsync(Ruta, new { Lineas = new[] { new { Descripcion = "X", Cantidad = 1m } }, Proveedores = new[] { new { Nombre = "Y", Email = "ventas@y.es; esto no" } } }), HttpStatusCode.BadRequest,
            "peticion_oferta.proveedor_invalido");
        await ProblemaAsync(await c.GetAsync($"{Ruta}/{Guid.NewGuid()}"), HttpStatusCode.NotFound, "peticion_oferta.no_encontrada");
        var (otra, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await ProblemaAsync(await otra.GetAsync($"{Ruta}/{T(p, "id")}"), HttpStatusCode.NotFound, "peticion_oferta.no_encontrada");
    }

    // ------------------------------------------------------------------ Las ofertas

    [Fact]
    public async Task Compara_las_ofertas_en_euros_y_adjudica_cada_linea_al_que_se_elige()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (p, film, cinta, _, norte) = await DosPorDosAsync(c);
        await BienAsync(await c.PostAsJsonAsync("/tipos-cambio", new { Divisa = "USD", Fecha = Ayudas.Hoy, PorEuro = 1.25m }));
        await BienAsync(await HacerAsync(c, p, "marcar-enviada"));

        await BienAsync(await OfertaAsync(c, p, "Plásticos Sur", new
        {
            Referencia = "OF-771", ValidaHasta = Ayudas.Hoy.AddDays(30), PlazoDias = 5, Portes = 25m,
            Precios = new object[] { new { LineaId = Linea(p, 0), Precio = 100m, Descuento = 10m, Descuento2 = 5m }, new { LineaId = Linea(p, 1), Precio = 1.5m, PlazoDias = 2 } },
        }));
        p = await BienAsync(await OfertaAsync(c, p, "Embalajes Norte", new { Divisa = "USD", ValidaHasta = Ayudas.Hoy.AddDays(10), Precios = new object[] { new { LineaId = Linea(p, 0), Precio = 100m }, new { LineaId = Linea(p, 1), Precio = (decimal?)null } } }));

        T(p, "situacion").Should().Be("Respondida");
        var (sur, usa) = (De(p, "Plásticos Sur"), De(p, "Embalajes Norte"));
        Lista(sur, "precios").Select(x => (N(x, "precioNeto"), N(x, "importe"), N(x, "diferencia"))).Should().Equal((85.5m, 855m, 6.88m), (1.5m, 60m, 0m));
        (N(sur, "total"), N(sur, "totalEuros"), Es(sur, "completa")).Should().Be((940m, 940m, true));
        Lista(usa, "precios").Select(x => (N(x, "netoEuros"), N(x, "importe"), N(x, "importeEuros"), N(x, "diferencia"))).Should().Equal((80m, 1000m, 800m, 0m));
        (N(usa, "total"), N(usa, "totalEuros"), Es(usa, "completa"), N(usa, "cambio")).Should().Be((1000m, 800m, false, 1.25m));
        (N(p, "mejorTotal"), N(Lista(p, "lineas")[0], "mejorPrecio")).Should().Be((860m, 80m));

        var comparativa = await PdfAsync(c, $"{Ruta}/{T(p, "id")}/comparativa");
        foreach (var dato in new[] { "Comparativa de ofertas", "OF-771", "Plásticos Sur", "10 % + 5 %", "+6,88 %", "1.000,00 USD", "5 días" })
        {
            comparativa.Should().Contain(Junto(dato));
        }

        // El film se reparte entre los dos; la cinta, al único que la oferta.
        var (idSur, idNorte) = (T(sur, "id"), T(usa, "id"));
        await ProblemaAsync(await HacerAsync(c, p, "adjudicar", new { Lineas = new[] { new { LineaId = Linea(p, 1), OfertaId = idNorte } } }), HttpStatusCode.Conflict, "peticion_oferta.sin_precio");
        await ProblemaAsync(await HacerAsync(c, p, "adjudicar", new { Lineas = new[] { new { LineaId = Linea(p, 0), OfertaId = idNorte }, new { LineaId = Linea(p, 0), OfertaId = idSur } } }), HttpStatusCode.BadRequest,
            "peticion_oferta.cantidad_invalida");
        await ProblemaAsync(await HacerAsync(c, p, "adjudicar", new { Lineas = Array.Empty<object>() }), HttpStatusCode.BadRequest, "peticion_oferta.sin_lineas");
        var r = await HacerAsync(c, p, "adjudicar", new
        {
            Confirmar = true, GuardarPrecios = true,
            Lineas = new object[] { new { LineaId = Linea(p, 0), OfertaId = idSur, Cantidad = 4m }, new { LineaId = Linea(p, 0), OfertaId = idNorte, Cantidad = 6m }, new { LineaId = Linea(p, 1), OfertaId = idSur } },
        });
        var pedidos = (await BienAsync(r)).EnumerateArray().ToList();
        pedidos.Select(x => (T(x, "proveedor"), T(x, "error"), T(x, "divisa"))).Should().Equal(("Plásticos Sur", "", "EUR"), ("Embalajes Norte", "", "USD"));

        var alSur = await BienAsync(await c.GetAsync($"/compras/pedidos/{T(pedidos[0], "pedidoId")}"));
        (T(alSur, "estado"), T(alSur, "referencia")).Should().Be(("Confirmado", "OF-771"));
        Lista(alSur, "lineas").Select(l => (T(l, "descripcion"), N(l, "cantidad"), T(l, "unidad"), N(l, "precioUnitario"), N(l, "descuento"), N(l, "descuento2"))).Should()
            .Equal(("Film", 4m, "caja", 100m, 10m, 5m), ("Cinta", 40m, "ud", 1.5m, 0m, 0m));
        Lista(alSur, "conceptos").Select(x => (T(x, "concepto"), N(x, "valor"), Es(x, "enCoste"))).Should().Equal(("Portes", 25m, true));
        Lista(alSur, "peticionesOferta").Select(x => T(x, "numeroCompleto")).Should().Equal(T(p, "numero"));
        var alNorte = await BienAsync(await c.GetAsync($"/compras/pedidos/{T(pedidos[1], "pedidoId")}"));
        (T(alNorte, "divisa"), N(Lista(alNorte, "lineas").Single(), "precioUnitario"), T(alNorte, "proveedorId")).Should().Be(("USD", 100m, norte.ToString()));

        var hecha = await LeerAsync(c, p);
        T(hecha, "situacion").Should().Be("Adjudicada");
        Lista(hecha, "lineas").Select(l => (N(l, "pendiente"), Lista(l, "pedidos").Count)).Should().Equal((0m, 2), (0m, 1));
        await ProblemaAsync(await HacerAsync(c, p, "adjudicar", new { Lineas = new[] { new { LineaId = Linea(p, 0), OfertaId = idSur } } }), HttpStatusCode.Conflict, "peticion_oferta.ya_adjudicada");
        await ProblemaAsync(await OfertaAsync(c, p, "Plásticos Sur", new { Precios = new[] { new { LineaId = Linea(p, 0), Precio = 1m } } }), HttpStatusCode.Conflict, "peticion_oferta.con_pedidos");
        await ProblemaAsync(await c.PutAsJsonAsync($"{Ruta}/{T(p, "id")}", new { Lineas = new[] { new { Descripcion = "Otra", Cantidad = 1m } } }), HttpStatusCode.Conflict, "peticion_oferta.con_pedidos");
        await ProblemaAsync(await HacerAsync(c, p, "anular", new { Motivo = "Error" }), HttpStatusCode.Conflict, "peticion_oferta.con_pedidos");

        // Los precios quedan como los del proveedor hasta que caduca su oferta.
        var propuesto = await BienAsync(await c.GetAsync($"/compras/precio?productoId={film}&proveedorId={T(sur, "proveedorId")}&cantidad=4"));
        (N(propuesto, "precio"), N(propuesto, "descuento"), N(propuesto, "descuento2")).Should().Be((100m, 10m, 5m));
        N(await BienAsync(await c.GetAsync($"/compras/precio?productoId={cinta}&proveedorId={T(sur, "proveedorId")}&cantidad=1")), "precio").Should().Be(1.5m);

        // Al cancelar uno, lo suyo vuelve a estar por adjudicar.
        (await c.PostAsJsonAsync($"/compras/pedidos/{T(pedidos[1], "pedidoId")}/cancelar", new { Motivo = "No llega a tiempo" })).IsSuccessStatusCode.Should().BeTrue();
        var otraVez = await LeerAsync(c, p);
        (T(otraVez, "situacion"), N(Lista(otraVez, "lineas")[0], "pendiente")).Should().Be(("AdjudicadaParcial", 6m));
        var cerrada = await BienAsync(await HacerAsync(c, p, "cerrar", new { Motivo = "Queda para otra campaña" }));
        (T(cerrada, "situacion"), N(Lista(cerrada, "lineas")[0], "pendiente"), T(cerrada, "motivo")).Should().Be(("Adjudicada", 0m, "Queda para otra campaña"));
        T(await BienAsync(await HacerAsync(c, p, "reabrir")), "situacion").Should().Be("AdjudicadaParcial");
    }

    [Fact]
    public async Task Una_oferta_caducada_no_es_la_mejor_pero_se_puede_adjudicar_con_aviso()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (p, _, _, _, _) = await DosPorDosAsync(c);
        var ayer = Ayudas.Hoy.AddDays(-1);
        await BienAsync(await OfertaAsync(c, p, "Plásticos Sur", new { Fecha = ayer, ValidaHasta = ayer, Precios = new[] { new { LineaId = Linea(p, 0), Precio = 50m, CantidadMinima = 20m } } }));
        p = await BienAsync(await OfertaAsync(c, p, "Embalajes Norte", new { Precios = new[] { new { LineaId = Linea(p, 0), Precio = 60m } } }));

        var caducada = De(p, "Plásticos Sur");
        (Es(caducada, "caducada"), T(Lista(caducada, "precios")[0], "diferencia"), N(Lista(p, "lineas")[0], "mejorPrecio")).Should().Be((true, "", 60m));
        T(Lista(p, "lineas")[1], "mejorPrecio").Should().BeEmpty();

        var r = await HacerAsync(c, p, "adjudicar", new { Lineas = new[] { new { LineaId = Linea(p, 0), OfertaId = T(caducada, "id") } } });
        (await BienAsync(r)).EnumerateArray().Single().GetProperty("situacion").GetString().Should().Be("Borrador");
        var avisos = string.Join(' ', JsonSerializer.Deserialize<string[]>(Uri.UnescapeDataString(r.Headers.GetValues("X-Avisos").Single()))!);
        avisos.Should().Contain("caducó el").And.Contain("a partir de 20 cajas");
    }

    [Fact]
    public async Task El_que_no_oferta_se_anota_y_la_respuesta_con_sus_documentos_se_puede_borrar()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (p, _, _, _, _) = await DosPorDosAsync(c);
        var norte = $"{Ruta}/{T(p, "id")}/proveedores/{T(De(p, "Embalajes Norte"), "id")}";

        var declinada = De(await BienAsync(await c.PostAsJsonAsync($"{norte}/declinar", new { Motivo = "Sin existencias" })), "Embalajes Norte");
        (T(declinada, "estado"), T(declinada, "motivoDeclinada")).Should().Be(("Declinada", "Sin existencias"));
        await ProblemaAsync(await OfertaAsync(c, p, "Embalajes Norte", new { Precios = Array.Empty<object>() }), HttpStatusCode.BadRequest, "peticion_oferta.sin_precios");

        var pdf = Convert.ToBase64String([.. "%PDF-1.4\n%fin"u8]);
        var conPapel = De(await BienAsync(await c.PostAsJsonAsync($"{norte}/adjuntos", new { Nombre = "oferta norte.pdf", Contenido = pdf })), "Embalajes Norte");
        var adjunto = Lista(conPapel, "adjuntos").Single();
        (T(adjunto, "nombre"), T(adjunto, "usuario")).Should().Be(("oferta norte.pdf", "Ana"));
        var fichero = await c.GetAsync($"{Ruta}/{T(p, "id")}/adjuntos/{T(adjunto, "id")}");
        fichero.Content.Headers.ContentType!.MediaType.Should().Be("application/pdf");
        await ProblemaAsync(await c.PostAsJsonAsync($"{norte}/adjuntos", new { Nombre = "virus.exe", Contenido = Convert.ToBase64String([1, 2, 3, 4]) }), HttpStatusCode.BadRequest, "peticion_oferta.adjunto_formato");
        var (otra, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await otra.GetAsync($"{Ruta}/{T(p, "id")}/adjuntos/{T(adjunto, "id")}")).StatusCode.Should().Be(HttpStatusCode.NotFound);

        var limpia = De(await BienAsync(await c.DeleteAsync($"{norte}/oferta")), "Embalajes Norte");
        (T(limpia, "estado"), T(limpia, "motivoDeclinada")).Should().Be(("SinEnviar", ""));
        Lista(De(await BienAsync(await c.DeleteAsync($"{Ruta}/{T(p, "id")}/adjuntos/{T(adjunto, "id")}")), "Embalajes Norte"), "adjuntos").Should().BeEmpty();
        T(await BienAsync(await HacerAsync(c, p, "anular", new { Motivo = "Ya no hace falta" })), "situacion").Should().Be("Anulada");
    }

    // ------------------------------------------------------------------ Con una solicitud

    [Fact]
    public async Task Lo_aprobado_en_una_solicitud_se_pide_en_oferta_y_su_pedido_la_completa()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var s = await BienAsync(await c.PostAsJsonAsync("/compras/solicitudes", new { Enviar = true, Lineas = new object[] { new { Descripcion = "Taladro", Cantidad = 2m, PrecioEstimado = 120m }, new { Descripcion = "Brocas", Cantidad = 5m } } }));
        var (taladro, brocas) = (Linea(s, 0), Linea(s, 1));
        var p = await PedirAsync(c, new { Lineas = new[] { new { Cantidad = 2m, LineaSolicitudId = taladro } }, Proveedores = new[] { new { Nombre = "Ferretería Ruiz" } } });

        var linea = Lista(p, "lineas").Single();
        (T(linea, "descripcion"), N(linea, "precioReferencia"), T(linea.GetProperty("solicitud"), "numeroCompleto")).Should().Be(("Taladro", 120m, T(s, "numero")));
        var porPedir = (await BienAsync(await c.GetAsync("/compras/solicitudes/por-pedir"))).EnumerateArray().ToList();
        porPedir.Select(l => (T(l, "lineaId"), string.Join(",", Lista(l, "peticionesOferta").Select(x => T(x, "numeroCompleto"))))).Should().Equal((taladro, T(p, "numero")), (brocas, ""));

        p = await BienAsync(await OfertaAsync(c, p, "Ferretería Ruiz", new { Precios = new[] { new { LineaId = Linea(p, 0), Precio = 99m } } }));
        var pedido = (await BienAsync(await HacerAsync(c, p, "adjudicar", new { Lineas = new[] { new { LineaId = Linea(p, 0), OfertaId = T(De(p, "Ferretería Ruiz"), "id") } } }))).EnumerateArray().Single();
        T(pedido, "error").Should().BeEmpty();

        var solicitada = await BienAsync(await c.GetAsync($"/compras/solicitudes/{T(s, "id")}"));
        (T(solicitada, "situacion"), N(Lista(solicitada, "lineas")[0], "pendiente")).Should().Be(("PedidaParcial", 0m));
        Lista(Lista(solicitada, "lineas")[0], "pedidos").Select(x => T(x, "numero")).Should().Equal(T(pedido, "numero"));

        // Lo que aún no está aprobado no se puede pedir.
        var borrador = await BienAsync(await c.PostAsJsonAsync("/compras/solicitudes", new { Lineas = new[] { new { Descripcion = "Lijadora", Cantidad = 1m } } }));
        (await c.PostAsJsonAsync(Ruta, new { Lineas = new[] { new { Cantidad = 1m, LineaSolicitudId = Linea(borrador, 0) } } })).IsSuccessStatusCode.Should().BeFalse();
    }

    // ------------------------------------------------------------------ El papel y el correo

    [Fact]
    public async Task Cada_proveedor_recibe_la_suya_en_su_idioma_sin_precios_y_queda_anotado()
    {
        var (suyo, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var correo = new CorreoDePrueba();
        var c = _fabrica.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddScoped<IServicioCorreo>(_ => correo))).CreateClient();
        c.DefaultRequestHeaders.Authorization = suyo.DefaultRequestHeaders.Authorization;
        var (ingles, sinEmail) = (await ProveedorAsync(c, "Thames Films", "sales@thames.example", "en"), await ProveedorAsync(c, "Sin Correo"));
        var film = await CrearAsync(c, "/productos", new { Nombre = "Film", Tipo = "Bien", Unidad = "ud", PrecioCompra = 4.37m });
        var p = await PedirAsync(c, new
        {
            Asunto = "Invierno", FechaLimite = Ayudas.Hoy.AddDays(5), NotasInternas = "Pagamos demasiado", Observaciones = "Palé europeo",
            Lineas = new[] { new { ProductoId = film, Cantidad = 10m, Especificaciones = "200 galgas" } },
            Proveedores = new object[] { new { ProveedorId = ingles }, new { ProveedorId = sinEmail }, new { Nombre = "Films Levante", Email = "ofertas@levante.es" } },
        });

        var papel = await PdfAsync(c, $"{Ruta}/{T(p, "id")}/pdf");
        foreach (var dato in new[] { "Request for quotation", "Petición de oferta", T(p, "numero"), "Thames Films", "Films Levante", "200 galgas", "Palé europeo", "Validez de la oferta", "Fecha, firma y sello del proveedor", "Reply by" })
        {
            papel.Should().Contain(Junto(dato));
        }

        papel.Should().NotContain("4,37").And.NotContain(Junto("Pagamos demasiado"));
        (await PdfAsync(c, $"{Ruta}/{T(p, "id")}/pdf?proveedor={T(De(p, "Films Levante"), "id")}")).Should().Contain("FilmsLevante").And.NotContain("ThamesFilms");

        var enviados = (await BienAsync(await HacerAsync(c, p, "enviar"))).EnumerateArray().Select(x => (T(x, "proveedor"), T(x, "para"), T(x, "problema"))).ToList();
        enviados.Should().Equal(("Thames Films", "sales@thames.example", ""), ("Sin Correo", "", enviados[1].Item3), ("Films Levante", "ofertas@levante.es", ""));
        enviados[1].Item3.Should().StartWith("El proveedor no tiene email");
        correo.Mensajes.Select(m => m.Para).Should().Equal("sales@thames.example", "ofertas@levante.es");
        correo.Mensajes[0].Asunto.Should().Contain("Request for quotation");
        correo.Mensajes[1].Asunto.Should().Contain("Petición de oferta");

        p = await LeerAsync(c, p);
        Lista(p, "ofertas").Select(o => (T(o, "estado"), T(o, "enviadaPor"))).Should().Equal(("Enviada", "Email"), ("SinEnviar", ""), ("Enviada", "Email"));
        (await BienAsync(await c.GetAsync($"{Ruta}/{T(p, "id")}/proveedores/{T(De(p, "Films Levante"), "id")}/destinatarios"))).EnumerateArray().Select(x => T(x, "email")).Should().Equal("ofertas@levante.es");
    }

    private sealed class CorreoDePrueba : IServicioCorreo
    {
        public List<MensajeCorreo> Mensajes { get; } = [];

        public Task EnviarAsync(MensajeCorreo mensaje, CancellationToken ct = default)
        {
            Mensajes.Add(mensaje);
            return Task.CompletedTask;
        }
    }
}
