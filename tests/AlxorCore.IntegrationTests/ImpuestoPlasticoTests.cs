using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using UglyToad.PdfPig;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// El impuesto sobre los envases de plástico no reutilizables: el plástico en la ficha del artículo y del cliente, su línea en la factura del
/// fabricante o dentro del precio, lo que dicen el albarán y el ticket, la 4755 y la rectificativa.
/// </summary>
public sealed class ImpuestoPlasticoTests : IClassFixture<FabricaApiPruebas>
{
    private const string LineaImpuesto = "Impuesto especial sobre los envases de plástico no reutilizables (kg de plástico no reciclado)";

    private readonly FabricaApiPruebas _fabrica;

    public ImpuestoPlasticoTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private static async Task<JsonElement> JsonAsync(Task<HttpResponseMessage> peticion, HttpStatusCode? esperado = null)
    {
        var r = await peticion;
        var texto = await r.Content.ReadAsStringAsync();
        (esperado is { } e ? r.StatusCode == e : r.IsSuccessStatusCode).Should().BeTrue($"{(int)r.StatusCode} {texto}");
        using var json = JsonDocument.Parse(texto.Length == 0 ? "null" : texto);
        return json.RootElement.Clone();
    }

    private static Task<JsonElement> CrearAsync(HttpClient c, string ruta, object cuerpo) => JsonAsync(c.PostAsJsonAsync(ruta, cuerpo));

    private static Task<JsonElement> LeerAsync(HttpClient c, string ruta) => JsonAsync(c.GetAsync(new Uri(ruta, UriKind.Relative)));

    private static async Task<string?> ErrorAsync(Task<HttpResponseMessage> peticion, HttpStatusCode esperado = HttpStatusCode.BadRequest) => Texto(await JsonAsync(peticion, esperado), "codigo");

    private static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();

    private static string? Texto(JsonElement e, string campo) => e.GetProperty(campo).GetString();

    private static decimal Numero(JsonElement e, string campo) => e.GetProperty(campo).GetDecimal();

    private static List<JsonElement> Lista(JsonElement e, string campo) => e.GetProperty(campo).EnumerateArray().ToList();

    private static List<(string?, decimal, decimal)> Lineas(JsonElement documento) =>
        Lista(documento, "lineas").Select(l => (Texto(l, "descripcion"), Numero(l, "cantidad"), Numero(l, "base"))).ToList();

    private static object Plastico(decimal kg, bool fabricado = true, string clave = "Envase", string regimen = "Sujeto", decimal reciclado = 0m, string? certificado = null) =>
        new { Clave = clave, Kg = kg, KgReciclado = reciclado, Regimen = regimen, Certificado = certificado, Fabricado = fabricado };

    private static object Articulo(string nombre, decimal precio, object? plastico, string iva = "IVA21", decimal coste = 0m) =>
        new { Nombre = nombre, PrecioUnitario = precio, PrecioCompra = coste, Tipo = "Bien", Unidad = "ud", CodigoIva = iva, Plastico = plastico };

    private static async Task<Guid> ArticuloAsync(HttpClient c, string nombre, decimal precio, object? plastico, string iva = "IVA21", decimal coste = 0m) =>
        Id(await CrearAsync(c, "/productos", Articulo(nombre, precio, plastico, iva, coste)));

    private static async Task<Guid> ClienteAsync(HttpClient c, string nombre = "Hortalizas del Sur SL", string? pais = null, bool informar = false, string? exencion = null, DateOnly? declaracion = null) =>
        Id(await CrearAsync(c, "/clientes", new
        {
            Nombre = nombre, NifFiscal = pais is null ? "B12345674" : null, Calle = "C/ Mayor 1", CodigoPostal = "44001", Poblacion = "Teruel", Provincia = "Teruel", Pais = pais ?? "ES",
            InformarPlastico = informar, ExencionPlastico = exencion, DeclaracionPlastico = declaracion,
        }));

