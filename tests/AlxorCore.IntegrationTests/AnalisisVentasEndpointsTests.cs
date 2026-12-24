using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using UglyToad.PdfPig;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>V5b: análisis de ventas, albaranes, pedidos, presupuestos y devoluciones por las dimensiones y las medidas que se elijan.</summary>
public sealed class AnalisisVentasEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public AnalisisVentasEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private static readonly DateOnly Enero = new(Ayudas.Hoy.Year, 1, 1);
    private static readonly DateOnly Diciembre = new(Ayudas.Hoy.Year, 12, 31);

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage r)
    {
        r.IsSuccessStatusCode.Should().BeTrue("{0} {1}", r.RequestMessage!.RequestUri, await r.Content.ReadAsStringAsync());
        return await r.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<JsonElement> CrearAsync(HttpClient c, string ruta, object datos) => await JsonAsync(await c.PostAsJsonAsync(ruta, datos));

    private static async Task<JsonElement> LeerAsync(HttpClient c, string ruta) => await JsonAsync(await c.GetAsync(ruta));

    private static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();

    private static decimal? N(JsonElement e) => e.ValueKind == JsonValueKind.Null ? null : e.GetDecimal();

    private static string? T(JsonElement e, string nombre) => e.GetProperty(nombre).GetString();

    private static JsonElement[] L(JsonElement e, string nombre) => e.GetProperty(nombre).EnumerateArray().ToArray();

    /// <summary>Una fila del resultado: su nivel, su nombre y sus medidas.</summary>
    private sealed record Fila(int Nivel, string Nombre, string? Codigo, decimal?[] Medidas, decimal?[] Anteriores);

    private static List<Fila> Filas(JsonElement resultado) => L(resultado, "filas").Select(f => new Fila(
        f.GetProperty("nivel").GetInt32(), T(f.GetProperty("valor"), "nombre")!, T(f.GetProperty("valor"), "codigo"), L(f, "medidas").Select(N).ToArray(),
        f.GetProperty("anteriores").ValueKind == JsonValueKind.Null ? [] : L(f, "anteriores").Select(N).ToArray())).ToList();

    private static async Task<List<Fila>> ConsultarAsync(HttpClient c, object consulta) => Filas(await CrearAsync(c, "/informes/analisis/consulta", consulta));

    private static object Consulta(string datos, string[] filas, string[] medidas, object[]? filtros = null, string? comparar = null) =>
        new { Datos = datos, Filas = filas, Medidas = medidas, Desde = Enero, Hasta = Diciembre, Filtros = filtros, Comparar = comparar ?? "Ninguna" };

    private static async Task<string> RechazoAsync(HttpClient c, string ruta, object datos)
    {
        var r = await c.PostAsJsonAsync(ruta, datos);
        r.StatusCode.Should().Be(HttpStatusCode.BadRequest, await r.Content.ReadAsStringAsync());
        return T(await r.Content.ReadFromJsonAsync<JsonElement>(), "codigo")!;
    }

    private sealed record Datos(Guid Bar, Guid Lisboa, Guid Naranja, Guid Comercial);

    /// <summary>Dos clientes, un comercial con el 5 %, y un artículo de 2 € que cuesta 1,20 €, pesa medio kilo y va en cajas de 20, en Fruta › Cítricos.</summary>
    private static async Task<Datos> PrepararAsync(HttpClient c)
    {
        var comercial = Id(await CrearAsync(c, "/comerciales", new { Nombre = "Laura Gil", ComisionPorcentaje = 5m }));
        var zona = Id(await CrearAsync(c, "/zonas-reparto", new { Codigo = "N1", Nombre = "Ruta Norte" }));
        var bar = Id(await CrearAsync(c, "/clientes", new { Nombre = "Bar Avenida", NifFiscal = Ayudas.GenerarNif(), Provincia = "Murcia", ComercialId = comercial, ZonaRepartoId = zona }));
        var lisboa = Id(await CrearAsync(c, "/clientes", new { Nombre = "Frutas Lisboa", NifFiscal = Ayudas.GenerarNif(), Pais = "PT" }));
        var fruta = Id(await CrearAsync(c, "/familias", new { Nombre = "Fruta" }));
        var citricos = Id(await CrearAsync(c, "/familias", new { Nombre = "Cítricos", PadreId = fruta }));
        var naranja = Id(await CrearAsync(c, "/productos", new
        {
            Referencia = "NAR", Nombre = "Naranja de mesa", PrecioUnitario = 2m, PrecioCompra = 1.2m, CodigoIva = "IVA4", Tipo = "Bien", PesoNeto = 0.5m, FamiliaId = citricos, Unidades = new[] { new { Unidad = "caja", Cantidad = 20m } }, UnidadBulto = "caja", ControlarStock = true, StockInicial = 1000m,
        }));
        return new Datos(bar, lisboa, naranja, comercial);
    }

    private static object Linea(Guid articulo, decimal cantidad, decimal precio = 2m) => new { ProductoId = articulo, Cantidad = cantidad, PrecioUnitario = precio, CodigoIva = "IVA4" };

    [Fact]
    public async Task Las_ventas_cuentan_lo_mismo_que_los_demas_informes_y_cada_concepto_va_con_su_articulo()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var d = await PrepararAsync(c);

        // El año pasado compraron los dos; este, solo el bar.
        var antes = Enero.AddDays(-20);
        await CrearAsync(c, "/facturas", new { ClienteId = d.Bar, FechaEmision = antes, Lineas = new[] { Linea(d.Naranja, 50m) } });
        await CrearAsync(c, "/facturas", new { ClienteId = d.Lisboa, FechaEmision = antes, Lineas = new[] { Linea(d.Naranja, 100m) } });
        var factura = await CrearAsync(c, "/facturas", new
        {
            ClienteId = d.Bar, Lineas = new[] { Linea(d.Naranja, 100m) },
            Cargos = new object[] { new { Concepto = "Etiquetado", Calculo = "Importe", Valor = 10m, Destino = "Aparte", Linea = 1 }, new { Concepto = "Portes", Calculo = "Importe", Valor = 15m, Destino = "Aparte", CodigoIva = "IVA21" } },
        });

        var total = (await ConsultarAsync(c, Consulta("ventas", ["articulo"], ["base", "conceptos", "coste", "margen", "margen_pct", "comision", "cantidad", "kilos", "bultos", "facturas"])));
        total[0].Medidas.Should().Equal(225m, 25m, 120m, 105m, 46.67m, 11.25m, 100m, 50m, 5m, 1m);
        total.Skip(1).Select(f => (f.Codigo, f.Nombre, f.Medidas[0], f.Medidas[6])).Should().Equal([("NAR", "Naranja de mesa", 210m, 100m), (null, "Portes", 15m, 0m)], "el etiquetado es de las naranjas y no son unidades");
        (await ConsultarAsync(c, Consulta("ventas", ["familia_principal", "familia"], ["base"]))).Skip(1).Select(f => (f.Nivel, f.Nombre, f.Medidas[0])).Should()
            .Equal((1, "Fruta", 210m), (2, "Cítricos", 210m), (1, "Sin familia principal", 15m), (2, "Sin familia", 15m));
        (await ConsultarAsync(c, Consulta("ventas", ["comercial", "zona", "provincia"], ["base"]))).Select(f => f.Nombre).Should().Equal("Total", "Laura Gil", "Ruta Norte", "Murcia");

        // Con el año pasado al lado sale también quien ya no compra.
        (await ConsultarAsync(c, Consulta("ventas", ["cliente"], ["base"], comparar: "AnioAnterior"))).Select(f => (f.Nombre, f.Medidas[0], f.Anteriores[0])).Should()
            .Equal(("Total", 225m, 300m), ("Bar Avenida", 225m, 100m), ("Frutas Lisboa", 0m, 200m));
        (await ConsultarAsync(c, new { Datos = "ventas", Filas = new[] { "mercado", "pais" }, Medidas = new[] { "base" } })).Select(f => (f.Nombre, f.Medidas[0])).Should()
            .Equal(("Total", 525m), ("Nacional", 325m), ("España", 325m), ("Unión Europea", 200m), ("Portugal", 200m));

        // Una rectificativa por sustitución cuenta por la diferencia y una por diferencias, por lo suyo: 80 naranjas a 2 €, y 5 € menos después.
        var naranjas = L(factura, "lineas")[0];
        var nueva = await CrearAsync(c, "/facturas/rectificar", new { FacturaIds = new[] { Id(factura) }, Metodo = "Sustitucion", Causa = "ErrorImporte", Lineas = new object[] { new { LineaId = Id(naranjas), Cantidad = 80m, PrecioUnitario = 2m } } });
        var baseNueva = nueva.GetProperty("baseImponible").GetDecimal();
        var tras = await ConsultarAsync(c, Consulta("ventas", ["cliente"], ["base", "margen", "comision", "facturas", "rectificativas", "cantidad"]));
        tras[0].Medidas[0].Should().Be(baseNueva);
        (tras[0].Medidas[3], tras[0].Medidas[4], tras[0].Medidas[5]).Should().Be((1m, 1m, 80m));

        // Lo mismo que dicen el margen por cliente, el del comercial y sus comisiones.
        var periodo = $"desde={Enero:yyyy-MM-dd}&hasta={Diciembre:yyyy-MM-dd}";
        var margen = await LeerAsync(c, $"/informes/margen-cliente?{periodo}");
        (margen.GetProperty("ingresos").GetDecimal(), margen.GetProperty("margen").GetDecimal()).Should().Be((tras[0].Medidas[0]!.Value, tras[0].Medidas[1]!.Value));
        (await LeerAsync(c, $"/informes/comisiones?{periodo}")).GetProperty("comisionTotal").GetDecimal().Should().Be(tras[0].Medidas[2]);
        L(await LeerAsync(c, $"/informes/ventas-articulo?{periodo}"), "articulos").Select(a => (T(a, "descripcion"), a.GetProperty("unidades").GetDecimal())).Should().Contain(("Naranja de mesa", 80m)).And.NotContain(a => a.Item1 == "Etiquetado");

        // Un ticket cambiado por una factura se cuenta una vez, y es de quien tiene la factura.
        var ticket = await CrearAsync(c, "/tickets", new { Lineas = new[] { new { Descripcion = "Encargo", Cantidad = 1m, PrecioConIva = 121m, CodigoIva = "IVA21" } }, Cobros = new[] { new { Metodo = "Efectivo", Importe = 121m } } });
        await CrearAsync(c, "/tickets/canje", new { ClienteId = d.Lisboa, TicketIds = new[] { Id(ticket) } });
        (await ConsultarAsync(c, Consulta("ventas", ["cliente", "origen"], ["base"], [new { Dimension = "origen", Valores = new[] { "Mostrador" } }]))).Select(f => (f.Nombre, f.Medidas[0])).Should()
            .Equal(("Total", 100m), ("Frutas Lisboa", 100m), ("Venta de mostrador", 100m));
    }

    [Fact]
    public async Task Los_pedidos_albaranes_presupuestos_y_devoluciones_tienen_sus_medidas()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var d = await PrepararAsync(c);
        var hoy = Ayudas.Hoy;

        var presupuesto = Id(await CrearAsync(c, "/presupuestos", new
        {
            ClienteId = d.Bar, Validez = hoy.AddDays(20), Lineas = new[] { Linea(d.Naranja, 100m) }, Cargos = new[] { new { Concepto = "Portes", Calculo = "Importe", Valor = 15m, Destino = "Aparte", CodigoIva = "IVA21" } },
        }));
        var rechazado = Id(await CrearAsync(c, "/presupuestos", new { ClienteId = d.Lisboa, Validez = hoy.AddDays(20), Lineas = new[] { Linea(d.Naranja, 50m) } }));
        await JsonAsync(await c.PostAsJsonAsync($"/presupuestos/{rechazado}/rechazar", new { Motivo = "Precio" }));
        var pedido = await CrearAsync(c, "/pedidos-venta/desde-presupuesto", new { PresupuestoId = presupuesto });
        await JsonAsync(await c.PostAsync($"/pedidos-venta/{Id(pedido)}/confirmar", null));
        var albaran = await JsonAsync(await c.PostAsJsonAsync($"/pedidos-venta/{Id(pedido)}/entregar", new { Lineas = new[] { new { LineaPedidoId = Id(L(pedido, "lineas")[0]), Cantidad = 60m } } }));

        (await ConsultarAsync(c, Consulta("presupuestos", ["comercial"], ["importe", "aceptado", "rechazado", "conversion", "conversion_numero"]))).Select(f => (f.Nombre, string.Join('|', f.Medidas))).Should()
            .Equal(("Total", "315.00|215.00|100.00|68.25|50.00"), ("Laura Gil", "215.00|215.00|0|100.00|100.00"), ("Sin comercial", "100.00|0|100.00|0.00|0.00"));
        (await ConsultarAsync(c, Consulta("presupuestos", ["articulo"], ["importe"]))).Select(f => (f.Nombre, f.Medidas[0])).Should().Contain(("Conceptos adicionales", 15m));

        var servicio = (await ConsultarAsync(c, Consulta("pedidos", ["estado"], ["importe", "servido", "pendiente", "por_facturar", "servicio", "cantidad_pendiente", "kilos_pendientes"])));
        servicio.Select(f => f.Nombre).Should().Equal("Total", "Pendiente de servir");
        servicio[1].Medidas.Should().Equal(200m, 120m, 80m, 200m, 60m, 40m, 20m);

        var entregas = await ConsultarAsync(c, Consulta("albaranes", ["cliente"], ["importe", "facturado", "pendiente", "margen", "kilos", "bultos", "albaranes"]));
        entregas[1].Medidas.Should().Equal(120m, 0m, 120m, 48m, 30m, 3m, 1m);

        // Vuelven 10 antes de facturar: ni son devoluciones por abonar ni quedan por facturar.
        var albaranId = albaran.TryGetProperty("id", out var suyo) ? suyo.GetGuid() : L(await LeerAsync(c, "/albaranes-venta"), "albaranes").Single().GetProperty("id").GetGuid();
        var linea = Id(L(await LeerAsync(c, $"/albaranes-venta/{albaranId}"), "lineas")[0]);
        var motivo = (await LeerAsync(c, "/motivos-incidencia"))[0];
        await CrearAsync(c, "/devoluciones-venta", new { MotivoId = Id(motivo), Recibida = true, Lineas = new[] { new { Cantidad = 10m, AlbaranId = albaranId, LineaAlbaranId = linea } } });
        (await ConsultarAsync(c, Consulta("devoluciones", ["motivo", "articulo"], ["importe", "cantidad", "kilos", "devoluciones"]))).Select(f => (f.Nombre, f.Medidas[0], f.Medidas[2])).Should()
            .Equal(("Total", 20m, 5m), (T(motivo, "nombre")!, 20m, 5m), ("Naranja de mesa", 20m, 5m));
        (await ConsultarAsync(c, Consulta("albaranes", ["cliente"], ["pendiente", "importe_devuelto"])))[1].Medidas.Should().Equal(100m, 20m);

        // El nivel de servicio pesa cada línea por su importe: mil bolsas sin servir no hunden el de un pedido de cajas.
        var bolsas = await CrearAsync(c, "/pedidos-venta", new { ClienteId = d.Lisboa, Lineas = new[] { new { Descripcion = "Bolsas", Cantidad = 1000m, PrecioUnitario = 0.04m, CodigoIva = "IVA21" } } });
        await JsonAsync(await c.PostAsync($"/pedidos-venta/{Id(bolsas)}/confirmar", null));
        (await ConsultarAsync(c, Consulta("pedidos", ["cliente"], ["importe", "servicio", "dias"]))).Select(f => (f.Medidas[0], f.Medidas[1], f.Medidas[2])).Should().Equal((240m, 50m, 0m), (200m, 60m, 0m), (40m, 0m, null));
    }

    [Fact]
    public async Task Toda_dimension_y_toda_medida_se_pueden_consultar_en_filas_en_columnas_y_en_un_filtro()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var d = await PrepararAsync(c);
        await CrearAsync(c, "/facturas", new { ClienteId = d.Bar, Lineas = new[] { Linea(d.Naranja, 10m) } });
        await CrearAsync(c, "/albaranes-venta", new { ClienteId = d.Bar, Lineas = new[] { Linea(d.Naranja, 10m) } });
        await CrearAsync(c, "/presupuestos", new { ClienteId = d.Bar, Validez = Ayudas.Hoy.AddDays(20), Lineas = new[] { Linea(d.Naranja, 10m) } });
        await JsonAsync(await c.PostAsync($"/pedidos-venta/{Id(await CrearAsync(c, "/pedidos-venta", new { ClienteId = d.Bar, FechaEntrega = Ayudas.Hoy, Lineas = new[] { Linea(d.Naranja, 10m) } }))}/confirmar", null));

        var catalogo = await LeerAsync(c, "/informes/analisis/catalogo?area=ventas");
        L(catalogo, "informes").Should().HaveCountGreaterThan(30);
        foreach (var datos in L(catalogo, "datos"))
        {
            var clave = T(datos, "clave")!;
            var medidas = L(datos, "medidas").Select(m => T(m, "clave")!).ToList();
            foreach (var fecha in L(datos, "fechas"))
            {
                foreach (var tanda in medidas.Chunk(12))
                {
                    await CrearAsync(c, "/informes/analisis/consulta", new { Datos = clave, Filas = new[] { "mes" }, Medidas = tanda, Columna = "cliente", Fecha = T(fecha, "clave"), Desde = Enero, Hasta = Diciembre, Comparar = "PeriodoAnterior" });
                }
            }

            foreach (var dimension in L(datos, "dimensiones").Select(x => T(x, "clave")!))
            {
                var medida = medidas[0];
                var filas = await ConsultarAsync(c, new { Datos = clave, Filas = new[] { dimension }, Medidas = new[] { medida }, Condiciones = new[] { new { Medida = medida, Operador = "MayorQue", Valor = -1m } }, Participacion = true });
                var valores = (await LeerAsync(c, $"/informes/analisis/{clave}/valores?dimension={dimension}")).EnumerateArray().Select(v => v.GetProperty("valor")).ToList();
                valores.Select(v => T(v, "nombre")).Should().BeEquivalentTo(filas.Skip(1).Select(f => f.Nombre), "{0} de {1}", dimension, clave);

                // Filtrando por cada valor sale lo suyo, y se ven sus registros.
                foreach (var valor in valores)
                {
                    var filtro = new { Dimension = dimension, Valores = new[] { T(valor, "clave") ?? "" } };
                    var registros = await CrearAsync(c, "/informes/analisis/registros", new { Datos = clave, Filas = new[] { dimension }, Medidas = new[] { medida }, Filtros = new[] { filtro } });
                    L(registros, "filas").Should().NotBeEmpty("{0} de {1}", dimension, clave);
                }
            }
        }
    }

    [Fact]
    public async Task Los_registros_de_una_cifra_y_sus_salidas()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var d = await PrepararAsync(c);
        var factura = await CrearAsync(c, "/facturas", new { ClienteId = d.Bar, Lineas = new[] { Linea(d.Naranja, 10m), Linea(d.Naranja, 5m, 3m) } });
        await CrearAsync(c, "/facturas", new { ClienteId = d.Lisboa, Lineas = new[] { Linea(d.Naranja, 7m) } });

        var consulta = Consulta("ventas", ["cliente"], ["base", "margen_pct"], [new { Dimension = "cliente", Operador = "Contiene", Valores = new[] { "AVENIDA" } }]);
        var registros = await CrearAsync(c, "/informes/analisis/registros", consulta);
        (T(registros, "documento"), registros.GetProperty("registros").GetInt32()).Should().Be(("facturas", 2));
        L(registros, "filas").Should().OnlyContain(f => f.GetProperty("documentoId").GetGuid() == Id(factura));
        var columna = L(registros, "columnas").ToList().FindIndex(x => T(x, "nombre") == "Base imponible");
        L(registros, "totales")[columna].GetDecimal().Should().Be(35m);

        // Con una condición, los registros del total son los de los grupos que la cumplen: Lisboa compró 14 €.
        var mayores = new { Datos = "ventas", Filas = new[] { "cliente" }, Medidas = new[] { "base" }, Condiciones = new[] { new { Medida = "base", Operador = "MayorQue", Valor = 20m } } };
        (await ConsultarAsync(c, mayores)).Select(f => (f.Nombre, f.Medidas[0])).Should().Equal(("Total", 35m), ("Bar Avenida", 35m));
        (await CrearAsync(c, "/informes/analisis/registros", mayores)).GetProperty("registros").GetInt32().Should().Be(2);

        var peticion = new { Consulta = consulta, Titulo = "Ventas del bar" };
        var pdf = await c.PostAsJsonAsync("/informes/analisis/pdf", peticion);
        pdf.Content.Headers.ContentDisposition!.FileName.Should().Be($"ventas-del-bar-{Ayudas.Hoy:yyyyMMdd}.pdf");
        using (var documento = PdfDocument.Open(await pdf.Content.ReadAsByteArrayAsync()))
        {
            string.Join(' ', documento.GetPages().SelectMany(p => p.GetWords()).Select(w => w.Text)).Should().Contain("VENTAS DEL BAR").And.Contain("contiene: AVENIDA").And.Contain("Bar Avenida 35,00");
        }

        var csv = Encoding.UTF8.GetString(await (await c.PostAsJsonAsync("/informes/analisis/csv", peticion)).Content.ReadAsByteArrayAsync());
        csv.Should().Contain("Código cliente;Cliente;Base imponible;Margen %").And.Contain(";Bar Avenida;35;");
        foreach (var ruta in new[] { "excel", "registros/excel" })
        {
            var excel = await c.PostAsJsonAsync($"/informes/analisis/{ruta}", peticion);
            excel.IsSuccessStatusCode.Should().BeTrue(await excel.Content.ReadAsStringAsync());
            using var libro = new System.IO.Compression.ZipArchive(await excel.Content.ReadAsStreamAsync());
            using var hoja = new StreamReader(libro.GetEntry("xl/worksheets/sheet1.xml")!.Open());
            (await hoja.ReadToEndAsync()).Should().Contain(">35</");
        }

        (await RechazoAsync(c, "/informes/analisis/consulta", Consulta("ventas", ["color"], ["base"]))).Should().Be("analisis.dimension");
        (await RechazoAsync(c, "/informes/analisis/excel", new { Consulta = Consulta("ventas", ["cliente"], ["color"]) })).Should().Be("analisis.medida");

        // Otra empresa no ve nada de esta, ni con sus identificadores.
        var (otra, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var ajeno = await ConsultarAsync(otra, Consulta("ventas", ["cliente"], ["base"], [new { Dimension = "cliente", Valores = new[] { d.Bar.ToString() } }]));
        ajeno.Should().ContainSingle().Which.Medidas.Should().Equal(0m);
    }
}
