using System.Net;
using System.Net.Http.Json;
using System.Xml.Linq;
using FluentAssertions;
using UglyToad.PdfPig;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Lo que se paga en nombre del cliente (unas tasas, un visado) y se le pide en la factura: sin IVA, fuera de la base y sin ser un ingreso.</summary>
public sealed class SuplidosEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public SuplidosEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdDto(Guid Id);
    private sealed record ProblemaDto(string? Codigo, string? Title);
    private sealed record LineaDto(Guid Id, string Descripcion, decimal Base);
    private sealed record SuplidoDto(Guid Id, string Concepto, string? Justificante, decimal Importe, decimal? ImporteDivisa, string? CuentaContable, string? AcreedorNombre);
    private sealed record FacturaDto(Guid Id, string NumeroCompleto, decimal BaseImponible, decimal CuotaIva, decimal RetencionIrpf, decimal TotalSuplidos, decimal Total, List<LineaDto> Lineas, List<SuplidoDto> Suplidos);
    private sealed record CargoDto(string Concepto, decimal Importe, string Destino, string? Justificante, string CodigoIva);
    private sealed record TotalesDto(decimal Base, decimal Iva, decimal Suplidos, decimal Total);
    private sealed record DocumentoDto(Guid Id, List<LineaDto> Lineas, List<CargoDto> Cargos, TotalesDto? Totales);
    private sealed record ImportesDto(decimal Base, decimal Suplidos, decimal Total);
    private sealed record SuplidoPorRectificarDto(Guid Id, string Concepto, decimal Facturado, decimal Importe);
    private sealed record FacturaPorRectificarDto(ImportesDto Importes, List<SuplidoPorRectificarDto> Suplidos);
    private sealed record PropuestaDto(List<FacturaPorRectificarDto> Facturas);
    private sealed record PrevistaDto(ImportesDto Importes, ImportesDto Antes, ImportesDto Despues, List<SuplidoDto> Suplidos);
    private sealed record SaldoDto(decimal Total, decimal Pendiente);
    private sealed record ApunteDto(string CuentaCodigo, decimal Debe, decimal Haber);
    private sealed record AsientoDto(List<ApunteDto> Apuntes);
    private sealed record AsientoIvaDto(decimal Base, decimal Cuota);
    private sealed record LibroDto(List<AsientoIvaDto> Asientos);
    private sealed record CargoAcreedorDto(string Concepto, string Destino, decimal Importe);
    private sealed record AcreedorDto(string Acreedor, List<CargoAcreedorDto> Cargos);
    private sealed record InformeDto(decimal Total, List<AcreedorDto> Acreedores);
    private sealed record CuentaDto(string Codigo, string Nombre, bool EnPlan);

    private static async Task<T> LeerAsync<T>(HttpResponseMessage r)
    {
        r.IsSuccessStatusCode.Should().BeTrue("{0}", await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task ProblemaAsync(HttpResponseMessage r, string codigo)
    {
        r.StatusCode.Should().Be(HttpStatusCode.BadRequest, "{0}", await r.Content.ReadAsStringAsync());
        (await r.Content.ReadFromJsonAsync<ProblemaDto>())!.Codigo.Should().Be(codigo);
    }

    private static async Task<T> CrearAsync<T>(HttpClient c, string ruta, object cuerpo) => await LeerAsync<T>(await c.PostAsJsonAsync(ruta, cuerpo));

    private static async Task<Guid> IdAsync(HttpClient c, string ruta, object cuerpo) => (await CrearAsync<IdDto>(c, ruta, cuerpo)).Id;

    private static Task<Guid> ClienteAsync(HttpClient c) => IdAsync(c, "/clientes", new
    {
        Nombre = "Frutas del Turia SL", NifFiscal = Ayudas.GenerarNif(), Calle = "Calle Mayor 1", CodigoPostal = "46001", Poblacion = "València", Provincia = "València", Pais = "ES",
    });

    private static object Tasas(decimal importe = 35.5m, Guid? acreedor = null, string? cuenta = null) =>
        new { Concepto = "Tasas de aduana", Valor = importe, Destino = "Suplido", Justificante = "DUA 26ES0021", AcreedorId = acreedor, Cuenta = cuenta };

    private static object[] Servicio(decimal precio = 100m) => [new { Descripcion = "Trámite", Cantidad = 1m, PrecioUnitario = precio, CodigoIva = "IVA21" }];

    private static async Task<string> TextoAsync(HttpClient c, string ruta)
    {
        using var pdf = PdfDocument.Open(await c.GetByteArrayAsync(ruta));
        return string.Join(" ", pdf.GetPages().SelectMany(p => p.GetWords()).Select(w => w.Text));
    }

    [Fact]
    public async Task Se_le_pide_en_la_factura_pero_ni_se_declara_ni_es_un_ingreso()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await c.PutAsJsonAsync("/contabilidad/modo", new { Modo = "Completo" });
        await c.PutAsJsonAsync("/contabilidad/contabilizacion-automatica", new { Automatica = true });
        await c.PutAsJsonAsync("/empresas/actual/modalidad-facturacion", new { ModalidadFacturacion = "Verifactu" });
        var (cliente, gestoria) = (await ClienteAsync(c), await IdAsync(c, "/proveedores", new { Nombre = "Gestoría Mar", NifFiscal = Ayudas.GenerarNif() }));

        var f = await CrearAsync<FacturaDto>(c, "/facturas", new
        {
            ClienteId = cliente, PorcentajeIrpf = 15m, Lineas = Servicio(), Cargos = new[] { Tasas(acreedor: gestoria, cuenta: "5550001"), new { Concepto = "Timbre", Valor = 2m, Destino = "Suplido" } },
        });
        (f.BaseImponible, f.CuotaIva, f.RetencionIrpf, f.TotalSuplidos, f.Total).Should().Be((100m, 21m, 15m, 37.5m, 143.5m));
        f.Lineas.Should().ContainSingle();
        f = (await c.GetFromJsonAsync<FacturaDto>($"/facturas/{f.Id}"))!;
        f.Suplidos.Select(s => (s.Concepto, s.Justificante, s.Importe, s.CuentaContable, s.AcreedorNombre)).Should().Equal(
            ("Tasas de aduana", "DUA 26ES0021", 35.5m, "5550001", "Gestoría Mar"), ("Timbre", null, 2m, null, null));
        (await c.GetFromJsonAsync<SaldoDto>($"/facturas/{f.Id}/saldo"))!.Pendiente.Should().Be(143.5m, "el cliente sí lo debe");

        // Ni en el libro de IVA, ni en el registro de facturación.
        (await c.GetFromJsonAsync<LibroDto>($"/informes/libro-iva?tipo=Repercutido&anio={Ayudas.Hoy.Year}"))!.Asientos.Single().Should().Be(new AsientoIvaDto(100m, 21m));
        XDocument.Parse(await c.GetStringAsync($"/facturas/{f.Id}/verifactu.xml")).Descendants().Single(x => x.Name.LocalName == "ImporteTotal").Value.Should().Be("121.00");

        var apuntes = (await c.GetFromJsonAsync<List<AsientoDto>>($"/contabilidad/diario?ejercicio={Ayudas.Hoy.Year}"))!.SelectMany(a => a.Apuntes).ToList();
        apuntes.Where(a => a.CuentaCodigo.StartsWith("555", StringComparison.Ordinal)).Select(a => (a.CuentaCodigo, a.Haber)).Should().BeEquivalentTo([("5550001", 35.5m), ("555", 2m)]);
        apuntes.Where(a => a.CuentaCodigo.StartsWith('7')).Sum(a => a.Haber).Should().Be(100m);
        apuntes.Sum(a => a.Debe - a.Haber).Should().Be(0m);

        // El cliente ve qué es y con qué se justifica, y nada más.
        (await TextoAsync(c, $"/facturas/{f.Id}/pdf")).Should().Contain("Suplido: Tasas de aduana (DUA 26ES0021) 35,50").And.Contain("Suplido: Timbre 2,00").And.Contain("143,50").And.NotContain("Gestoría").And.NotContain("5550001");
        var xml = await c.GetStringAsync($"/facturas/{f.Id}/facturae.xml");
        var totales = XDocument.Parse(xml).Descendants().Single(x => x.Name.LocalName == "InvoiceTotals");
        string De(string nombre) => totales.Descendants().Single(x => x.Name.LocalName == nombre).Value;
        (De("TotalReimbursableExpenses"), De("InvoiceTotal"), De("TotalExecutableAmount")).Should().Be(("37.50", "106.00", "143.50"), "el total de la factura no los lleva, y lo que se paga sí");
        xml.Should().NotContain("Gestoría").And.NotContain("5550001");

        // A la gestoría se le debe lo que se le ha pedido al cliente por ella.
        var informe = (await c.GetFromJsonAsync<InformeDto>("/informes/cargos-acreedor"))!;
        informe.Acreedores.Single().Should().BeEquivalentTo(new { Acreedor = "Gestoría Mar", Cargos = new[] { new { Concepto = "Tasas de aduana", Destino = "Suplido", Importe = 35.5m } } });
        (await c.DeleteAsync($"/proveedores/{gestoria}")).StatusCode.Should().Be(HttpStatusCode.Conflict);

        (await c.GetFromJsonAsync<List<CuentaDto>>("/contabilidad/cuentas-suplido"))!.Should().Contain(x => x.Codigo == "555").And.OnlyContain(x => x.Codigo.StartsWith('4') || x.Codigo.StartsWith('5'));
    }

    [Fact]
    public async Task Del_presupuesto_al_pedido_y_del_albaran_a_la_factura_se_pide_una_sola_vez()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await IdAsync(c, "/clientes", new { Nombre = "Frutas del Turia SL", NifFiscal = Ayudas.GenerarNif(), AlbaranValorado = true });
        var tomate = await IdAsync(c, "/productos", new { Nombre = "Tomate", PrecioUnitario = 10m, CodigoIva = "IVA10", Tipo = "Bien" });

        var presupuesto = await CrearAsync<DocumentoDto>(c, "/presupuestos", new { ClienteId = cliente, Lineas = new[] { new { ProductoId = tomate, Cantidad = 10m } }, Cargos = new[] { Tasas() } });
        presupuesto.Totales.Should().Be(new TotalesDto(100m, 10m, 35.5m, 145.5m));
        presupuesto.Cargos.Should().ContainSingle().Which.Should().BeEquivalentTo(new { Importe = 35.5m, Destino = "Suplido", Justificante = "DUA 26ES0021", CodigoIva = "NOSUJETO" });
        (await TextoAsync(c, $"/presupuestos/{presupuesto.Id}/pdf")).Should().Contain("Suplido: Tasas de aduana (DUA 26ES0021) 35,50").And.Contain("145,50");

        var pedido = await CrearAsync<DocumentoDto>(c, "/pedidos-venta", new
        {
            ClienteId = cliente, Lineas = new[] { new { ProductoId = tomate, Cantidad = 10m, PresupuestoId = presupuesto.Id, LineaPresupuestoId = presupuesto.Lineas[0].Id } }, Cargos = new[] { Tasas() },
        });
        (await c.GetFromJsonAsync<DocumentoDto>($"/pedidos-venta/{pedido.Id}"))!.Totales!.Total.Should().Be(145.5m);
        (await TextoAsync(c, $"/pedidos-venta/{pedido.Id}/pdf")).Should().Contain("Suplido: Tasas de aduana");
        await LeerAsync<object>(await c.PostAsync($"/pedidos-venta/{pedido.Id}/confirmar", null));

        async Task<DocumentoDto> EntregarAsync(decimal cuanto) => await CrearAsync<DocumentoDto>(c, $"/pedidos-venta/{pedido.Id}/entregar", new { Lineas = new[] { new { LineaPedidoId = pedido.Lineas[0].Id, Cantidad = cuanto } } });
        var (primero, segundo) = (await EntregarAsync(4m), await EntregarAsync(6m));

        var f = await CrearAsync<FacturaDto>(c, "/albaranes-venta/facturar", new { AlbaranIds = new[] { primero.Id } });
        (f.BaseImponible, f.TotalSuplidos, f.Total).Should().Be((40m, 35.5m, 79.5m));
        f = await CrearAsync<FacturaDto>(c, "/albaranes-venta/facturar", new { AlbaranIds = new[] { segundo.Id } });
        (f.BaseImponible, f.TotalSuplidos, f.Total).Should().Be((60m, 0m, 66m), "ya se le pidió con el primero");

        // Un albarán directo también lo lleva, y llega a su factura.
        var directo = await CrearAsync<DocumentoDto>(c, "/albaranes-venta", new { ClienteId = cliente, Lineas = new[] { new { ProductoId = tomate, Cantidad = 1m } }, Cargos = new[] { Tasas(20m) } });
        (await TextoAsync(c, $"/albaranes-venta/{directo.Id}/pdf")).Should().Contain("Suplido: Tasas de aduana");
        f = await CrearAsync<FacturaDto>(c, "/albaranes-venta/facturar", new { AlbaranIds = new[] { directo.Id } });
        (f.BaseImponible, f.Total).Should().Be((10m, 31m));
        f.Suplidos.Single().Justificante.Should().Be("DUA 26ES0021");
    }

    [Fact]
    public async Task Uno_guardado_se_aplica_al_facturar_y_en_dolares_cada_importe_va_en_las_dos_monedas()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var guardado = await CrearAsync<CargoDto>(c, "/parametros/cargos-defecto", new { Concepto = "Tasa de residuos", Valor = 5m, Destino = "Suplido", Ambito = "Global", Orden = 1 });
        (guardado.CodigoIva, guardado.Destino).Should().Be(("NOSUJETO", "Suplido"));

        var suya = await CrearAsync<FacturaDto>(c, "/facturas", new { ClienteId = cliente, Lineas = Servicio() });
        (suya.TotalSuplidos, suya.Total).Should().Be((5m, 126m));

        var f = await CrearAsync<FacturaDto>(c, "/facturas", new { ClienteId = cliente, Divisa = "USD", Cambio = 1.25m, OmitirCargosDefecto = true, Lineas = Servicio(), Cargos = new[] { Tasas(50m) } });
        (f.TotalSuplidos, f.Total).Should().Be((40m, 136.8m));
        f.Suplidos.Single().ImporteDivisa.Should().Be(50m);
        (await TextoAsync(c, $"/facturas/{f.Id}/pdf")).Should().Contain("Suplido: Tasas de aduana").And.Contain("50,00 USD").And.Contain("171,00");
    }

    [Fact]
    public async Task Se_corrige_con_la_factura_y_solo_no_se_corrige_por_diferencias()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var f = await CrearAsync<FacturaDto>(c, "/facturas", new { ClienteId = cliente, Lineas = Servicio(), Cargos = new[] { Tasas(40m) } });
        var (linea, tasas) = (f.Lineas[0].Id, f.Suplidos[0].Id);
        object Cuerpo(string metodo, object[] lineas, params object[] suplidos) => new { FacturaIds = new[] { f.Id }, Metodo = metodo, Causa = metodo == "Diferencias" ? "DescuentoPosterior" : "ErrorImporte", Lineas = lineas, Suplidos = suplidos };
        object[] rebajada = [new { LineaId = linea, Cantidad = 1m, PrecioUnitario = 80m }];

        await ProblemaAsync(await c.PostAsJsonAsync("/facturas/rectificar", Cuerpo("Diferencias", [], new { SuplidoId = tasas, Importe = 10m })), "rectificativa.solo_suplidos");
        await ProblemaAsync(await c.PostAsJsonAsync("/facturas/rectificar", Cuerpo("Diferencias", rebajada, new { SuplidoId = Guid.NewGuid(), Importe = 10m })), "rectificativa.suplido_no_encontrado");
        await ProblemaAsync(await c.PostAsJsonAsync("/facturas/rectificar", Cuerpo("Diferencias", rebajada, new { Concepto = "Timbre", Importe = 2m })), "rectificativa.suplido_nuevo");

        var prevista = await CrearAsync<PrevistaDto>(c, "/facturas/rectificar/prever", Cuerpo("Diferencias", rebajada, new { SuplidoId = tasas, Importe = 30m }));
        (prevista.Antes, prevista.Despues, prevista.Importes).Should().Be((new ImportesDto(100m, 40m, 161m), new ImportesDto(80m, 30m, 126.8m), new ImportesDto(-20m, -10m, -34.2m)));
        prevista.Suplidos.Single().Importe.Should().Be(-10m);

        var abono = await CrearAsync<FacturaDto>(c, "/facturas/rectificar", Cuerpo("Diferencias", rebajada, new { SuplidoId = tasas, Importe = 30m }));
        (abono.BaseImponible, abono.TotalSuplidos, abono.Total).Should().Be((-20m, -10m, -34.2m));
        (await TextoAsync(c, $"/facturas/{abono.Id}/pdf")).Should().Contain("Suplido: Tasas de aduana (DUA 26ES0021) -10,00");
        var hoy = (await c.GetFromJsonAsync<PropuestaDto>($"/facturas/rectificar/propuesta?ids={f.Id}"))!.Facturas.Single();
        hoy.Importes.Should().Be(new ImportesDto(80m, 30m, 126.8m));
        hoy.Suplidos.Single().Should().Be(new SuplidoPorRectificarDto(tasas, "Tasas de aduana", 40m, 30m));

        // La factura entera otra vez: el que no se toca se queda, el que se pone a cero se quita y se puede añadir otro.
        f = await CrearAsync<FacturaDto>(c, "/facturas", new { ClienteId = cliente, Lineas = Servicio(), Cargos = new[] { Tasas(40m), new { Concepto = "Visado", Valor = 12m, Destino = "Suplido" } } });
        var buena = await CrearAsync<FacturaDto>(c, "/facturas/rectificar", Cuerpo("Sustitucion", [], new { SuplidoId = f.Suplidos[1].Id, Importe = 0m }, new { Concepto = "Timbre", Importe = 2m, Justificante = "T-1" }));
        buena.Suplidos.Select(s => (s.Concepto, s.Justificante, s.Importe)).Should().Equal(("Tasas de aduana", "DUA 26ES0021", 40m), ("Timbre", "T-1", 2m));
        (buena.BaseImponible, buena.Total).Should().Be((100m, 163m));
    }

    [Fact]
    public async Task Lo_que_no_es_un_suplido_se_dice()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        Task<HttpResponseMessage> Con(object cargo) => c.PostAsJsonAsync("/facturas", new { ClienteId = cliente, Lineas = Servicio(), Cargos = new[] { cargo } });

        await ProblemaAsync(await Con(new { Concepto = "Tasas", Valor = 3m, Calculo = "Porcentaje", Destino = "Suplido" }), "cargo.suplido_importe");
        await ProblemaAsync(await Con(new { Concepto = "Tasas", Valor = 3m, EsAbono = true, Destino = "Suplido" }), "cargo.suplido_abono");
        await ProblemaAsync(await Con(new { Concepto = "Tasas", Valor = 3m, Destino = "Suplido", Justificante = new string('9', 61) }), "cargo.justificante_largo");
        await ProblemaAsync(await Con(new { Concepto = "Tasas", Valor = 3m, Destino = "Suplido", Cuenta = "888" }), "cargo.cuenta_inexistente");
        await ProblemaAsync(await c.PostAsJsonAsync("/facturas", new { ClienteId = cliente, Lineas = Array.Empty<object>(), Cargos = new[] { Tasas() } }), "factura.sin_lineas");
    }
}