    private static Task<JsonElement> FacturarAsync(HttpClient c, Guid cliente, params (Guid Producto, decimal Cantidad)[] lineas) =>
        CrearAsync(c, "/facturas", new { ClienteId = cliente, Lineas = lineas.Select(l => new { ProductoId = l.Producto, l.Cantidad }) });

    private static Task IncluidoEnElPrecioAsync(HttpClient c) =>
        JsonAsync(c.PutAsJsonAsync("/parametros/ajustes", new[] { new { Clave = "ventas.impuesto_plastico_aparte", Ambito = "empresa", Valor = "false" } }));

    private static async Task ContabilizarSoloAsync(HttpClient c, bool albaranes = false)
    {
        await JsonAsync(c.PutAsJsonAsync("/contabilidad/modo", new { Modo = "Completo" }));
        await JsonAsync(c.PutAsJsonAsync("/contabilidad/contabilizacion-automatica", new { Automatica = true }));
        await JsonAsync(c.PutAsJsonAsync("/contabilidad/contabilizar-albaranes", new { Contabilizar = albaranes }));
    }

    /// <summary>Lo que suma el haber menos el debe de cada cuenta en todos los asientos.</summary>
    private static async Task<Dictionary<string, decimal>> SaldosAsync(HttpClient c) =>
        (await LeerAsync(c, $"/contabilidad/diario?ejercicio={Ayudas.Hoy.Year}")).EnumerateArray().SelectMany(a => Lista(a, "apuntes"))
            .GroupBy(a => Texto(a, "cuentaCodigo")!).ToDictionary(g => g.Key, g => g.Sum(a => Numero(a, "haber") - Numero(a, "debe")));

    private static async Task<string> PdfAsync(HttpClient c, string ruta)
    {
        var r = await c.GetAsync(new Uri(ruta, UriKind.Relative));
        r.StatusCode.Should().Be(HttpStatusCode.OK);
        using var pdf = PdfDocument.Open(await r.Content.ReadAsByteArrayAsync());
        return new string(string.Concat(pdf.GetPages().Select(p => p.Text)).Where(ch => !char.IsWhiteSpace(ch)).ToArray());
    }

    [Fact]
    public async Task La_ficha_guarda_el_plastico_del_articulo_y_lo_heredan_sus_variantes()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var id = await ArticuloAsync(c, "Bandeja 500 g", 0.30m, Plastico(0.025m, reciclado: 0.005m, certificado: "AENOR A-1"));

        var guardado = (await LeerAsync(c, $"/productos/{id}")).GetProperty("plastico");
        (Texto(guardado, "clave"), Numero(guardado, "kg"), Numero(guardado, "kgReciclado"), Texto(guardado, "certificado"), guardado.GetProperty("fabricado").GetBoolean(), Texto(guardado, "regimen"))
            .Should().Be(("Envase", 0.025m, 0.005m, "AENOR A-1", true, "Sujeto"));

        (await ErrorAsync(c.PostAsJsonAsync("/productos", Articulo("Otra", 1m, Plastico(1m, reciclado: 0.5m))))).Should().Be("producto.plastico_sin_certificado");
        (await ErrorAsync(c.PutAsJsonAsync($"/productos/{id}", new { Plastico = Plastico(0m) }))).Should().Be("producto.plastico_kg");

        // Lo que no viene en el cambio se queda; mandarlo vacío lo quita.
        await JsonAsync(c.PutAsJsonAsync($"/productos/{id}", new { Nombre = "Bandeja 500 g negra" }));
        (await LeerAsync(c, $"/productos/{id}")).GetProperty("plastico").ValueKind.Should().Be(JsonValueKind.Object);
        var variante = Id(await CrearAsync(c, $"/productos/{id}/variantes", new { Atributos = new[] { new { Nombre = "Color", Valor = "Negro" } } }));
        Numero((await LeerAsync(c, $"/productos/{variante}")).GetProperty("plastico"), "kg").Should().Be(0.025m);
        await JsonAsync(c.PutAsJsonAsync($"/productos/{id}", new { Plastico = (object?)null }));
        (await LeerAsync(c, $"/productos/{id}")).GetProperty("plastico").ValueKind.Should().Be(JsonValueKind.Null);

