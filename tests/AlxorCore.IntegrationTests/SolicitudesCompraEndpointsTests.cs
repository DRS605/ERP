using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Las solicitudes de compra: quién las hace, quién las aprueba y los pedidos que salen de ellas.</summary>
public sealed class SolicitudesCompraEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public SolicitudesCompraEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private static string T(JsonElement e, string campo) => e.GetProperty(campo).ValueKind is JsonValueKind.Null ? "" : e.GetProperty(campo).ToString();

    private static decimal N(JsonElement e, string campo) => e.GetProperty(campo).GetDecimal();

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

    private static Task<HttpResponseMessage> HacerAsync(HttpClient c, string id, string que, object? cuerpo = null) => c.PostAsJsonAsync($"/compras/solicitudes/{id}/{que}", cuerpo ?? new { });

    private static async Task<JsonElement> LeerAsync(HttpClient c, string id) => await BienAsync(await c.GetAsync($"/compras/solicitudes/{id}"));

    private static async Task<List<JsonElement>> BuscarAsync(HttpClient c, string filtro = "") => Lista(await BienAsync(await c.GetAsync($"/compras/solicitudes/lista{filtro}")), "solicitudes");

    /// <summary>Otra persona de la empresa, con los permisos que se digan.</summary>
    private async Task<HttpClient> PersonaAsync(HttpClient propietario, Guid empresaId, string nombre, string rol)
    {
        var email = Ayudas.EmailUnico();
        var invitada = await BienAsync(await propietario.PostAsJsonAsync("/usuarios/invitar", new { Email = email, Nombre = nombre, Rol = rol }));
        var c = _fabrica.CreateClient();
        (await c.PostAsJsonAsync("/auth/restablecer", new { Token = T(invitada, "enlaceContrasena"), NuevaContrasena = "contrasena123" })).IsSuccessStatusCode.Should().BeTrue();
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", T(await BienAsync(await c.PostAsJsonAsync("/auth/login", new { Email = email, Contrasena = "contrasena123" })), "token"));
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", T(await BienAsync(await c.PostAsync($"/empresas/{empresaId}/seleccionar", null)), "token"));
        return c;
    }

    private async Task<HttpClient> SolicitanteAsync(HttpClient propietario, Guid empresaId, string nombre = "Berta")
    {
        var rol = T(await BienAsync(await propietario.PostAsJsonAsync("/roles", new { nombre = $"Solicitante {nombre}", permisos = new[] { "compra.solicitar", "producto.leer" } })), "codigo");
        return await PersonaAsync(propietario, empresaId, nombre, rol);
    }

    // ------------------------------------------------------------------ La solicitud

    [Fact]
    public async Task Se_numera_y_completa_cada_linea_con_lo_habitual_del_articulo()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var proveedor = await CrearAsync(c, "/proveedores", new { Nombre = "Suministros Ebro SL", NifFiscal = "B12345674" });
        var articulo = await CrearAsync(c, "/productos", new { Nombre = "Bridas", Tipo = "Bien", Unidad = "ud", PrecioCompra = 0.25m, ProveedorHabitualId = proveedor, UnidadCompra = "caja", Unidades = new[] { new { Unidad = "caja", Cantidad = 100m } } });
        var centro = await Ayudas.CrearCentroAsync(c);

        var s = await BienAsync(await c.PostAsJsonAsync("/compras/solicitudes", new
        {
            FechaNecesaria = Ayudas.Hoy.AddDays(10), Urgente = true, CentroCosteId = centro, Justificacion = "Cierre de la nave 2", Notas = "Entregar por la mañana",
            Lineas = new object[] { new { ProductoId = articulo, Cantidad = 4m }, new { Descripcion = "Alquiler de elevador", Cantidad = 1m, PrecioEstimado = 180m, ProveedorTexto = "Alquileres del Sur" } },
        }));

        (T(s, "numero"), T(s, "estado"), T(s, "situacion"), T(s, "solicitante"), s.GetProperty("urgente").GetBoolean()).Should().Be(($"SC{Ayudas.Hoy.Year}/00001", "Borrador", "Borrador", "Ana", true));
        var lineas = Lista(s, "lineas");
        (T(lineas[0], "descripcion"), T(lineas[0], "unidad"), N(lineas[0], "factorUnidad"), N(lineas[0], "precioEstimado"), T(lineas[0], "proveedorTexto")).Should().Be(("Bridas", "caja", 100m, 25m, "Suministros Ebro SL"));
        (T(lineas[1], "proveedorTexto"), T(lineas[1], "proveedorId"), N(s, "total")).Should().Be(("Alquileres del Sur", "", 280m));
        T(s, "centroCoste").Should().NotBeEmpty();

        // Modificarla conserva su número; lo que se vacía queda vacío.
        var cambiada = await BienAsync(await c.PutAsJsonAsync($"/compras/solicitudes/{T(s, "id")}", new
        {
            Lineas = new object[] { new { Id = T(lineas[0], "id"), ProductoId = articulo, Cantidad = 2m, Unidad = "caja", PrecioEstimado = 30m, ProveedorId = Guid.Empty } },
        }));
        (T(cambiada, "numero"), T(cambiada, "centroCosteId"), N(cambiada, "total"), T(Lista(cambiada, "lineas")[0], "proveedorId"), T(Lista(cambiada, "lineas")[0], "id")).Should().Be((T(s, "numero"), "", 60m, "", T(lineas[0], "id")));
        await ProblemaAsync(await c.PostAsJsonAsync("/compras/solicitudes", new { Lineas = Array.Empty<object>() }), HttpStatusCode.BadRequest, "solicitud.sin_lineas");

        var pdf = await c.GetAsync($"/compras/solicitudes/{T(s, "id")}/pdf");
        (pdf.StatusCode, pdf.Content.Headers.ContentType!.MediaType).Should().Be((HttpStatusCode.OK, "application/pdf"));
        (await pdf.Content.ReadAsByteArrayAsync()).Take(4).Should().Equal("%PDF"u8.ToArray());
    }

    [Fact]
    public async Task Quien_solo_solicita_ve_y_cambia_las_suyas_y_las_aprueba_quien_gestiona_las_compras()
    {
        var (jefa, empresaId) = await Ayudas.ConEmpresaAsync(_fabrica);
        var berta = await SolicitanteAsync(jefa, empresaId);
        var luis = await SolicitanteAsync(jefa, empresaId, "Luis");
        static object Guantes(bool enviar = true) => new { Justificacion = "Reposición", Enviar = enviar, Lineas = new[] { new { Descripcion = "Guantes de nitrilo", Cantidad = 20m, PrecioEstimado = 3m } } };

        var s = await BienAsync(await berta.PostAsJsonAsync("/compras/solicitudes", Guantes()));
        var id = T(s, "id");
        (T(s, "situacion"), T(s, "solicitante")).Should().Be(("PendienteAprobacion", "Berta"));
        await BienAsync(await jefa.PostAsJsonAsync("/compras/solicitudes", Guantes(false)));

        // Cada una ve las suyas; la jefa, todas.
        (await BuscarAsync(berta)).Should().ContainSingle(x => T(x, "id") == id);
        (await BuscarAsync(luis)).Should().BeEmpty();
        (await BuscarAsync(jefa)).Should().HaveCount(2);
        (await BuscarAsync(jefa, "?mias=true")).Should().ContainSingle(x => T(x, "solicitante") == "Ana");
        await ProblemaAsync(await luis.GetAsync($"/compras/solicitudes/{id}"), HttpStatusCode.NotFound, "solicitud.no_encontrada");
        await ProblemaAsync(await HacerAsync(luis, id, "anular", new { Motivo = "No" }), HttpStatusCode.NotFound, "solicitud.no_encontrada");
        (await HacerAsync(berta, id, "aprobar")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await berta.GetAsync("/compras/solicitudes/por-pedir")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await berta.GetAsync("/compras/pedidos/lista")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // La jefa tiene el aviso con el enlace; la rechaza con su motivo y Berta la corrige y la vuelve a enviar.
        (await (await jefa.GetAsync("/avisos")).Content.ReadAsStringAsync()).Should().Contain($"/solicitudes-compra/{id}");
        await ProblemaAsync(await HacerAsync(jefa, id, "rechazar"), HttpStatusCode.BadRequest, "solicitud.sin_motivo");
        T(await BienAsync(await HacerAsync(jefa, id, "rechazar", new { Motivo = "Sobran 5 cajas" })), "situacion").Should().Be("Rechazada");
        (await (await berta.GetAsync("/avisos")).Content.ReadAsStringAsync()).Should().Contain("rechazada").And.Contain("Sobran 5 cajas");
        var corregida = await BienAsync(await berta.PutAsJsonAsync($"/compras/solicitudes/{id}", new { Enviar = true, Lineas = new[] { new { Descripcion = "Guantes de nitrilo", Cantidad = 15m, PrecioEstimado = 3m } } }));
        (T(corregida, "situacion"), T(corregida, "motivoDecision")).Should().Be(("PendienteAprobacion", ""));
        await ProblemaAsync(await berta.PutAsJsonAsync($"/compras/solicitudes/{id}", Guantes()), HttpStatusCode.Conflict, "solicitud.estado");

        var aprobada = await BienAsync(await HacerAsync(jefa, id, "aprobar"));
        (T(aprobada, "situacion"), T(aprobada, "decididaPor"), N(Lista(aprobada, "lineas")[0], "pendiente")).Should().Be(("PorPedir", "Ana", 15m));
        // Lo que envía quien gestiona las compras queda aprobado sin más.
        T(await BienAsync(await jefa.PostAsJsonAsync("/compras/solicitudes", Guantes())), "situacion").Should().Be("PorPedir");
    }

    [Fact]
    public async Task Con_regla_de_aprobacion_se_firma_por_su_importe_estimado()
    {
        var (ana, empresaId) = await Ayudas.ConEmpresaAsync(_fabrica);
        var otra = await PersonaAsync(ana, empresaId, "Jefa", "propietario");
        await BienAsync(await ana.PutAsJsonAsync("/aprobaciones/reglas", new { TipoDocumento = "SolicitudCompra", UmbralImporte = 1000m, Activa = true }));
        static object De(decimal precio) => new { Enviar = true, Lineas = new[] { new { Descripcion = "Carretilla", Cantidad = 1m, PrecioEstimado = precio } } };

        T(await BienAsync(await ana.PostAsJsonAsync("/compras/solicitudes", De(900m))), "situacion").Should().Be("PorPedir");
        var s = await BienAsync(await ana.PostAsJsonAsync("/compras/solicitudes", De(4000m)));
        T(s, "situacion").Should().Be("PendienteAprobacion");
        var firma = (await BienAsync(await ana.GetAsync($"/aprobaciones/documento?tipo=SolicitudCompra&id={T(s, "id")}"))).EnumerateArray().Single();
        (N(firma, "importe"), T(firma, "tipoNombre"), T(firma, "referencia")).Should().Be((4000m, "Solicitud de compra", $"{T(s, "numero")} · Ana"));
        await ProblemaAsync(await HacerAsync(ana, T(s, "id"), "aprobar"), HttpStatusCode.Conflict, "solicitud.requiere_firma");

        await BienAsync(await otra.PostAsJsonAsync($"/aprobaciones/solicitudes/{T(firma, "id")}/aprobar", new { }));
        var aprobada = await LeerAsync(ana, T(s, "id"));
        (T(aprobada, "situacion"), T(aprobada, "decididaPor")).Should().Be(("PorPedir", "Jefa"));

        // Al volver a borrador, sus firmas dejan de valer.
        var segunda = T(await BienAsync(await ana.PostAsJsonAsync("/compras/solicitudes", De(5000m))), "id");
        T(await BienAsync(await HacerAsync(ana, segunda, "borrador")), "situacion").Should().Be("Borrador");
        T((await BienAsync(await ana.GetAsync($"/aprobaciones/documento?tipo=SolicitudCompra&id={segunda}"))).EnumerateArray().Single(), "estado").Should().Be("Anulada");
    }

    [Fact]
    public async Task Quien_solicita_ve_las_firmas_de_las_suyas()
    {
        var (jefa, empresaId) = await Ayudas.ConEmpresaAsync(_fabrica);
        var berta = await SolicitanteAsync(jefa, empresaId);
        var luis = await SolicitanteAsync(jefa, empresaId, "Luis");
        await BienAsync(await jefa.PutAsJsonAsync("/aprobaciones/reglas", new { TipoDocumento = "SolicitudCompra", UmbralImporte = 0m, Activa = true }));
        var id = T(await BienAsync(await berta.PostAsJsonAsync("/compras/solicitudes", new { Enviar = true, Lineas = new[] { new { Descripcion = "Mono de trabajo", Cantidad = 2m } } })), "id");

        (await BienAsync(await berta.GetAsync($"/aprobaciones/documento?tipo=SolicitudCompra&id={id}"))).GetArrayLength().Should().Be(1);
        (await luis.GetAsync($"/aprobaciones/documento?tipo=SolicitudCompra&id={id}")).IsSuccessStatusCode.Should().BeTrue();
        (await BienAsync(await luis.GetAsync($"/aprobaciones/documento?tipo=SolicitudCompra&id={id}"))).GetArrayLength().Should().Be(0);
    }

    // ------------------------------------------------------------------ Los pedidos

    [Fact]
    public async Task Lo_aprobado_de_varias_solicitudes_se_pide_por_proveedor_y_centro_de_coste()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var ebro = await CrearAsync(c, "/proveedores", new { Nombre = "Suministros Ebro SL", NifFiscal = "B12345674" });
        var norte = await CrearAsync(c, "/proveedores", new { Nombre = "Ferretería Norte SL", NifFiscal = "B98765431" });
        var centro = await Ayudas.CrearCentroAsync(c);
        async Task<List<JsonElement>> SolicitarAsync(object s) => Lista(await BienAsync(await c.PostAsJsonAsync("/compras/solicitudes", s)), "lineas");
        var una = await SolicitarAsync(new { Enviar = true, Lineas = new object[] { new { Descripcion = "Bridas", Cantidad = 10m, PrecioEstimado = 2m, ProveedorId = ebro }, new { Descripcion = "Broca", Cantidad = 3m, PrecioEstimado = 5m, ProveedorId = norte } } });
        var dos = await SolicitarAsync(new { Enviar = true, FechaNecesaria = Ayudas.Hoy.AddDays(5), Lineas = new object[] { new { Descripcion = "Cinta", Cantidad = 6m, PrecioEstimado = 1.5m, ProveedorId = ebro }, new { Descripcion = "Rotulador", Cantidad = 1m } } });
        var tres = await SolicitarAsync(new { Enviar = true, CentroCosteId = centro, Lineas = new object[] { new { Descripcion = "Guantes", Cantidad = 4m, PrecioEstimado = 3m, ProveedorId = ebro } } });
        var porPedir = (await BienAsync(await c.GetAsync("/compras/solicitudes/por-pedir"))).EnumerateArray().ToList();
        porPedir.Select(l => T(l, "descripcion")).Should().Equal(["Cinta", "Rotulador", "Bridas", "Broca", "Guantes"], "lo que tiene fecha va delante");
        porPedir.Select(l => N(l, "pendiente")).Should().Equal(6m, 1m, 10m, 3m, 4m);

        await ProblemaAsync(await c.PostAsJsonAsync("/compras/solicitudes/pedidos", new { Lineas = new[] { new { LineaId = T(dos[1], "id") } } }), HttpStatusCode.BadRequest, "solicitud.sin_proveedor");
        var hechos = (await BienAsync(await c.PostAsJsonAsync("/compras/solicitudes/pedidos", new
        {
            Lineas = new object[]
            {
                new { LineaId = T(una[0], "id"), Cantidad = 4m }, new { LineaId = T(una[1], "id") }, new { LineaId = T(dos[0], "id") }, new { LineaId = T(dos[1], "id"), ProveedorTexto = "Papelería Sol" }, new { LineaId = T(tres[0], "id") },
            },
        }))).EnumerateArray().ToList();

        hechos.Select(h => (T(h, "proveedor"), T(h, "error"))).Should().BeEquivalentTo(new[] { ("Suministros Ebro SL", ""), ("Ferretería Norte SL", ""), ("Papelería Sol", ""), ("Suministros Ebro SL", "") });
        var pedido = await BienAsync(await c.GetAsync($"/compras/pedidos/{T(hechos[0], "pedidoId")}"));
        Lista(pedido, "lineas").Select(l => (T(l, "descripcion"), N(l, "cantidad"), N(l, "precioUnitario"))).Should().Equal(("Bridas", 4m, 2m), ("Cinta", 6m, 1.5m));
        Lista(pedido, "solicitudes").Select(x => T(x, "numeroCompleto")).Should().Equal($"SC{Ayudas.Hoy.Year}/00001", $"SC{Ayudas.Hoy.Year}/00002");
        T(await BienAsync(await c.GetAsync($"/compras/pedidos/{T(hechos[^1], "pedidoId")}")), "centroCosteId").Should().Be(centro.ToString());

        // De las bridas faltan 6; lo demás está pedido.
        (await BienAsync(await c.GetAsync("/compras/solicitudes/por-pedir"))).EnumerateArray().Select(l => (T(l, "descripcion"), N(l, "pendiente"))).Should().Equal(("Bridas", 6m));
        (await BuscarAsync(c)).Select(x => T(x, "situacion")).Should().Equal("Pedida", "Pedida", "PedidaParcial");
        await ProblemaAsync(await c.PostAsJsonAsync("/compras/solicitudes/pedidos", new { Lineas = new[] { new { LineaId = T(una[1], "id") } } }), HttpStatusCode.Conflict, "solicitud.ya_pedida");
    }

    [Fact]
    public async Task Al_cancelar_el_pedido_vuelve_a_estar_por_pedir_y_lo_que_falta_se_puede_cerrar()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var s = await BienAsync(await c.PostAsJsonAsync("/compras/solicitudes", new { Enviar = true, Lineas = new object[] { new { Descripcion = "Bridas", Cantidad = 10m, PrecioEstimado = 2m }, new { Descripcion = "Cinta", Cantidad = 6m } } }));
        var (id, bridas) = (T(s, "id"), T(Lista(s, "lineas")[0], "id"));

        // Un pedido con la solicitud entera, como lo hace la interfaz anterior: cada línea se liga por su descripción.
        var pedido = await BienAsync(await c.PostAsJsonAsync("/compras/pedidos", new { ProveedorTexto = "Suministros Ebro SL", SolicitudOrigenId = id, Lineas = new[] { new { Descripcion = "bridas", Cantidad = 10m, PrecioUnitario = (decimal?)null } } }));
        (T(Lista(pedido, "lineas")[0], "lineaSolicitudId"), N(Lista(pedido, "lineas")[0], "precioUnitario")).Should().Be((bridas, 2m));
        var parcial = await LeerAsync(c, id);
        (T(parcial, "situacion"), N(Lista(parcial, "lineas")[0], "pedida"), T(Lista(Lista(parcial, "lineas")[0], "pedidos")[0], "numero")).Should().Be(("PedidaParcial", 10m, T(pedido, "numeroCompleto")));
        await ProblemaAsync(await HacerAsync(c, id, "anular", new { Motivo = "Ya no hace falta" }), HttpStatusCode.Conflict, "solicitud.con_pedidos");
        await ProblemaAsync(await HacerAsync(c, id, "borrador"), HttpStatusCode.Conflict, "solicitud.con_pedidos");

        // Lo que falta se cierra y se vuelve a abrir.
        var cerrada = await BienAsync(await HacerAsync(c, id, "cerrar", new { Motivo = "Se compró en tienda" }));
        (T(cerrada, "situacion"), N(Lista(cerrada, "lineas")[1], "cerrada"), T(Lista(cerrada, "lineas")[1], "motivoCerrada")).Should().Be(("Pedida", 6m, "Se compró en tienda"));
        T(await BienAsync(await HacerAsync(c, id, "reabrir")), "situacion").Should().Be("PedidaParcial");

        // Cancelado el pedido, vuelve a estar todo por pedir y se puede anular.
        await BienAsync(await c.PostAsJsonAsync($"/compras/pedidos/{T(pedido, "id")}/cancelar", new { }));
        var libre = await LeerAsync(c, id);
        (T(libre, "situacion"), N(Lista(libre, "lineas")[0], "pendiente"), Lista(Lista(libre, "lineas")[0], "pedidos").Count).Should().Be(("PorPedir", 10m, 0));
        T(await BienAsync(await HacerAsync(c, id, "anular", new { Motivo = "Ya no hace falta" })), "situacion").Should().Be("Anulada");
        await ProblemaAsync(await c.PostAsJsonAsync("/compras/pedidos", new { ProveedorTexto = "X", SolicitudOrigenId = id, Lineas = new[] { new { Descripcion = "Bridas", Cantidad = 1m, PrecioUnitario = 1m } } }), HttpStatusCode.Conflict, "solicitud.no_aprobada");
    }

    [Fact]
    public async Task Los_filtros_y_los_datos_de_otra_empresa()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var id = T(await BienAsync(await c.PostAsJsonAsync("/compras/solicitudes", new { Urgente = true, Justificacion = "Campaña de verano", Lineas = new[] { new { Descripcion = "Cajas 100% cartón", Cantidad = 10m, ProveedorTexto = "Cartonajes Júcar" } } })), "id");
        await BienAsync(await c.PostAsJsonAsync("/compras/solicitudes", new { Enviar = true, Lineas = new[] { new { Descripcion = "Precinto", Cantidad = 10m } } }));

        foreach (var (filtro, cuantas) in new[]
                 {
                     ("?texto=100%25", 1), ("?texto=j%C3%BAcar", 1), ("?texto=verano", 1), ("?texto=ana", 2), ($"?texto=SC{Ayudas.Hoy.Year}/00001", 1), ("?urgentes=true", 1), ("?situacion=PorPedir", 1), ("?pendientes=true", 2),
                     ($"?desde={Ayudas.Hoy.AddDays(1):yyyy-MM-dd}", 0), ($"?hasta={Ayudas.Hoy:yyyy-MM-dd}", 2),
                 })
        {
            (await BuscarAsync(c, filtro)).Should().HaveCount(cuantas, filtro);
        }

        var (otra, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await BuscarAsync(otra)).Should().BeEmpty();
        await ProblemaAsync(await otra.GetAsync($"/compras/solicitudes/{id}"), HttpStatusCode.NotFound, "solicitud.no_encontrada");
        await ProblemaAsync(await HacerAsync(otra, id, "aprobar"), HttpStatusCode.NotFound, "solicitud.no_encontrada");

        await CrearAsync(c, "/inventario/almacenes", new { Codigo = "NV2", Nombre = "Nave 2" });
        await Ayudas.CrearCentroAsync(c);
        var opciones = await BienAsync(await c.GetAsync("/compras/solicitudes/opciones"));
        (T(Lista(opciones, "almacenes").Single(a => T(a, "codigo") == "NV2"), "nombre"), Lista(opciones, "centros").Count).Should().Be(("Nave 2", 1));
    }
}
