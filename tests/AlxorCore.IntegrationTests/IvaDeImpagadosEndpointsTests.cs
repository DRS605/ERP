using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Xml.Linq;
using FluentAssertions;
using UglyToad.PdfPig;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Recuperar de Hacienda el IVA de lo que un cliente no paga, por incobrable o por su concurso, y volver a repercutírselo.</summary>
public sealed class IvaDeImpagadosEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public IvaDeImpagadosEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    /// <summary>De hace ocho meses: ya se puede recuperar y aún queda plazo.</summary>
    private static readonly DateOnly Vieja = Ayudas.Hoy.AddMonths(-8);

    private static async Task<JsonElement> LeerAsync(HttpClient c, string ruta) => await c.GetFromJsonAsync<JsonElement>(ruta);

    private static async Task<JsonElement> CrearAsync(HttpClient c, string ruta, object cuerpo)
    {
        var resp = await c.PostAsJsonAsync(ruta, cuerpo);
        resp.IsSuccessStatusCode.Should().BeTrue("{0}: {1}", ruta, await resp.Content.ReadAsStringAsync());
        return resp.StatusCode == HttpStatusCode.NoContent ? default : await resp.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task PonerAsync(HttpClient c, string ruta, object cuerpo)
    {
        var resp = await c.PutAsJsonAsync(ruta, cuerpo);
        resp.IsSuccessStatusCode.Should().BeTrue("{0}: {1}", ruta, await resp.Content.ReadAsStringAsync());
    }

    private static async Task<string> CodigoAsync(HttpResponseMessage resp)
    {
        resp.IsSuccessStatusCode.Should().BeFalse();
        return (await resp.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("codigo").GetString()!;
    }

    private static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();

    private static decimal N(JsonElement e, string nombre) => e.GetProperty(nombre).GetDecimal();

    private static string T(JsonElement e, string nombre) => e.GetProperty(nombre).GetString()!;

    private static bool B(JsonElement e, string nombre) => e.GetProperty(nombre).GetBoolean();

    private static JsonElement[] L(JsonElement e, string nombre) => e.GetProperty(nombre).EnumerateArray().ToArray();

    private static async Task<Guid> ClienteAsync(HttpClient c, string nombre = "Bar La Plaza SL", string? nif = null) =>
        Id(await CrearAsync(c, "/clientes", new { Nombre = nombre, NifFiscal = nif ?? Ayudas.GenerarNif(), Calle = "Mayor 1", CodigoPostal = "30001", Poblacion = "Murcia", Provincia = "Murcia", Email = $"cobros@{Guid.NewGuid():N}.es" }));

    private static async Task CambiarClienteAsync(HttpClient c, Guid cliente, object cambios) => await PonerAsync(c, $"/clientes/{cliente}", cambios);

    private static async Task<JsonElement> FacturaAsync(HttpClient c, Guid cliente, decimal importe = 100m, DateOnly? fecha = null, string iva = "IVA21") =>
        await CrearAsync(c, "/facturas", new { ClienteId = cliente, FechaEmision = fecha ?? Vieja, Lineas = new[] { new { Cantidad = 1m, Descripcion = "Aceite", PrecioUnitario = importe, CodigoIva = iva } } });

    private static async Task ReclamarAsync(HttpClient c, string medio, params Guid[] facturas) =>
        await CrearAsync(c, "/iva-impagados/reclamaciones", new { FacturaIds = facturas, Fecha = Ayudas.Hoy.AddDays(-10), Medio = medio, Referencia = "NB00123" });

    private static async Task<JsonElement> SituacionAsync(HttpClient c, Guid factura) => (await LeerAsync(c, $"/iva-impagados/{factura}")).GetProperty("situacion");

    private static async Task<decimal> PendienteAsync(HttpClient c, Guid factura) => N(await LeerAsync(c, $"/facturas/{factura}/saldo"), "pendiente");

    private static async Task<JsonElement> RecuperacionAsync(HttpClient c, Guid id) => (await LeerAsync(c, "/iva-impagados/recuperaciones")).EnumerateArray().Single(r => Id(r) == id);

    private static async Task<string> TextoPdfAsync(HttpClient c, Guid factura)
    {
        using var pdf = PdfDocument.Open(await c.GetByteArrayAsync($"/facturas/{factura}/pdf"));
        return string.Concat(pdf.GetPages().Select(p => p.Text));
    }

    [Fact]
    public async Task Una_factura_reclamada_y_sin_cobrar_recupera_su_iva_y_el_cliente_sigue_debiendo_la_base()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await PonerAsync(c, "/contabilidad/modo", new { Modo = "Completo" });
        await PonerAsync(c, "/contabilidad/contabilizacion-automatica", new { Automatica = true });
        var cliente = await ClienteAsync(c);
        var factura = await FacturaAsync(c, cliente);
        var numero = T(factura, "numeroCompleto");
        await CrearAsync(c, "/cobros", new { FacturaId = Id(factura), Importe = 60.5m, Fecha = Vieja.AddMonths(1), Metodo = "Transferencia" });

        // Está vencida, y falta reclamarla.
        var fila = L(await LeerAsync(c, "/iva-impagados"), "facturas").Single();
        (T(fila, "numero"), N(fila, "pendiente"), N(fila, "debe"), T(fila.GetProperty("situacion"), "estado")).Should().Be((numero, 60.5m, 60.5m, "FaltaReclamar"));
        (await CodigoAsync(await c.PostAsJsonAsync("/iva-impagados", new { FacturaIds = new[] { Id(factura) } }))).Should().Be("impago.no_se_puede");
        await ReclamarAsync(c, "Fehaciente", Id(factura));
        var situacion = await SituacionAsync(c, Id(factura));
        (T(situacion, "estado"), B(situacion, "porConcurso"), N(situacion, "importe"), N(situacion, "base"), N(situacion, "cuota")).Should().Be(("SePuede", false, 60.5m, 50m, 10.5m));
        T(situacion, "hasta").Should().Be(Vieja.AddMonths(18).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));

        // Antes de emitirla se ve entera, y no gasta número.
        var prevista = (await CrearAsync(c, "/iva-impagados/prever", new { FacturaIds = new[] { Id(factura) } })).EnumerateArray().Single();
        var r = prevista.GetProperty("rectificativa");
        (T(r, "serie"), T(r, "tipo"), N(r, "credito"), N(r.GetProperty("importes"), "base"), N(r.GetProperty("importes"), "iva")).Should().Be(("R", "R3", 60.5m, -50m, -10.5m));
        var ventasAntes = await LeerAsync(c, "/informes/ventas-cliente");
        var panelAntes = await LeerAsync(c, "/informes/dashboard");

        var hecha = await CrearAsync(c, "/iva-impagados", new { FacturaIds = new[] { Id(factura) }, Motivo = "Burofax sin contestar" });
        L(hecha, "fallos").Should().BeEmpty();
        var rect = await LeerAsync(c, $"/facturas/{Id(L(hecha, "hechas").Single())}");
        (T(rect, "codigoTipo"), T(rect, "tipo"), N(rect, "baseImponible"), N(rect, "cuotaIva"), N(rect, "total")).Should().Be(("R3", "Rectificativa", -50m, -10.5m, -60.5m));
        var detalle = rect.GetProperty("rectificacion");
        (T(detalle, "causa"), B(detalle, "deImpago"), T(detalle, "metodo")).Should().Be(("Impago", true, "Diferencias"));

        // El cliente deja de deber el IVA y sigue debiendo la base; en la rectificativa no queda nada a su favor.
        (await PendienteAsync(c, Id(factura)), await PendienteAsync(c, Id(rect))).Should().Be((50m, 0m));
        var lista = L(await LeerAsync(c, "/facturas/lista"), "facturas").ToDictionary(Id);
        L(lista[Id(factura)], "corregidaPor").Should().BeEmpty();
        L(lista[Id(factura)], "ivaRecuperadoCon").Single().GetString().Should().Be(T(rect, "numeroCompleto"));
        (T(lista[Id(factura)], "situacion"), T(lista[Id(rect)], "situacion"), B(lista[Id(rect)], "recuperaIva")).Should().Be(("Vencida", "Cobrada", true));

        // Al asiento va solo el impuesto.
        var asiento = (await LeerAsync(c, $"/contabilidad/diario?ejercicio={Ayudas.Hoy.Year}")).EnumerateArray().Single(a => T(a, "concepto").Contains(T(rect, "numeroCompleto"), StringComparison.Ordinal));
        T(asiento, "concepto").Should().Contain("IVA recuperado").And.Contain(numero);
        L(asiento, "apuntes").Select(a => (T(a, "cuentaCodigo")[..3], N(a, "debe"), N(a, "haber"))).Should().BeEquivalentTo([("477", 10.5m, 0m), ("430", 0m, 10.5m)]);

        // No es vender menos, pero sí IVA de menos en su trimestre, y no baja el 347.
        (await LeerAsync(c, "/informes/ventas-cliente")).GetRawText().Should().Be(ventasAntes.GetRawText());
        var panel = await LeerAsync(c, "/informes/dashboard");
        (N(panel, "facturadoMes"), N(panel, "pendienteCobro")).Should().Be((N(panelAntes, "facturadoMes"), 50m));
        var trimestre = (await LeerAsync(c, $"/informes/resumen-trimestral?anio={Ayudas.Hoy.Year}&trimestre={((Ayudas.Hoy.Month - 1) / 3) + 1}")).GetProperty("modelo303");
        (N(trimestre, "rectificativasBase"), N(trimestre, "rectificativasCuota")).Should().Be((-50m, -10.5m));

        // Ni se rectifica la venta sin volver a repercutirlo, ni se deshace lo apuntado suelto, ni se recupera otra vez.
        (await CodigoAsync(await c.GetAsync($"/facturas/rectificar/propuesta?ids={Id(factura)}"))).Should().Be("rectificativa.iva_recuperado");
        (await CodigoAsync(await c.GetAsync($"/facturas/rectificar/propuesta?ids={Id(rect)}"))).Should().Be("rectificativa.de_impago");
        var movimiento = L(await LeerAsync(c, $"/facturas/{Id(factura)}/cobro"), "cobros").Single(m => T(m, "metodo") == "IVA recuperado");
        N(movimiento, "importe").Should().Be(10.5m);
        (await CodigoAsync(await c.DeleteAsync($"/tesoreria/movimientos/{Id(movimiento)}"))).Should().Be("movimiento.de_impago");
        var prueba = Id(L(await LeerAsync(c, $"/iva-impagados/{Id(factura)}"), "reclamaciones").Single());
        (await CodigoAsync(await c.DeleteAsync($"/iva-impagados/{Id(factura)}/reclamaciones/{prueba}"))).Should().Be("impago.en_uso");
        T(await SituacionAsync(c, Id(factura)), "estado").Should().Be("NoProcede");

        // El documento dice por qué y qué cambia de lo que se debe.
        var texto = await TextoPdfAsync(c, Id(rect));
        texto.Should().Contain("80.Cuatro").And.Contain("Burofax sin contestar").And.Contain("El importe pendiente se reduce solo en el impuesto: 10,50").And.Contain(numero);
        var xml = XDocument.Parse(await c.GetStringAsync($"/facturas/{Id(rect)}/facturae.xml"));
        xml.Descendants("ReasonCode").Single().Value.Should().Be("80");
        (await c.GetStringAsync($"/facturas/{Id(rect)}/verifactu.xml")).Should().Contain("<sf:TipoFactura>R3</sf:TipoFactura>").And.Contain("<sf:TipoRectificativa>I</sf:TipoRectificativa>");

        // Queda comunicárselo a Hacienda antes de un mes.
        var recuperada = await RecuperacionAsync(c, Id(rect));
        (N(recuperada, "base"), N(recuperada, "cuota"), N(recuperada, "queda"), T(recuperada, "comunicarHasta"), recuperada.GetProperty("comunicacion").ValueKind)
            .Should().Be((50m, 10.5m, 60.5m, Ayudas.Hoy.AddMonths(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), JsonValueKind.Null));
        await PonerAsync(c, $"/iva-impagados/recuperaciones/{Id(rect)}/comunicacion", new { Fecha = Ayudas.Hoy, Justificante = "RGE1234" });
        T((await RecuperacionAsync(c, Id(rect))).GetProperty("comunicacion"), "justificante").Should().Be("RGE1234");

        // Llegan a un acuerdo: se le vuelve a repercutir, y lo que queda por cobrar en esa factura es solo el IVA.
        var vuelta = await CrearAsync(c, $"/iva-impagados/recuperaciones/{Id(rect)}/volver-a-repercutir", new { Motivo = "Acuerdo", Notas = "Paga en junio" });
        (T(vuelta, "codigoTipo"), N(vuelta, "baseImponible"), N(vuelta, "cuotaIva")).Should().Be(("R3", 50m, 10.5m));
        T(vuelta, "motivoRectificacion").Should().Contain("acuerdo de cobro").And.Contain("Paga en junio").And.Contain(T(rect, "numeroCompleto"));
        (await PendienteAsync(c, Id(factura)), await PendienteAsync(c, Id(rect)), await PendienteAsync(c, Id(vuelta))).Should().Be((50m, 0m, 10.5m));
        (await TextoPdfAsync(c, Id(vuelta))).Should().Contain("A pagar con esta factura: 10,50");
        N(await LeerAsync(c, "/informes/dashboard"), "pendienteCobro").Should().Be(60.5m);
        N(await RecuperacionAsync(c, Id(rect)), "queda").Should().Be(0m);
        (await CodigoAsync(await c.PostAsJsonAsync($"/iva-impagados/recuperaciones/{Id(rect)}/volver-a-repercutir", new { Motivo = "Acuerdo" }))).Should().Be("impago.ya_repercutido");
        T(await SituacionAsync(c, Id(factura)), "motivo").Should().Contain("se volvió a repercutir");

        // Y ahora sí se puede corregir la venta.
        (await c.GetAsync($"/facturas/rectificar/propuesta?ids={Id(factura)}")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task En_un_concurso_sale_una_sola_por_cliente_y_se_le_manda_tambien_al_administrador()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (cliente, otro) = (await ClienteAsync(c), await ClienteAsync(c, "Hotel Mar SA"));
        var hoy = Ayudas.Hoy;
        var (una, dos, otra) = (await FacturaAsync(c, cliente, 100m, hoy.AddDays(-50)), await FacturaAsync(c, cliente, 4000m, hoy.AddDays(-40)), await FacturaAsync(c, otro, 200m));
        await ReclamarAsync(c, "Judicial", Id(otra));

        // La fecha de la publicación no puede ser anterior al auto.
        var mal = await c.PutAsJsonAsync($"/clientes/{cliente}", new { Concurso = new { FechaAuto = hoy.AddDays(-30), FechaPublicacion = hoy.AddDays(-31) } });
        (await CodigoAsync(mal)).Should().Be("cliente.concurso");
        await CambiarClienteAsync(c, cliente, new
        {
            Concurso = new { FechaAuto = hoy.AddDays(-30), FechaPublicacion = hoy.AddDays(-25), Juzgado = "Mercantil 1 de Murcia", Procedimiento = "12/2026", Administrador = "Ana Ruiz", AdministradorEmail = "concurso@ruiz.es" },
        });
        T((await LeerAsync(c, $"/clientes/{cliente}")).GetProperty("concurso"), "juzgado").Should().Be("Mercantil 1 de Murcia");

        var filas = L(await LeerAsync(c, "/iva-impagados"), "facturas");
        filas.Select(f => (N(f, "total"), B(f, "enConcurso"), T(f.GetProperty("situacion"), "estado"), B(f.GetProperty("situacion"), "porConcurso")))
            .Should().BeEquivalentTo([(121m, true, "SePuede", true), (4840m, true, "SePuede", true), (242m, false, "SePuede", false)]);
        T(filas.First(f => B(f, "enConcurso")).GetProperty("situacion"), "hasta").Should().Be(hoy.AddDays(-25).AddMonths(1).AddMonths(2).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));

        var hecha = await CrearAsync(c, "/iva-impagados", new { FacturaIds = new[] { Id(una), Id(dos), Id(otra) } });
        var rectificativas = new List<JsonElement>();
        foreach (var h in L(hecha, "hechas"))
        {
            rectificativas.Add(await LeerAsync(c, $"/facturas/{Id(h)}"));
        }

        rectificativas.Select(r => (T(r, "codigoTipo"), N(r, "cuotaIva"), L(r.GetProperty("rectificacion"), "facturas").Length)).Should().BeEquivalentTo([("R2", -861m, 2), ("R3", -42m, 1)]);
        var concurso = rectificativas.Single(r => T(r, "codigoTipo") == "R2");
        (await PendienteAsync(c, Id(una)), await PendienteAsync(c, Id(dos)), await PendienteAsync(c, Id(concurso))).Should().Be((100m, 4000m, 0m));
        (await TextoPdfAsync(c, Id(concurso))).Should().Contain("80.Tres");
        XDocument.Parse(await c.GetStringAsync($"/facturas/{Id(concurso)}/facturae.xml")).Descendants("ReasonCode").Single().Value.Should().Be("85");
        var emails = (await LeerAsync(c, $"/facturas/{Id(concurso)}/destinatarios")).EnumerateArray().Select(d => (T(d, "email"), B(d, "recomendado"))).ToList();
        emails.Should().HaveCount(2).And.Contain(("concurso@ruiz.es", true));
        (await LeerAsync(c, $"/facturas/{Id(una)}/destinatarios")).EnumerateArray().Should().ContainSingle();

        // En el 347 lo del concurso rebaja lo suyo: con las facturas del mismo año no se llega al mínimo.
        if (hoy.AddDays(-50).Year == hoy.Year)
        {
            var clientes347 = L((await LeerAsync(c, $"/informes/declaracion-anual?anio={hoy.Year}")).GetProperty("modelo347"), "clientes");
            clientes347.Should().NotContain(x => T(x, "nombre") == "Bar La Plaza SL");
        }

        // Solo se vuelve a repercutir si el concurso acaba de una de las maneras de la ley.
        var ruta = $"/iva-impagados/recuperaciones/{Id(concurso)}/volver-a-repercutir";
        (await CodigoAsync(await c.PostAsJsonAsync(ruta, new { Motivo = "Acuerdo" }))).Should().Be("impago.motivo_volver");
        (await CodigoAsync(await c.PostAsJsonAsync(ruta, new { Motivo = "ConcursoConcluido" }))).Should().Be("impago.concurso_abierto");
        await CambiarClienteAsync(c, cliente, new
        {
            Concurso = new { FechaAuto = hoy.AddDays(-30), FechaPublicacion = hoy.AddDays(-25), FechaConclusion = hoy, Conclusion = "Pagado" },
        });
        B(await RecuperacionAsync(c, Id(concurso)), "concursoConcluido").Should().BeTrue();
        var prevista = await CrearAsync(c, ruta + "/prever", new { Motivo = "ConcursoConcluido" });
        (T(prevista, "tipo"), N(prevista.GetProperty("importes"), "iva"), N(prevista, "credito")).Should().Be(("R2", 861m, 4961m));
        var vuelta = await CrearAsync(c, ruta, new { Motivo = "ConcursoConcluido" });
        (await PendienteAsync(c, Id(vuelta))).Should().Be(861m);
    }

    [Fact]
    public async Task A_un_particular_se_le_vuelve_a_repercutir_el_iva_de_lo_que_paga_despues()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c, "María Pérez");
        await CambiarClienteAsync(c, cliente, new { EsParticular = true });
        var (corta, factura) = (await FacturaAsync(c, cliente, 50m), await FacturaAsync(c, cliente, 1000m));
        await ReclamarAsync(c, "Notarial", Id(corta), Id(factura));
        (T(await SituacionAsync(c, Id(corta)), "estado"), T(await SituacionAsync(c, Id(factura)), "estado")).Should().Be(("NoProcede", "SePuede"));

        // Con fecha de hace un mes, para que lo que paga hoy sea posterior.
        var hecha = await CrearAsync(c, "/iva-impagados", new { FacturaIds = new[] { Id(factura) }, Fecha = Ayudas.Hoy.AddDays(-9) });
        var rect = Id(L(hecha, "hechas").Single());
        N(await RecuperacionAsync(c, rect), "cobradoDespues").Should().Be(0m);
        await CrearAsync(c, "/cobros", new { FacturaId = Id(factura), Importe = 605m, Fecha = Ayudas.Hoy, Metodo = "Transferencia" });
        N(await RecuperacionAsync(c, rect), "cobradoDespues").Should().Be(605m);

        // De los 605 € que paga, 105 son IVA.
        var ruta = $"/iva-impagados/recuperaciones/{rect}/volver-a-repercutir";
        (await CodigoAsync(await c.PostAsJsonAsync(ruta, new { Motivo = "Cobro" }))).Should().Be("impago.cobrado");
        var vuelta = await CrearAsync(c, ruta, new { Motivo = "Cobro", Cobrado = 605m });
        (N(vuelta, "baseImponible"), N(vuelta, "cuotaIva")).Should().Be((500m, 105m));
        var hoy = await RecuperacionAsync(c, rect);
        (N(hoy, "queda"), N(hoy, "quedaCuota"), N(hoy, "cobradoDespues"), L(hoy, "repercutidas").Length).Should().Be((605m, 105m, 0m, 1));

        // A una empresa, lo que pague después no lleva IVA.
        var empresa = await ClienteAsync(c, "Hotel Mar SA");
        var suya = await FacturaAsync(c, empresa);
        await ReclamarAsync(c, "Notarial", Id(suya));
        var otra = Id(L(await CrearAsync(c, "/iva-impagados", new { FacturaIds = new[] { Id(suya) } }), "hechas").Single());
        (await CodigoAsync(await c.PostAsJsonAsync($"/iva-impagados/recuperaciones/{otra}/volver-a-repercutir", new { Motivo = "Cobro", Cobrado = 50m }))).Should().Be("impago.no_es_particular");
    }

    [Fact]
    public async Task Solo_se_puede_dentro_del_plazo_y_con_lo_que_no_esta_asegurado_ni_en_una_remesa()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await PonerAsync(c, "/empresas/actual/cobro", new { Iban = "ES9121000418450200051332", IdentificadorAcreedor = "ES97000B12345678" });
        var cliente = Id(await CrearAsync(c, "/clientes", new
        {
            Nombre = "Bar La Plaza SL", NifFiscal = Ayudas.GenerarNif(), Calle = "Mayor 1", CodigoPostal = "30001", Poblacion = "Murcia", Provincia = "Murcia",
            Iban = "ES7620770024003102575766", MandatoReferencia = "M-1", MandatoFecha = "2025-01-01",
        }));
        var hoy = Ayudas.Hoy;
        var (nueva, antigua, factura, remesada) = (await FacturaAsync(c, cliente, fecha: hoy.AddMonths(-3)), await FacturaAsync(c, cliente, fecha: hoy.AddMonths(-19)), await FacturaAsync(c, cliente), await FacturaAsync(c, cliente));
        await ReclamarAsync(c, "Judicial", Id(nueva), Id(antigua), Id(factura), Id(remesada));
        T(await SituacionAsync(c, Id(nueva)), "estado").Should().Be("AunNo");
        T(await SituacionAsync(c, Id(antigua)), "estado").Should().Be("FueraDePlazo");
        (await CodigoAsync(await c.PostAsJsonAsync("/iva-impagados", new { FacturaIds = new[] { Id(factura), Id(nueva) } }))).Should().Be("impago.no_se_puede");

        // La mitad está avalada.
        await PonerAsync(c, $"/iva-impagados/{Id(factura)}/garantizado", new { Importe = 60.5m });
        N(await SituacionAsync(c, Id(factura)), "cuota").Should().Be(10.5m);
        (await c.PostAsJsonAsync("/tesoreria/remesa", new { FacturaIds = new[] { Id(remesada) } })).IsSuccessStatusCode.Should().BeTrue();
        T(await SituacionAsync(c, Id(remesada)), "motivo").Should().Contain("remesa");

        // Si se vende mucho hay que esperar un año.
        await PonerAsync(c, "/parametros/ajustes", new[] { new { Clave = "iva.gran_empresa", Ambito = "empresa", Valor = "true" } });
        var lista = await LeerAsync(c, "/iva-impagados");
        B(lista, "granEmpresa").Should().BeTrue();
        T(L(lista, "facturas").Single(f => f.GetProperty("facturaId").GetGuid() == Id(factura)).GetProperty("situacion"), "estado").Should().Be("AunNo");
        await PonerAsync(c, "/parametros/ajustes", new[] { new { Clave = "iva.gran_empresa", Ambito = "empresa", Valor = "false" } });

        // Una reclamación se quita, y a una vinculada no se le recupera.
        var suya = L(await LeerAsync(c, $"/iva-impagados/{Id(factura)}"), "reclamaciones").Single();
        (T(suya, "medio"), T(suya, "referencia")).Should().Be(("Judicial", "NB00123"));
        (await c.DeleteAsync($"/iva-impagados/{Id(factura)}/reclamaciones/{Id(suya)}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        T(await SituacionAsync(c, Id(factura)), "estado").Should().Be("FaltaReclamar");
        await CambiarClienteAsync(c, cliente, new { EsVinculado = true });
        T(await SituacionAsync(c, Id(factura)), "motivo").Should().Contain("vinculada");

        // Cobrada del todo no hay nada que mirar.
        await CrearAsync(c, "/cobros", new { FacturaId = Id(nueva), Importe = 121m, Fecha = hoy, Metodo = "Transferencia" });
        (await c.GetAsync($"/iva-impagados/{Id(nueva)}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task En_otra_moneda_se_recupera_al_cambio_de_la_factura_y_a_plazos_solo_lo_que_ya_ha_cumplido()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        object Lineas(decimal importe) => new[] { new { Cantidad = 1m, Descripcion = "Aceite", PrecioUnitario = importe, CodigoIva = "IVA21" } };
        var enDolares = await CrearAsync(c, "/facturas", new { ClienteId = cliente, FechaEmision = Vieja, Divisa = "USD", Cambio = 1.25m, Lineas = Lineas(100m) });
        var aPlazos = await CrearAsync(c, "/facturas", new
        {
            ClienteId = cliente, FechaEmision = Vieja, Lineas = Lineas(300m),
            Vencimientos = new[] { new { Fecha = Vieja.AddMonths(1), Importe = 163m }, new { Fecha = Vieja.AddMonths(9), Importe = 200m } },
        });
        await ReclamarAsync(c, "Judicial", Id(enDolares), Id(aPlazos));
        var situacion = await SituacionAsync(c, Id(aPlazos));
        (N(situacion, "importe"), L(situacion, "tramos").Length).Should().Be((163m, 2));

        var hecha = await CrearAsync(c, "/iva-impagados", new { FacturaIds = new[] { Id(enDolares), Id(aPlazos) } });
        var facturas = new List<JsonElement>();
        foreach (var h in L(hecha, "hechas"))
        {
            facturas.Add(await LeerAsync(c, $"/facturas/{Id(h)}"));
        }

        // Cada moneda, en la suya; en euros, al cambio con el que se facturó.
        var dolares = facturas.Single(f => N(f, "total") == -96.8m);
        (T(dolares, "divisa"), N(dolares, "baseImponible"), N(dolares, "cuotaIva")).Should().Be(("USD", -80m, -16.8m));
        (await PendienteAsync(c, Id(enDolares)), await PendienteAsync(c, Id(dolares))).Should().Be((80m, 0m));
        N(facturas.Single(f => Id(f) != Id(dolares)), "cuotaIva").Should().Be(-28.29m);
        (await PendienteAsync(c, Id(aPlazos))).Should().Be(334.71m);

        // El segundo plazo sigue siendo recuperable cuando toque.
        T(await SituacionAsync(c, Id(aPlazos)), "estado").Should().Be("AunNo");

        // Con el periodo cerrado no sale otra con esa fecha.
        var mas = await FacturaAsync(c, cliente);
        await ReclamarAsync(c, "Judicial", Id(mas));
        await PonerAsync(c, "/parametros/bloqueos", new[] { new { Tipo = "Rectificativa", Fecha = Ayudas.Hoy } });
        (await CodigoAsync(await c.PostAsJsonAsync("/iva-impagados/prever", new { FacturaIds = new[] { Id(mas) } }))).Should().Be("rectificativa.periodo_bloqueado");
    }

    [Fact]
    public async Task Al_comercial_que_cobra_al_cobrar_no_se_le_paga_por_el_iva_recuperado()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var comercial = Id(await CrearAsync(c, "/comerciales", new { Codigo = "1", Nombre = "Ana", ComisionPorcentaje = 10m, Devengo = "AlCobrar" }));
        var cliente = await ClienteAsync(c);
        await CambiarClienteAsync(c, cliente, new { ComercialId = comercial });
        var factura = await FacturaAsync(c, cliente);
        N(factura, "importeComision").Should().Be(10m);
        await ReclamarAsync(c, "Judicial", Id(factura));
        await CrearAsync(c, "/iva-impagados", new { FacturaIds = new[] { Id(factura) } });

        async Task<decimal> PendienteDeLiquidarAsync()
        {
            return N(await LeerAsync(c, $"/comisiones/pendiente?desde={Vieja:yyyy-MM-dd}&hasta={Ayudas.Hoy:yyyy-MM-dd}"), "importe");
        }

        (await PendienteDeLiquidarAsync()).Should().Be(0m);
        await CrearAsync(c, "/cobros", new { FacturaId = Id(factura), Importe = 50m, Fecha = Ayudas.Hoy, Metodo = "Transferencia" });
        (await PendienteDeLiquidarAsync()).Should().Be(5m);
    }

    [Fact]
    public async Task Quien_solo_puede_leer_no_recupera_nada()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var ajena = await FacturaAsync(c, await ClienteAsync(c));
        var (otra, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await otra.GetAsync($"/iva-impagados/{Id(ajena)}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await otra.PostAsJsonAsync("/iva-impagados/reclamaciones", new { FacturaIds = new[] { Id(ajena) }, Fecha = Ayudas.Hoy, Medio = "Judicial" })).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await CodigoAsync(await otra.PostAsJsonAsync("/iva-impagados", new { FacturaIds = Array.Empty<Guid>() }))).Should().Be("impago.sin_facturas");
    }
}
