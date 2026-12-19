using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// B0-8: anular una factura deshace lo que hizo su emisión (contrasiento o cancelación del pendiente,
/// stock devuelto, fuera de cartera y remesas) y exige deshacer antes los cobros; la rectificativa
/// contabiliza la diferencia con la original, hereda sus plazos y cobros y mueve el stock por la
/// diferencia de cantidades.
/// </summary>
public sealed class AnulacionYRectificativaTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public AnulacionYRectificativaTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record FacturaResp(Guid Id, string NumeroCompleto, string Estado, decimal BaseImponible, decimal CuotaIva, decimal Total);
    private sealed record ApunteResp(string CuentaCodigo, decimal Debe, decimal Haber);
    private sealed record AsientoResp(Guid Id, string Concepto, string Origen, List<ApunteResp> Apuntes);
    private sealed record PendienteResp(Guid Id, string Sentido, string Referencia, decimal BaseImponible, decimal Total);
    private sealed record LoteResp(int Contabilizados);
    private sealed record MovimientoResp(Guid Id, string Sentido, decimal Importe, DateOnly Fecha, string? Metodo);
    private sealed record SaldoResp(decimal Total, decimal Liquidado, decimal Pendiente, string Estado, List<MovimientoResp> Movimientos);
    private sealed record ProblemaResp(string Title);
    private sealed record LineaDetalleResp(Guid? ProductoId, string Descripcion);
    private sealed record DetalleResp(List<LineaDetalleResp> Lineas);
    private sealed record ProductoResp(Guid Id, decimal Stock);
    private sealed record MovimientoStockResp(string Tipo, decimal Cantidad, decimal StockResultante, string? Motivo);
    private sealed record LineaCartera(Guid FacturaId, int Numero, int TotalPlazos, DateOnly Fecha, decimal Importe, decimal Pendiente);
    private sealed record CarteraResp(List<LineaCartera> Vencimientos);
    private sealed record RemesaResp(int NumeroAdeudos, decimal Total, List<string> Omitidas);

    private static readonly int Ejercicio = DateTime.UtcNow.Year;

    private static async Task ModoCompletoAsync(HttpClient c, bool automatica)
    {
        (await c.PutAsJsonAsync("/contabilidad/modo", new { Modo = "Completo" })).StatusCode.Should().Be(HttpStatusCode.OK);
        if (automatica)
        {
            (await c.PutAsJsonAsync("/contabilidad/contabilizacion-automatica", new { Automatica = true })).IsSuccessStatusCode.Should().BeTrue();
        }
    }

    private static async Task<Guid> ClienteAsync(HttpClient c, object? datos = null) =>
        (await (await c.PostAsJsonAsync("/clientes", datos ?? new { Nombre = "Cliente Anulaciones SL", NifFiscal = "B12345674" }))
            .Content.ReadFromJsonAsync<IdResp>())!.Id;

    private static object Linea(decimal precio, decimal cantidad = 1m, Guid? productoId = null) =>
        new { Cantidad = cantidad, Descripcion = "Género", PrecioUnitario = precio, CodigoIva = "IVA21", ProductoId = productoId };

    private static async Task<FacturaResp> EmitirAsync(HttpClient c, Guid clienteId, object linea, Guid? formaPagoId = null)
    {
        var resp = await c.PostAsJsonAsync("/facturas", new { ClienteId = clienteId, FormaPagoId = formaPagoId, Lineas = new[] { linea } });
        resp.StatusCode.Should().Be(HttpStatusCode.Created, await resp.Content.ReadAsStringAsync());
        return (await resp.Content.ReadFromJsonAsync<FacturaResp>())!;
    }

    private static async Task<FacturaResp> RectificarAsync(HttpClient c, Guid facturaId, object linea)
    {
        var resp = await c.PostAsJsonAsync($"/facturas/{facturaId}/rectificar", new { Motivo = "Error en el precio", Lineas = new[] { linea } });
        resp.StatusCode.Should().Be(HttpStatusCode.Created, await resp.Content.ReadAsStringAsync());
        return (await resp.Content.ReadFromJsonAsync<FacturaResp>())!;
    }

    private static Task<HttpResponseMessage> AnularAsync(HttpClient c, Guid facturaId) =>
        c.PostAsJsonAsync($"/facturas/{facturaId}/anular", new { Motivo = "Emitida por error" });

    private static async Task<List<AsientoResp>> DiarioAsync(HttpClient c) =>
        (await c.GetFromJsonAsync<List<AsientoResp>>($"/contabilidad/diario?ejercicio={Ejercicio}"))!;

    private static async Task<List<PendienteResp>> PendientesAsync(HttpClient c) =>
        (await c.GetFromJsonAsync<List<PendienteResp>>("/contabilidad/pendientes"))!;

    private static async Task ContabilizarAsync(HttpClient c, Guid pendienteId) =>
        (await (await c.PostAsJsonAsync("/contabilidad/pendientes/contabilizar", new { Ids = new[] { pendienteId } }))
            .Content.ReadFromJsonAsync<LoteResp>())!.Contabilizados.Should().Be(1);

    private static async Task<SaldoResp> SaldoAsync(HttpClient c, Guid facturaId) =>
        (await c.GetFromJsonAsync<SaldoResp>($"/facturas/{facturaId}/saldo"))!;

    private static async Task CobrarAsync(HttpClient c, Guid facturaId, decimal importe)
    {
        var resp = await c.PostAsJsonAsync("/cobros", new { FacturaId = facturaId, Importe = importe, Metodo = "Transferencia" });
        resp.StatusCode.Should().Be(HttpStatusCode.OK, await resp.Content.ReadAsStringAsync());
    }

    private static async Task<Guid> ArticuloConStockAsync(HttpClient c, decimal stock) =>
        (await (await c.PostAsJsonAsync("/productos", new { Nombre = "Saco de pienso", PrecioUnitario = 20m, Tipo = "Bien", ControlarStock = true, StockInicial = stock }))
            .Content.ReadFromJsonAsync<ProductoResp>())!.Id;

    private static async Task<decimal> StockAsync(HttpClient c, Guid productoId) =>
        (await c.GetFromJsonAsync<ProductoResp>($"/productos/{productoId}"))!.Stock;

    private static decimal Saldo(IEnumerable<AsientoResp> asientos, string cuenta) =>
        asientos.SelectMany(a => a.Apuntes).Where(x => x.CuentaCodigo == cuenta).Sum(x => x.Debe - x.Haber);

    // ------------------------------------------------------------------------------------ Anulación

    [Fact]
    public async Task Anular_una_factura_contabilizada_genera_el_contrasiento_y_deja_las_cuentas_a_cero()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await ModoCompletoAsync(c, automatica: true);
        var factura = await EmitirAsync(c, await ClienteAsync(c), Linea(100m));
        (await DiarioAsync(c)).Should().ContainSingle(a => a.Origen == "Venta");

        var resp = await AnularAsync(c, factura.Id);

        resp.StatusCode.Should().Be(HttpStatusCode.OK, await resp.Content.ReadAsStringAsync());
        var diario = await DiarioAsync(c);
        var contra = diario.Single(a => a.Origen == "Anulacion");
        contra.Concepto.Should().Contain(factura.NumeroCompleto);
        contra.Apuntes.Should().Contain(x => x.CuentaCodigo == "430" && x.Haber == 121m);
        contra.Apuntes.Should().Contain(x => x.CuentaCodigo == "705" && x.Debe == 100m);
        contra.Apuntes.Should().Contain(x => x.CuentaCodigo == "477" && x.Debe == 21m);
        Saldo(diario, "430").Should().Be(0m);
        Saldo(diario, "705").Should().Be(0m);
        Saldo(diario, "477").Should().Be(0m);
    }

    [Fact]
    public async Task Anular_una_factura_pendiente_de_contabilizar_la_saca_de_pendientes_sin_asiento()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await ModoCompletoAsync(c, automatica: false);
        var factura = await EmitirAsync(c, await ClienteAsync(c), Linea(100m));
        (await PendientesAsync(c)).Should().ContainSingle(p => p.Sentido == "Venta");

        (await AnularAsync(c, factura.Id)).StatusCode.Should().Be(HttpStatusCode.OK);

        (await PendientesAsync(c)).Should().NotContain(p => p.Sentido == "Venta");
        (await DiarioAsync(c)).Should().BeEmpty();
    }

    [Fact]
    public async Task Anular_devuelve_al_stock_lo_que_la_venta_desconto()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var articulo = await ArticuloConStockAsync(c, 10m);
        var factura = await EmitirAsync(c, await ClienteAsync(c), Linea(20m, 3m, articulo));
        (await StockAsync(c, articulo)).Should().Be(7m);

        (await AnularAsync(c, factura.Id)).StatusCode.Should().Be(HttpStatusCode.OK);

        (await StockAsync(c, articulo)).Should().Be(10m);
        var movs = (await c.GetFromJsonAsync<List<MovimientoStockResp>>($"/productos/{articulo}/stock"))!;
        movs.Should().ContainSingle(m => m.Tipo == "DevolucionVenta" && m.Cantidad == 3m && m.StockResultante == 10m
            && m.Motivo!.Contains(factura.NumeroCompleto));
    }

    [Fact]
    public async Task Una_factura_con_cobros_no_se_anula_hasta_deshacerlos()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var factura = await EmitirAsync(c, await ClienteAsync(c), Linea(100m));
        await CobrarAsync(c, factura.Id, 50m);

        var bloqueada = await AnularAsync(c, factura.Id);
        bloqueada.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await bloqueada.Content.ReadFromJsonAsync<ProblemaResp>())!.Title.Should().Contain("Deshaz los cobros");

        var cobro = (await SaldoAsync(c, factura.Id)).Movimientos.Single();
        (await c.DeleteAsync($"/tesoreria/movimientos/{cobro.Id}")).StatusCode.Should().Be(HttpStatusCode.NoContent);

        var saldo = await SaldoAsync(c, factura.Id);
        saldo.Liquidado.Should().Be(0m);
        saldo.Pendiente.Should().Be(121m);
        saldo.Movimientos.Should().BeEmpty();
        (await AnularAsync(c, factura.Id)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Deshacer_un_cobro_que_no_existe_da_404()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await c.DeleteAsync($"/tesoreria/movimientos/{Guid.NewGuid()}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Una_factura_anulada_no_admite_cobros_ni_sale_en_la_cartera_ni_en_la_remesa()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await c.PutAsJsonAsync("/empresas/actual/cobro", new { Iban = "ES9121000418450200051332", IdentificadorAcreedor = "ES12345M1234567890" });
        var clienteId = await ClienteAsync(c, new { Nombre = "Domiciliado SL", NifFiscal = "B12345674", Iban = "ES7620770024003102575766", MandatoReferencia = "MND-1", MandatoFecha = "2025-01-10" });
        var viva = await EmitirAsync(c, clienteId, Linea(100m));
        var anulada = await EmitirAsync(c, clienteId, Linea(50m));
        (await AnularAsync(c, anulada.Id)).StatusCode.Should().Be(HttpStatusCode.OK);

        var cobro = await c.PostAsJsonAsync("/cobros", new { FacturaId = anulada.Id, Importe = 10m });
        cobro.StatusCode.Should().Be(HttpStatusCode.Conflict);

        var cartera = (await c.GetFromJsonAsync<CarteraResp>("/informes/cartera-vencimientos"))!;
        cartera.Vencimientos.Should().NotContain(v => v.FacturaId == anulada.Id);
        cartera.Vencimientos.Should().Contain(v => v.FacturaId == viva.Id);

        var remesa = (await (await c.PostAsJsonAsync("/tesoreria/remesa", new { FacturaIds = new[] { viva.Id, anulada.Id } }))
            .Content.ReadFromJsonAsync<RemesaResp>())!;
        remesa.NumeroAdeudos.Should().Be(1);
        remesa.Total.Should().Be(121m);
        remesa.Omitidas.Should().ContainSingle(o => o.Contains(anulada.NumeroCompleto) && o.Contains("anulada"));
    }

    [Fact]
    public async Task Una_rectificativa_no_se_anula()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var original = await EmitirAsync(c, await ClienteAsync(c), Linea(100m));
        var rect = await RectificarAsync(c, original.Id, Linea(80m));

        var resp = await AnularAsync(c, rect.Id);

        resp.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await c.GetFromJsonAsync<FacturaResp>($"/facturas/{rect.Id}"))!.Estado.Should().Be("Emitida");
    }

    // ------------------------------------------------------------------------------- Rectificativa

    [Fact]
    public async Task La_rectificativa_que_rebaja_la_factura_contabiliza_la_diferencia_en_negativo()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await ModoCompletoAsync(c, automatica: false);
        var original = await EmitirAsync(c, await ClienteAsync(c), Linea(100m));
        await ContabilizarAsync(c, (await PendientesAsync(c)).Single(p => p.Sentido == "Venta").Id);

        var rect = await RectificarAsync(c, original.Id, Linea(60m));   // 72,60: baja 40 de base y 8,40 de IVA

        var pendiente = (await PendientesAsync(c)).Single(p => p.Sentido == "Venta");
        pendiente.Referencia.Should().Contain(rect.NumeroCompleto).And.Contain(original.NumeroCompleto);
        pendiente.BaseImponible.Should().Be(-40m);
        pendiente.Total.Should().Be(-48.40m);
        await ContabilizarAsync(c, pendiente.Id);

        var diario = await DiarioAsync(c);
        var asiento = diario.Single(a => a.Concepto.Contains(rect.NumeroCompleto));
        asiento.Apuntes.Sum(x => x.Debe).Should().Be(asiento.Apuntes.Sum(x => x.Haber));
        asiento.Apuntes.Should().Contain(x => x.CuentaCodigo == "430" && x.Haber == 48.40m);
        asiento.Apuntes.Should().Contain(x => x.CuentaCodigo == "705" && x.Debe == 40m);
        asiento.Apuntes.Should().Contain(x => x.CuentaCodigo == "477" && x.Debe == 8.40m);
        asiento.Apuntes.Should().OnlyContain(x => x.Debe >= 0m && x.Haber >= 0m);

        // Lo contabilizado de las dos queda igual que la rectificativa sola.
        Saldo(diario, "430").Should().Be(rect.Total);
        Saldo(diario, "705").Should().Be(-rect.BaseImponible);
        Saldo(diario, "477").Should().Be(-rect.CuotaIva);
    }

    [Fact]
    public async Task Con_contabilizacion_automatica_la_rectificativa_que_sube_la_factura_se_asienta_al_emitir()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await ModoCompletoAsync(c, automatica: true);
        var original = await EmitirAsync(c, await ClienteAsync(c), Linea(100m));

        var rect = await RectificarAsync(c, original.Id, Linea(150m));

        var asiento = (await DiarioAsync(c)).Single(a => a.Concepto.Contains(rect.NumeroCompleto));
        asiento.Apuntes.Should().Contain(x => x.CuentaCodigo == "430" && x.Debe == 60.50m);
        asiento.Apuntes.Should().Contain(x => x.CuentaCodigo == "705" && x.Haber == 50m);
        asiento.Apuntes.Should().Contain(x => x.CuentaCodigo == "477" && x.Haber == 10.50m);
    }

    [Fact]
    public async Task Una_rectificativa_que_solo_cambia_el_texto_no_genera_asiento()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await ModoCompletoAsync(c, automatica: false);
        var original = await EmitirAsync(c, await ClienteAsync(c), Linea(100m));
        await ContabilizarAsync(c, (await PendientesAsync(c)).Single().Id);

        await RectificarAsync(c, original.Id, new { Cantidad = 1m, Descripcion = "Género (descripción corregida)", PrecioUnitario = 100m, CodigoIva = "IVA21" });

        (await PendientesAsync(c)).Should().BeEmpty();
    }

    [Fact]
    public async Task La_rectificativa_hereda_los_plazos_y_los_cobros_de_la_original()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var formaPago = (await (await c.PostAsJsonAsync("/formas-pago", new
        {
            Nombre = "30/60/90 rectificable",
            GeneraVencimiento = true,
            DiasVencimiento = 30,
            RegistrarPagoAutomatico = false,
            NumeroPlazos = 3,
            DiasEntrePlazos = 30,
        })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        var original = await EmitirAsync(c, await ClienteAsync(c), Linea(300m), formaPago);   // 363 en 3 plazos
        await CobrarAsync(c, original.Id, 50m);                                               // parte del primer plazo
        var plazosOriginal = (await c.GetFromJsonAsync<CarteraResp>("/informes/cartera-vencimientos"))!
            .Vencimientos.Where(v => v.FacturaId == original.Id).OrderBy(v => v.Numero).Select(v => v.Fecha).ToList();

        var rect = await RectificarAsync(c, original.Id, Linea(150m));                        // 181,50

        var saldoRect = await SaldoAsync(c, rect.Id);
        saldoRect.Liquidado.Should().Be(50m);
        saldoRect.Pendiente.Should().Be(131.50m);
        (await SaldoAsync(c, original.Id)).Movimientos.Should().BeEmpty();

        var cartera = (await c.GetFromJsonAsync<CarteraResp>("/informes/cartera-vencimientos"))!;
        cartera.Vencimientos.Should().NotContain(v => v.FacturaId == original.Id);
        var plazos = cartera.Vencimientos.Where(v => v.FacturaId == rect.Id).OrderBy(v => v.Numero).ToList();
        plazos.Should().HaveCount(3);
        plazos.Select(v => v.Fecha).Should().Equal(plazosOriginal);
        plazos.Sum(v => v.Importe).Should().Be(181.50m);
        plazos.Sum(v => v.Pendiente).Should().Be(131.50m);
        plazos[0].Pendiente.Should().Be(plazos[0].Importe - 50m);

        // La original rectificada ya no admite cobros: se cobra la rectificativa.
        (await c.PostAsJsonAsync("/cobros", new { FacturaId = original.Id, Importe = 1m })).StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task El_detalle_de_la_factura_devuelve_el_articulo_de_cada_linea_para_poder_rectificarla()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var articulo = await ArticuloConStockAsync(c, 10m);
        var factura = await EmitirAsync(c, await ClienteAsync(c), Linea(20m, 2m, articulo));

        var detalle = (await c.GetFromJsonAsync<DetalleResp>($"/facturas/{factura.Id}"))!;

        detalle.Lineas.Should().ContainSingle().Which.ProductoId.Should().Be(articulo);
    }

    [Fact]
    public async Task La_rectificativa_mueve_el_stock_solo_por_la_diferencia_de_cantidades()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var articulo = await ArticuloConStockAsync(c, 10m);
        var original = await EmitirAsync(c, await ClienteAsync(c), Linea(20m, 4m, articulo));
        (await StockAsync(c, articulo)).Should().Be(6m);

        await RectificarAsync(c, original.Id, Linea(20m, 1m, articulo));
        (await StockAsync(c, articulo)).Should().Be(9m);

        var segunda = await EmitirAsync(c, await ClienteAsync(c, new { Nombre = "Otro cliente SL", NifFiscal = "B12345674" }), Linea(20m, 2m, articulo));
        (await StockAsync(c, articulo)).Should().Be(7m);
        await RectificarAsync(c, segunda.Id, Linea(20m, 5m, articulo));
        (await StockAsync(c, articulo)).Should().Be(4m);
    }
}
