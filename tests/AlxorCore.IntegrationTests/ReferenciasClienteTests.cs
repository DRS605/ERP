using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using UglyToad.PdfPig;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Cómo llama cada cliente a los artículos: su código y su nombre en todos los documentos de venta, encontrar el artículo con ellos, las
/// de un tipo de cliente, las que cambian en una fecha, copiarlas y traerlas de un fichero.
/// </summary>
public sealed class ReferenciasClienteTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public ReferenciasClienteTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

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

    private static async Task<string?> ErrorAsync(Task<HttpResponseMessage> peticion, HttpStatusCode esperado) => Texto(await JsonAsync(peticion, esperado), "codigo");

    private static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();

    private static string? Texto(JsonElement e, string campo) => e.GetProperty(campo).GetString();

    private static List<JsonElement> Lista(JsonElement e, string campo) => e.GetProperty(campo).EnumerateArray().ToList();

    private static async Task<Guid> ArticuloAsync(HttpClient c, string codigo, string nombre, string? barras = null) =>
        Id(await CrearAsync(c, "/productos", new { Referencia = codigo, Nombre = nombre, PrecioUnitario = 10m, Tipo = "Bien", Unidad = "ud", CodigoIva = "IVA21", CodigoBarras = barras }));

    private static Task<JsonElement> ReferirAsync(HttpClient c, Guid cliente, Guid producto, string codigo, string? nombre = null, string? barras = null, DateOnly? desde = null, DateOnly? hasta = null) =>
        CrearAsync(c, "/referencias-cliente", new { ClienteId = cliente, ProductoId = producto, Codigo = codigo, Nombre = nombre, CodigoBarras = barras, Desde = desde, Hasta = hasta });

    private static async Task<string> PdfAsync(HttpClient c, string ruta)
    {
        var r = await c.GetAsync(new Uri(ruta, UriKind.Relative));
        r.StatusCode.Should().Be(HttpStatusCode.OK);
        using var pdf = PdfDocument.Open(await r.Content.ReadAsByteArrayAsync());
        return new string(string.Concat(pdf.GetPages().Select(p => p.Text)).Where(ch => !char.IsWhiteSpace(ch)).ToArray());
    }

    private static List<(string?, string?)> Lineas(JsonElement documento) => Lista(documento, "lineas").Select(l => (Texto(l, "descripcion"), Texto(l, "referenciaCliente"))).ToList();

    private sealed record Caso(HttpClient Api, Guid Cliente, Guid Vino, Guid Aceite);

    private async Task<Caso> ConClienteAsync()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await CrearAsync(c, "/tipos-tercero", new { Nombre = "Cadena", Ambito = "Cliente" });
        var cliente = Id(await CrearAsync(c, "/clientes", new { Nombre = "Hipermercados del Sur SA", NifFiscal = "B44123453", Calle = "C/ Mayor 1", CodigoPostal = "44001", Poblacion = "Teruel", Tipo = "Cadena" }));
        return new Caso(c, cliente, await ArticuloAsync(c, "VIN", "Vino tinto crianza", "8410000000016"), await ArticuloAsync(c, "ACE", "Aceite virgen extra"));
    }

    [Fact]
    public async Task Del_presupuesto_a_la_rectificativa_sale_el_codigo_y_el_nombre_que_le_da_el_cliente()
    {
        var k = await ConClienteAsync();
        var referencia = await ReferirAsync(k.Api, k.Cliente, k.Vino, "HS-100200", "Tinto Selección Hiper");
        await ReferirAsync(k.Api, k.Cliente, k.Aceite, "HS-55");

        var presupuesto = await CrearAsync(k.Api, "/presupuestos", new
        {
            ClienteId = k.Cliente, Lineas = new object[] { new { ProductoId = k.Vino, Cantidad = 2m }, new { ProductoId = k.Aceite, Cantidad = 1m }, new { Descripcion = "Portes", Cantidad = 1m, PrecioUnitario = 5m, CodigoIva = "IVA21" } },
        });
        Lineas(presupuesto).Should().Equal(("Tinto Selección Hiper", "HS-100200"), ("Aceite virgen extra", "HS-55"), ("Portes", null));
        (await PdfAsync(k.Api, $"/presupuestos/{Id(presupuesto)}/pdf")).Should().Contain("TintoSelecciónHiperSuref.:HS-100200");

        // El cliente cambia de código entre la oferta y el pedido: el circuito sigue con el que se ofertó.
        await JsonAsync(k.Api.PutAsJsonAsync($"/referencias-cliente/{Id(referencia)}", new { ProductoId = k.Vino, Codigo = "NUEVO-1", Nombre = "Tinto nuevo" }));
        var pedido = await CrearAsync(k.Api, "/pedidos-venta/desde-presupuesto", new { PresupuestoId = Id(presupuesto) });
        Lineas(pedido)[0].Should().Be(("Tinto Selección Hiper", "HS-100200"));
        await JsonAsync(k.Api.PostAsync(new Uri($"/pedidos-venta/{Id(pedido)}/confirmar", UriKind.Relative), null));
        (await PdfAsync(k.Api, $"/pedidos-venta/{Id(pedido)}/pdf")).Should().Contain("Suref.:HS-100200");

        var albaran = await CrearAsync(k.Api, $"/pedidos-venta/{Id(pedido)}/entregar", new { Lineas = Lista(pedido, "lineas").Select(l => new { LineaPedidoId = Id(l), Cantidad = l.GetProperty("cantidad").GetDecimal() }) });
        Lineas(albaran)[1].Should().Be(("Aceite virgen extra", "HS-55"));
        (await PdfAsync(k.Api, $"/albaranes-venta/{Id(albaran)}/pdf")).Should().Contain("Suref.:HS-100200").And.Contain("Suref.:HS-55");

        var factura = await CrearAsync(k.Api, $"/pedidos-venta/{Id(pedido)}/facturar", new { });
        Lineas(factura).Should().Equal(("Tinto Selección Hiper", "HS-100200"), ("Aceite virgen extra", "HS-55"), ("Portes", null));
        (await PdfAsync(k.Api, $"/facturas/{Id(factura)}/pdf")).Should().Contain("Suref.:HS-100200");
        (await k.Api.GetStringAsync(new Uri($"/facturas/{Id(factura)}/facturae.xml", UriKind.Relative))).Should().Contain("<AdditionalLineItemInformation>Su referencia: HS-100200</AdditionalLineItemInformation>");

        var rectificativa = await CrearAsync(k.Api, $"/facturas/{Id(factura)}/rectificar", new
        {
            Motivo = "Devuelve una", Lineas = new[] { new { ProductoId = k.Vino, Cantidad = 1m, Descripcion = "Tinto Selección Hiper", PrecioUnitario = 10m, CodigoIva = "IVA21" } },
        });
        Lineas(rectificativa).Should().Equal(("Tinto Selección Hiper", "HS-100200"));

        // Una venta nueva lleva el de ahora, y la descripción que se escribe manda.
        var nueva = await CrearAsync(k.Api, "/facturas", new { ClienteId = k.Cliente, Lineas = new object[] { new { ProductoId = k.Vino, Cantidad = 1m }, new { ProductoId = k.Vino, Cantidad = 1m, Descripcion = "Vino de muestra" } } });
        Lineas(nueva).Should().Equal(("Tinto nuevo", "NUEVO-1"), ("Vino de muestra", "NUEVO-1"));
    }

    [Fact]
    public async Task La_del_cliente_va_por_delante_de_la_de_su_tipo_y_cada_una_vale_en_sus_fechas()
    {
        var k = await ConClienteAsync();
        var tipo = Id((await LeerAsync(k.Api, "/tipos-tercero")).EnumerateArray().Single(t => Texto(t, "nombre") == "Cadena"));
        await CrearAsync(k.Api, "/referencias-cliente", new { TipoClienteId = tipo, ProductoId = k.Vino, Codigo = "CADENA-1" });
        await CrearAsync(k.Api, "/referencias-cliente", new { TipoClienteId = tipo, ProductoId = k.Aceite, Codigo = "CADENA-2", Nombre = "Aceite cadena" });

        async Task<List<string?>> DeHoyAsync(DateOnly? fecha = null) => (await CrearAsync(k.Api, "/precios-venta", new
        {
            ClienteId = k.Cliente, Fecha = fecha, Lineas = new[] { new { ProductoId = k.Vino, Cantidad = 1m }, new { ProductoId = k.Aceite, Cantidad = 1m } },
        })).EnumerateArray().Select(p => p.GetProperty("delCliente") is { ValueKind: JsonValueKind.Object } s ? Texto(s, "codigo") : null).ToList();

        (await DeHoyAsync()).Should().Equal("CADENA-1", "CADENA-2");
        await ReferirAsync(k.Api, k.Cliente, k.Vino, "SUYA-1");
        (await DeHoyAsync()).Should().Equal("SUYA-1", "CADENA-2");

        // Desde la semana que viene, otra.
        await ReferirAsync(k.Api, k.Cliente, k.Vino, "SUYA-2", desde: Ayudas.Hoy.AddDays(7));
        (await DeHoyAsync()).Should().Equal("SUYA-1", "CADENA-2");
        (await DeHoyAsync(Ayudas.Hoy.AddDays(7))).Should().Equal("SUYA-2", "CADENA-2");
        (await ErrorAsync(k.Api.PostAsJsonAsync("/referencias-cliente", new { ClienteId = k.Cliente, ProductoId = k.Vino, Codigo = "OTRA", Desde = Ayudas.Hoy.AddDays(7) }), HttpStatusCode.Conflict)).Should().Be("referencia_cliente.misma_fecha");
        (await ErrorAsync(k.Api.PostAsJsonAsync("/referencias-cliente", new { ClienteId = k.Cliente, ProductoId = k.Vino, Codigo = "OTRA" }), HttpStatusCode.Conflict)).Should().Be("referencia_cliente.misma_fecha");

        var suyas = await LeerAsync(k.Api, $"/referencias-cliente?clienteId={k.Cliente}");
        (Texto(suyas, "nombre"), Texto(suyas, "tipo"), suyas.GetProperty("deSuTipo").GetInt32()).Should().Be(("Hipermercados del Sur SA", "Cadena", 2));
        Lista(suyas, "referencias").Select(r => (Texto(r, "codigo"), r.GetProperty("vigente").GetBoolean())).Should().Equal(("SUYA-2", false), ("SUYA-1", true));
        (await LeerAsync(k.Api, $"/productos/{k.Vino}/referencias-cliente")).EnumerateArray().Select(r => (Texto(r, "dueno"), Texto(r, "codigo"))).Should()
            .Equal(("Hipermercados del Sur SA", "SUYA-2"), ("Hipermercados del Sur SA", "SUYA-1"), ("Cadena", "CADENA-1"));

        // Lo que se usa no se puede perder de vista al borrar: el tipo las cuenta y el cliente se las lleva.
        Lista(await LeerAsync(k.Api, $"/tipos-tercero/{tipo}/uso"), "otros").Select(o => (Texto(o, "origen"), o.GetProperty("cantidad").GetInt32())).Should().Contain(("referencia_articulo", 2));
        (await k.Api.DeleteAsync(new Uri($"/clientes/{k.Cliente}", UriKind.Relative))).IsSuccessStatusCode.Should().BeTrue();
        (await LeerAsync(k.Api, $"/productos/{k.Vino}/referencias-cliente")).EnumerateArray().Select(r => Texto(r, "codigo")).Should().Equal("CADENA-1");
        (await k.Api.DeleteAsync(new Uri($"/productos/{k.Aceite}", UriKind.Relative))).IsSuccessStatusCode.Should().BeTrue("sus referencias se van con él");
    }

    [Fact]
    public async Task El_articulo_se_encuentra_por_el_codigo_el_nombre_o_el_codigo_de_barras_del_cliente()
    {
        var k = await ConClienteAsync();
        await ReferirAsync(k.Api, k.Cliente, k.Vino, "HS-100200", "Tinto Selección Hiper", "4006381333931");
        Task<HttpResponseMessage> PorCodigo(string codigo, bool conCliente = true) => k.Api.GetAsync(new Uri($"/productos/por-codigo?codigo={codigo}{(conCliente ? $"&clienteId={k.Cliente}" : "")}", UriKind.Relative));

        foreach (var codigo in new[] { "hs-100200", "4006381333931", "8410000000016", "VIN" })
        {
            var leido = await JsonAsync(PorCodigo(codigo));
            Id(leido.GetProperty("producto")).Should().Be(k.Vino, codigo);
            Texto(leido.GetProperty("delCliente"), "codigo").Should().Be("HS-100200");
        }

        (await ErrorAsync(PorCodigo("HS-100200", conCliente: false), HttpStatusCode.NotFound)).Should().Be("producto.codigo_no_encontrado");

        var buscados = await LeerAsync(k.Api, $"/productos/buscar?texto=hiper&clienteId={k.Cliente}");
        var encontrado = Lista(buscados, "elementos").Should().ContainSingle().Subject;
        (Id(encontrado), Texto(encontrado.GetProperty("delCliente"), "nombre")).Should().Be((k.Vino, "Tinto Selección Hiper"));
        Lista(await LeerAsync(k.Api, "/productos/buscar?texto=hiper"), "elementos").Should().BeEmpty();

        // «ACE» es nuestro aceite, pero este cliente llama así al vino: se dice en lugar de elegir uno.
        await ReferirAsync(k.Api, k.Cliente, k.Vino, "ACE", desde: Ayudas.Hoy);
        var duda = await JsonAsync(PorCodigo("ACE"), HttpStatusCode.Conflict);
        Texto(duda, "codigo").Should().Be("producto.codigo_de_varios");
        Texto(duda, "title").Should().Contain("Aceite virgen extra").And.Contain("Vino tinto crianza");
        (await ErrorAsync(PorCodigo("HS-100200"), HttpStatusCode.NotFound)).Should().Be("producto.codigo_no_encontrado", "ya no es el que usa");
    }

    [Fact]
    public async Task Se_copian_de_otro_cliente_y_se_avisa_si_repite_codigo()
    {
        var k = await ConClienteAsync();
        await ReferirAsync(k.Api, k.Cliente, k.Vino, "A1", "Vino A", hasta: Ayudas.Hoy.AddDays(30));
        await ReferirAsync(k.Api, k.Cliente, k.Aceite, "A1");
        Lista(await LeerAsync(k.Api, $"/referencias-cliente?clienteId={k.Cliente}"), "referencias").Select(r => (Texto(r, "articulo"), Texto(r, "repetida"))).Should()
            .BeEquivalentTo([("Aceite virgen extra", "Vino tinto crianza"), ("Vino tinto crianza", "Aceite virgen extra")]);

        var otro = Id(await CrearAsync(k.Api, "/clientes", new { Nombre = "Hiper Norte SA" }));
        await ReferirAsync(k.Api, otro, k.Aceite, "N-9");
        var copia = await CrearAsync(k.Api, "/referencias-cliente/copia", new { ClienteId = otro, DeClienteId = k.Cliente });
        (copia.GetProperty("copiadas").GetInt32(), copia.GetProperty("yaTenia").GetInt32()).Should().Be((1, 1));
        Lista(await LeerAsync(k.Api, $"/referencias-cliente?clienteId={otro}"), "referencias").Select(r => (Texto(r, "codigo"), Texto(r, "nombre"))).Should().Equal(("N-9", null), ("A1", "Vino A"));
        (await ErrorAsync(k.Api.PostAsJsonAsync("/referencias-cliente/copia", new { ClienteId = otro, DeClienteId = otro }), HttpStatusCode.BadRequest)).Should().Be("referencia_cliente.mismo_origen");
    }

    [Fact]
    public async Task Se_importan_del_fichero_del_cliente_y_antes_se_ve_que_cambia()
    {
        var k = await ConClienteAsync();
        await ReferirAsync(k.Api, k.Cliente, k.Aceite, "VIEJO", "Aceite club");
        // En el fichero del cliente, el proveedor somos nosotros.
        var csv = Convert.ToBase64String(Encoding.UTF8.GetBytes(
            "Código;Código proveedor;EAN;Descripción\nH-1;;8410000000016;Tinto club\nH-2;ACE;;\nH-3;NOEXISTE;;Nada\nH-4;VIN;;Repetido\n;ACE;;Sin código\n"));
        Task<JsonElement> ImportarAsync(bool previsualizar, DateOnly? desde = null) => CrearAsync(k.Api, "/referencias-cliente/importar", new
        {
            ClienteId = k.Cliente, ContenidoBase64 = csv, Previsualizar = previsualizar, Desde = desde,
        });

        var previa = (await ImportarAsync(true)).GetProperty("referencias");
        Lista(previa, "filas").Select(f => (f.GetProperty("fila").GetInt32(), Texto(f, "estado"), Texto(f, "antes"))).Should()
            .Equal((2, "Nueva", null), (3, "Cambia", "VIEJO"), (4, "SinArticulo", null), (5, "Error", null), (6, "Error", null));
        (previa.GetProperty("cambian").GetInt32(), previa.GetProperty("aplicadas").GetBoolean()).Should().Be((2, false));
        Lista(await LeerAsync(k.Api, $"/referencias-cliente?clienteId={k.Cliente}"), "referencias").Should().ContainSingle("solo se ha mirado");

        await ImportarAsync(false);
        Lista(await LeerAsync(k.Api, $"/referencias-cliente?clienteId={k.Cliente}"), "referencias").Select(r => (Texto(r, "codigo"), Texto(r, "nombre"))).Should()
            .Equal(("H-2", "Aceite club"), ("H-1", "Tinto club"));
        Lista((await ImportarAsync(true)).GetProperty("referencias"), "filas").Take(2).Select(f => Texto(f, "estado")).Should().Equal("Igual", "Igual");

        // Las columnas se reconocen por su nombre; si falta alguna, se dice cuál.
        var solo = await CrearAsync(k.Api, "/referencias-cliente/importar", new { ClienteId = k.Cliente, ContenidoBase64 = Convert.ToBase64String(Encoding.UTF8.GetBytes("Código;Su referencia;Su nombre\nVIN;Z-1;Zeta\n")) });
        Lista(solo.GetProperty("referencias"), "filas").Select(f => (Texto(f, "codigo"), Texto(f, "antes"))).Should().Equal(("Z-1", "H-1"));
        var sinSuyo = Convert.ToBase64String(Encoding.UTF8.GetBytes("Código;Unidades\nVIN;4\n"));
        Texto(await CrearAsync(k.Api, "/referencias-cliente/importar", new { ClienteId = k.Cliente, ContenidoBase64 = sinSuyo }), "falta").Should().Contain("el código que da el cliente");
        var aMano = await CrearAsync(k.Api, "/referencias-cliente/importar", new { ClienteId = k.Cliente, ContenidoBase64 = sinSuyo, Mapa = new { Codigo = 0, CodigoCliente = 1 } });
        Lista(aMano.GetProperty("referencias"), "filas").Select(f => Texto(f, "codigo")).Should().Equal("4");

        // Con fecha, la de ahora sigue hasta ese día.
        var desde = Ayudas.Hoy.AddDays(10);
        await CrearAsync(k.Api, "/referencias-cliente/importar", new
        {
            ClienteId = k.Cliente, Previsualizar = false, Desde = desde, ContenidoBase64 = ImportacionExcelEndpointsTests.XlsxBase64([["Nuestro código", "Código cliente"], ["VIN", "2027-1"]]),
        });
        Lista(await LeerAsync(k.Api, $"/referencias-cliente?clienteId={k.Cliente}"), "referencias").Where(r => Texto(r, "articulo") == "Vino tinto crianza")
            .Select(r => (Texto(r, "codigo"), Texto(r, "desde"), r.GetProperty("vigente").GetBoolean())).Should().Equal(("2027-1", desde.ToString("yyyy-MM-dd"), false), ("H-1", null, true));
    }

    [Fact]
    public async Task Solo_las_ve_su_grupo_y_solo_las_cambia_quien_gestiona_articulos()
    {
        var k = await ConClienteAsync();
        var referencia = Id(await ReferirAsync(k.Api, k.Cliente, k.Vino, "A1"));
        var (otro, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await otro.GetAsync(new Uri($"/referencias-cliente?clienteId={k.Cliente}", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await otro.DeleteAsync(new Uri($"/referencias-cliente/{referencia}", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ErrorAsync(k.Api.PostAsJsonAsync("/referencias-cliente", new { ProductoId = k.Vino, Codigo = "X" }), HttpStatusCode.BadRequest)).Should().Be("referencia_cliente.sin_dueno");
        (await k.Api.DeleteAsync(new Uri($"/referencias-cliente/{referencia}", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.NoContent);
        Lista(await LeerAsync(k.Api, $"/referencias-cliente?clienteId={k.Cliente}"), "referencias").Should().BeEmpty();
    }

    [Fact]
    public async Task La_lista_de_precios_y_el_portal_del_cliente_llevan_su_codigo_y_su_nombre()
    {
        var k = await ConClienteAsync();
        await ReferirAsync(k.Api, k.Cliente, k.Vino, "HS-100200", "Tinto Selección Hiper");
        await CrearAsync(k.Api, "/productos", new { Referencia = "MAT", Nombre = "Corcho en bruto", PrecioUnitario = 1m, Tipo = "Bien", Unidad = "ud", CodigoIva = "IVA21", SeVende = false });

        var lista = Lista(await LeerAsync(k.Api, $"/informes/precios-venta?cliente={k.Cliente}&texto=hs-1002"), "grupos").SelectMany(g => Lista(g, "precios")).Single();
        (Texto(lista, "referencia"), Texto(lista.GetProperty("delCliente"), "codigo")).Should().Be(("VIN", "HS-100200"));
        (await PdfAsync(k.Api, $"/informes/precios-venta/pdf?cliente={k.Cliente}")).Should().Contain("Sureferencia").And.Contain("HS-100200").And.Contain("TintoSelecciónHiper").And.NotContain("Vinotintocrianza");
        (await PdfAsync(k.Api, "/informes/precios-venta/pdf")).Should().NotContain("Sureferencia").And.Contain("Vinotintocrianza");

        var acceso = await CrearAsync(k.Api, $"/clientes/{k.Cliente}/portal/acceso", new { DiasValidez = 30 });
        var portal = _fabrica.CreateClient();
        portal.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", Texto(acceso, "token"));
        var catalogo = (await LeerAsync(portal, "/portal/catalogo")).EnumerateArray().ToList();
        catalogo.Select(a => (Texto(a, "nombre"), Texto(a, "suReferencia"))).Should().Equal(("Aceite virgen extra", null), ("Tinto Selección Hiper", "HS-100200"));
        var pedido = Id(await CrearAsync(portal, "/portal/pedidos", new { Lineas = new[] { new { ProductoId = k.Vino, Cantidad = 2m } } }));
        Lineas(await LeerAsync(k.Api, $"/pedidos-venta/{pedido}")).Should().Equal(("Tinto Selección Hiper", "HS-100200"));
    }
}