        var importado = await CrearAsync(c, "/productos/importar", new
        {
            Previsualizar = false,
            Contenido = "nombre;precio;tipo;plastico;plastico kg;plastico reciclado;certificado plastico;plastico fabricado\n"
                + "Tapa 95 mm;0,05;Bien;Cierre;0,004;0,001;AENOR A-2;si\nBolsa;0,02;Bien;Envase;0,006;;;no\nMala;1;Bien;Envase;1;0,5;;si\n",
        });
        importado.GetProperty("errores").GetArrayLength().Should().Be(1, "el reciclado sin certificado no vale");
        var articulos = (await LeerAsync(c, "/productos")).EnumerateArray().ToDictionary(p => Texto(p, "nombre")!);
        articulos["Tapa 95 mm"].GetProperty("plastico").GetProperty("clave").GetString().Should().Be("Cierre");
        articulos["Bolsa"].GetProperty("plastico").GetProperty("fabricado").GetBoolean().Should().BeFalse();
        articulos.Should().NotContainKey("Mala");
    }

    [Fact]
    public async Task El_fabricante_repercute_el_impuesto_en_su_linea_del_presupuesto_a_la_factura()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await ContabilizarSoloAsync(c);
        var cliente = await ClienteAsync(c);
        var bandeja = await ArticuloAsync(c, "Bandeja 500 g", 0.30m, Plastico(0.025m, reciclado: 0.005m, certificado: "AENOR A-1"));
        var film = await ArticuloAsync(c, "Film alimentario", 2m, Plastico(0.5m), "IVA10");
        var caja = await ArticuloAsync(c, "Caja de cartón", 1m, null);

        // Antes de facturar ya se sabe: en los precios, en el presupuesto y en el pedido.
        var precios = (await CrearAsync(c, "/precios-venta", new { ClienteId = cliente, Lineas = new[] { new { ProductoId = bandeja, Cantidad = 1m }, new { ProductoId = caja, Cantidad = 1m } } })).EnumerateArray().ToList();
        Numero(precios[0], "kgPlastico").Should().Be(0.02m);
        precios[1].GetProperty("kgPlastico").ValueKind.Should().Be(JsonValueKind.Null);

        var presupuesto = Id(await CrearAsync(c, "/presupuestos", new
        {
            ClienteId = cliente, Lineas = new[] { new { ProductoId = bandeja, Cantidad = 1000m }, new { ProductoId = film, Cantidad = 10m }, new { ProductoId = caja, Cantidad = 5m } },
        }));
        const string aviso = "Impuesto especial sobre los envases de plástico no reutilizables (Ley 7/2022): en la factura se añaden 11,25 € por 25 kg de plástico no reciclado.";
        var leido = await LeerAsync(c, $"/presupuestos/{presupuesto}");
        (Texto(leido, "mencionPlastico"), Numero(leido, "baseImponible")).Should().Be((aviso, 325m));
        (await PdfAsync(c, $"/presupuestos/{presupuesto}/pdf")).Should().Contain("enlafacturaseañaden11,25€por25kg");

        var pedido = await CrearAsync(c, "/pedidos-venta/desde-presupuesto", new { PresupuestoId = presupuesto });
        Texto(await LeerAsync(c, $"/pedidos-venta/{Id(pedido)}"), "mencionPlastico").Should().Be(aviso);
        (await PdfAsync(c, $"/pedidos-venta/{Id(pedido)}/pdf")).Should().Contain("seañaden11,25€");
        await JsonAsync(c.PostAsync(new Uri($"/pedidos-venta/{Id(pedido)}/confirmar", UriKind.Relative), null));

        var albaran = await CrearAsync(c, $"/pedidos-venta/{Id(pedido)}/entregar", new { Lineas = Lista(pedido, "lineas").Select(l => new { LineaPedidoId = Id(l), Cantidad = Numero(l, "cantidad") }) });
        Texto(albaran, "mencionPlastico").Should().Be(aviso);
        Numero(Lista(Lista(albaran, "lineas")[0], "plastico").Single(), "kgNoReciclado").Should().Be(0.02m);
        (await PdfAsync(c, $"/albaranes-venta/{Id(albaran)}/pdf")).Should().Contain("enlafacturaseañaden11,25€");

        var factura = await CrearAsync(c, $"/pedidos-venta/{Id(pedido)}/facturar", new { });
        Lineas(factura).Should().Equal(("Bandeja 500 g", 1000m, 300m), ("Film alimentario", 10m, 20m), ("Caja de cartón", 5m, 5m), (LineaImpuesto, 20m, 9m), (LineaImpuesto, 5m, 2.25m));
        Lista(factura, "lineas").Select(l => l.GetProperty("esImpuestoPlastico").GetBoolean()).Should().Equal(false, false, false, true, true);
        Lista(factura, "lineas").Skip(3).Select(l => Texto(l, "codigoIva")).Should().Equal("IVA21", "IVA10");
        (Numero(factura, "baseImponible"), factura.GetProperty("mencionPlastico").ValueKind).Should().Be((336.25m, JsonValueKind.Null));

        var pdf = await PdfAsync(c, $"/facturas/{Id(factura)}/pdf");
        pdf.Should().Contain("(kgdeplásticonoreciclado)200,4521%9,00").And.Contain("(kgdeplásticonoreciclado)50,4510%2,25");
        var facturae = await c.GetStringAsync(new Uri($"/facturas/{Id(factura)}/facturae.xml", UriKind.Relative));
        facturae.Should().Contain("<UnitOfMeasure>03</UnitOfMeasure>");

        (await SaldosAsync(c)).Should().Contain(new KeyValuePair<string, decimal>("4755", 11.25m)).And.Contain(new KeyValuePair<string, decimal>("705", 325m));

        // Al rectificar se manda la factura entera: el impuesto se vuelve a calcular con lo que queda, no se suma al que ya venía.
        var rectificativa = await CrearAsync(c, $"/facturas/{Id(factura)}/rectificar", new
        {
            Motivo = "Devuelve la mitad",
            Lineas = Lista(factura, "lineas").Select(l => new
            {
                ProductoId = l.GetProperty("productoId") is { ValueKind: JsonValueKind.String } p ? p.GetGuid() : (Guid?)null, Descripcion = Texto(l, "descripcion"),
                Cantidad = Texto(l, "descripcion") == "Bandeja 500 g" ? 500m : Numero(l, "cantidad"), PrecioUnitario = Numero(l, "precioUnitario"), CodigoIva = Texto(l, "codigoIva"),
            }),
        });
        Lineas(rectificativa).Skip(3).Should().Equal((LineaImpuesto, 10m, 4.5m), (LineaImpuesto, 5m, 2.25m));
        (await SaldosAsync(c))["4755"].Should().Be(6.75m);
    }

    [Fact]
    public async Task Dentro_del_precio_no_cambia_el_total_y_la_factura_lo_dice()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await IncluidoEnElPrecioAsync(c);
        await ContabilizarSoloAsync(c, albaranes: true);
        var cliente = await ClienteAsync(c);
        var bandeja = await ArticuloAsync(c, "Bandeja", 1m, Plastico(0.1m), coste: 0.5m);
        (await CrearAsync(c, "/precios-venta", new { ClienteId = cliente, Lineas = new[] { new { ProductoId = bandeja, Cantidad = 1m } } }))[0].GetProperty("kgPlastico").ValueKind.Should().Be(JsonValueKind.Null);

        var pedido = await CrearAsync(c, "/pedidos-venta", new { ClienteId = cliente, Lineas = new[] { new { ProductoId = bandeja, Cantidad = 100m } } });
        await JsonAsync(c.PostAsync(new Uri($"/pedidos-venta/{Id(pedido)}/confirmar", UriKind.Relative), null));
        var albaran = await CrearAsync(c, $"/pedidos-venta/{Id(pedido)}/entregar", new { Lineas = new[] { new { LineaPedidoId = Id(Lista(pedido, "lineas")[0]), Cantidad = 60m } } });
        Texto(albaran, "mencionPlastico").Should().Contain("el precio incluye 2,70 € por 6 kg de plástico no reciclado");
        // 60 € entregados, de los que 2,70 € no son ingreso.
        (await SaldosAsync(c)).Should().BeEquivalentTo(new Dictionary<string, decimal> { ["4309"] = -60m, ["705"] = 57.3m, ["4755"] = 2.7m });

        var factura = await CrearAsync(c, $"/pedidos-venta/{Id(pedido)}/facturar", new { });
        Lineas(factura).Should().Equal(("Bandeja", 60m, 60m));
        Texto(factura, "mencionPlastico").Should().Contain("el precio incluye 2,70 € por 6 kg");
        (await PdfAsync(c, $"/facturas/{Id(factura)}/pdf")).Should().Contain("elprecioincluye2,70€por6kg");
        (await c.GetStringAsync(new Uri($"/facturas/{Id(factura)}/facturae.xml", UriKind.Relative))).Should().Contain("<LegalReference>Impuesto especial");
        var saldos = await SaldosAsync(c);
        (saldos["4309"], saldos["705"], saldos["4755"]).Should().Be((0m, 57.3m, 2.7m), "la factura solo salda lo que ya se reconoció al entregar");
    }

    [Fact]
    public async Task El_kit_lleva_el_plastico_de_sus_componentes_y_el_ticket_lo_tiene_dentro()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var tarrina = await ArticuloAsync(c, "Tarrina", 1m, Plastico(0.01m));
        var tapa = await ArticuloAsync(c, "Tapa", 0.5m, Plastico(0.005m, clave: "Cierre"));
        var lote = await ArticuloAsync(c, "Lote de 10 tarrinas con tapa", 14m, null);
        await JsonAsync(c.PutAsJsonAsync($"/productos/{lote}/composicion", new
        {
            Tipo = "Kit", Componentes = new[] { new { ComponenteId = tarrina, Cantidad = 10m }, new { ComponenteId = tapa, Cantidad = 10m } },
        }));

        Numero((await CrearAsync(c, "/precios-venta", new { ClienteId = cliente, Lineas = new[] { new { ProductoId = lote, Cantidad = 3m } } }))[0], "kgPlastico").Should().Be(0.15m);
        var factura = await FacturarAsync(c, cliente, (lote, 20m));
        Lineas(factura)[1].Should().Be((LineaImpuesto, 3m, 1.35m));
        Lista(Lista(factura, "lineas")[0], "plastico").Select(p => (Texto(p, "articulo"), Texto(p, "clave"), Numero(p, "kg"))).Should().Equal(("Tarrina", "Envase", 0.1m), ("Tapa", "Cierre", 0.05m));

        var ticket = await CrearAsync(c, "/tickets", new { Lineas = new[] { new { ProductoId = tarrina, Cantidad = 100m, PrecioUnitario = 1.21m, CodigoIva = "IVA21" } } });
        Lineas(ticket).Should().ContainSingle();
        Texto(ticket, "mencionPlastico").Should().Contain("el precio incluye 0,45 € por 1 kg");
        (await PdfAsync(c, $"/facturas/{Id(ticket)}/pdf")).Should().Contain("elprecioincluye0,45€por1kg");
    }

    [Fact]
    public async Task Fuera_de_Espana_o_con_un_destino_exento_no_se_repercute_y_se_cita_el_articulo()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var bandeja = await ArticuloAsync(c, "Bandeja", 1m, Plastico(0.1m));
        var comprada = await ArticuloAsync(c, "Bolsa comprada", 1m, Plastico(0.2m, fabricado: false));
        var tinta = await ArticuloAsync(c, "Tinta", 1m, Plastico(0.3m, regimen: "PinturasYAdhesivos"));

        // En Portugal: lo que fabrica no está sujeto. Lo comprado ya llevaba el impuesto pagado, y no se dice si no lo pide.
        var portugues = await FacturarAsync(c, await ClienteAsync(c, "Frutas Lisboa Lda", "PT"), (bandeja, 10m), (comprada, 10m), (tinta, 10m));
        Lineas(portugues).Should().HaveCount(3);
        Texto(portugues, "mencionPlastico").Should().Be("Impuesto especial sobre los envases de plástico no reutilizables (Ley 7/2022): 1 kg de plástico no reciclado no sujetos (art. 73.b)); "
            + "3 kg de plástico no reciclado no sujetos (art. 73.c)).");

        (await ErrorAsync(c.PostAsJsonAsync("/clientes", new { Nombre = "Laboratorio", ExencionPlastico = "Sanitario" }))).Should().Be("cliente.declaracion_plastico");
        var hospital = await ClienteAsync(c, "Laboratorio del Turia SL", exencion: "Sanitario", declaracion: Ayudas.Hoy);
        Texto(await FacturarAsync(c, hospital, (bandeja, 10m)), "mencionPlastico").Should().Contain("1 kg de plástico no reciclado exentos (art. 75.a).1.º)");
        var ayer = await CrearAsync(c, "/facturas", new { ClienteId = hospital, FechaOperacion = Ayudas.Hoy, Lineas = new[] { new { ProductoId = comprada, Cantidad = 1m } } });
        ayer.GetProperty("mencionPlastico").ValueKind.Should().Be(JsonValueKind.Null, "lo comprado ya pagó el impuesto y el cliente no pide que se le diga");
    }

    [Fact]
    public async Task Quien_lo_pide_ve_en_la_factura_lo_que_ya_se_pago_por_los_envases_comprados()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var bolsa = await ArticuloAsync(c, "Bolsa comprada", 1m, Plastico(0.2m, fabricado: false));
        var cliente = await ClienteAsync(c, informar: true);
        (await LeerAsync(c, $"/clientes/{cliente}")).GetProperty("informarPlastico").GetBoolean().Should().BeTrue();

        var factura = await FacturarAsync(c, cliente, (bolsa, 50m));
        Lineas(factura).Should().ContainSingle();
        Texto(factura, "mencionPlastico").Should().Be("Impuesto especial sobre los envases de plástico no reutilizables (Ley 7/2022): 4,50 € ya satisfechos por 10 kg de plástico no reciclado.");
        (await PdfAsync(c, $"/facturas/{Id(factura)}/pdf")).Should().Contain("4,50€yasatisfechospor10kg");

        // Cambiar otra cosa del cliente no le quita lo del plástico.
        await JsonAsync(c.PutAsJsonAsync($"/clientes/{cliente}", new { Nombre = "Hortalizas del Sur SA" }));
        (await LeerAsync(c, $"/clientes/{cliente}")).GetProperty("informarPlastico").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task Antes_de_que_existiera_el_impuesto_no_se_pone()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var bandeja = await ArticuloAsync(c, "Bandeja", 1m, Plastico(0.1m));
        var cliente = await ClienteAsync(c);
        (await CrearAsync(c, "/precios-venta", new { ClienteId = cliente, Fecha = "2022-12-31", Lineas = new[] { new { ProductoId = bandeja, Cantidad = 1m } } }))[0]
            .GetProperty("kgPlastico").ValueKind.Should().Be(JsonValueKind.Null);
    }
}
