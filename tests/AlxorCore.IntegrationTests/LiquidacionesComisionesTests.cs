using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Pruebas de integración de las <b>liquidaciones de comisiones</b>: lo pendiente al facturar o al cobrar, la
/// liquidación que lo congela (sin liquidar dos veces), lo que restan las facturas anuladas o rectificadas después, la
/// factura del agente como gasto a su ficha de acreedor y la anulación que lo devuelve todo a pendiente.
/// </summary>
public sealed class LiquidacionesComisionesTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public LiquidacionesComisionesTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);

    private sealed record Problema(string? Title, string? Codigo);

    private sealed record LineaResp(Guid FacturaId, string Factura, DateOnly Fecha, string? Cliente, decimal BaseVenta, decimal Comision,
        decimal PorcentajeDevengado, decimal YaLiquidado, decimal Importe);

    private sealed record PendienteResp(Guid ComercialId, string Comercial, string Tipo, string Devengo, bool FacturaAgente, int NumFacturas,
        decimal BaseVenta, decimal Importe, List<LineaResp> Lineas);

    private sealed record ResumenResp(decimal Importe, List<PendienteResp> Comerciales);

    private sealed record FacturaAgenteResp(Guid GastoId, string? Numero, DateOnly Fecha, decimal BaseImponible, string CodigoIva, decimal CuotaIva,
        decimal PorcentajeIrpf, decimal RetencionIrpf, decimal Total, string Estado);

    private sealed record LiquidacionResp(Guid Id, string Numero, Guid ComercialId, string Comercial, bool Agente, string Devengo, DateOnly Desde,
        DateOnly Hasta, string Estado, int NumFacturas, decimal BaseVenta, decimal Importe, Guid? GastoId, string? NumeroFacturaAgente,
        string? MotivoAnulacion, List<LineaResp> Lineas, FacturaAgenteResp? FacturaAgente);

    private sealed record GastoResp(Guid Id, Guid? ProveedorId, string Concepto, decimal BaseImponible, string Estado, string? NumeroFacturaProveedor);

    private sealed record ComercialResp(Guid Id, string Devengo);

    private const string Q2Desde = "2026-04-01";
    private const string Q2Hasta = "2026-06-30";
    private const string Q3Desde = "2026-07-01";
    private const string Q3Hasta = "2026-09-30";

    private static async Task<Guid> IdAsync(HttpResponseMessage r)
    {
        r.IsSuccessStatusCode.Should().BeTrue(await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<IdResp>())!.Id;
    }

    private static async Task<string?> CodigoAsync(HttpResponseMessage r) => (await r.Content.ReadFromJsonAsync<Problema>())?.Codigo;

    private static async Task<(Guid Comercial, Guid Cliente)> ComercialConClienteAsync(HttpClient c, object comercial)
    {
        var id = await IdAsync(await c.PostAsJsonAsync("/comerciales", comercial));
        var cliente = await IdAsync(await c.PostAsJsonAsync("/clientes", new { Nombre = "Cliente " + Guid.NewGuid().ToString("N")[..6], ComercialId = id }));
        return (id, cliente);
    }

    private static async Task<Guid> FacturaAsync(HttpClient c, Guid cliente, string fecha, decimal baseImponible)
    {
        var r = await c.PostAsJsonAsync("/facturas", new
        {
            ClienteId = cliente,
            FechaEmision = fecha,
            Lineas = new[] { new { Cantidad = 1m, Descripcion = "Servicio", PrecioUnitario = baseImponible, CodigoIva = "IVA21" } },
        });
        r.StatusCode.Should().Be(HttpStatusCode.Created, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<IdResp>())!.Id;
    }

    private static async Task<PendienteResp> PendienteAsync(HttpClient c, Guid comercial, string desde, string hasta) =>
        (await c.GetFromJsonAsync<PendienteResp>($"/comisiones/pendiente?comercialId={comercial}&desde={desde}&hasta={hasta}"))!;

    private static async Task<LiquidacionResp> LiquidarAsync(HttpClient c, object peticion)
    {
        var r = await c.PostAsJsonAsync("/comisiones/liquidaciones", peticion);
        r.StatusCode.Should().Be(HttpStatusCode.Created, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<LiquidacionResp>())!;
    }

    [Fact]
    public async Task Al_facturar_se_liquidan_las_facturas_del_periodo_una_sola_vez()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (comercial, cliente) = await ComercialConClienteAsync(c, new { Nombre = "Marta Gil", ComisionPorcentaje = 5m });
        await FacturaAsync(c, cliente, "2026-04-10", 1000m);
        await FacturaAsync(c, cliente, "2026-05-20", 400m);
        await FacturaAsync(c, cliente, "2026-07-02", 800m);

        var pendiente = await PendienteAsync(c, comercial, Q2Desde, Q2Hasta);
        pendiente.Devengo.Should().Be("AlFacturar");
        pendiente.NumFacturas.Should().Be(2);
        pendiente.BaseVenta.Should().Be(1400m);
        pendiente.Importe.Should().Be(70m);
        pendiente.Lineas.Select(l => l.Importe).Should().Equal(50m, 20m);

        var resumen = await c.GetFromJsonAsync<ResumenResp>($"/comisiones/pendiente?desde={Q2Desde}&hasta={Q2Hasta}");
        resumen!.Comerciales.Should().ContainSingle(x => x.ComercialId == comercial).Which.Importe.Should().Be(70m);
        resumen.Comerciales.Single().Lineas.Should().BeEmpty("el resumen no trae las facturas");

        var liquidacion = await LiquidarAsync(c, new { ComercialId = comercial, Desde = Q2Desde, Hasta = Q2Hasta, Observaciones = "Segundo trimestre" });
        liquidacion.Numero.Should().MatchRegex(@"^LC-\d{4}-00001$");
        liquidacion.Estado.Should().Be("Emitida");
        liquidacion.Comercial.Should().Be("Marta Gil");
        liquidacion.Importe.Should().Be(70m);
        liquidacion.Lineas.Should().HaveCount(2);

        (await PendienteAsync(c, comercial, Q2Desde, Q2Hasta)).Importe.Should().Be(0m);
        var otra = await c.PostAsJsonAsync("/comisiones/liquidaciones", new { ComercialId = comercial, Desde = Q2Desde, Hasta = Q2Hasta });
        otra.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await CodigoAsync(otra)).Should().Be("liquidacion_comisiones.vacia");

        // Un periodo que solapa no vuelve a sacar lo liquidado: solo la de julio.
        (await PendienteAsync(c, comercial, "2026-05-01", Q3Hasta)).Lineas.Should().ContainSingle().Which.Importe.Should().Be(40m);

        var lista = await c.GetFromJsonAsync<List<LiquidacionResp>>($"/comisiones/liquidaciones?comercialId={comercial}");
        lista!.Should().ContainSingle().Which.NumFacturas.Should().Be(2);
        var detalle = await c.GetFromJsonAsync<LiquidacionResp>($"/comisiones/liquidaciones/{liquidacion.Id}");
        detalle!.Lineas.Should().HaveCount(2);

        var pdf = await c.GetAsync(new Uri($"/comisiones/liquidaciones/{liquidacion.Id}/pdf", UriKind.Relative));
        pdf.StatusCode.Should().Be(HttpStatusCode.OK);
        pdf.Content.Headers.ContentType!.MediaType.Should().Be("application/pdf");
        (await pdf.Content.ReadAsByteArrayAsync()).Length.Should().BeGreaterThan(1000);

        // Otra empresa no la ve.
        var (otraEmpresa, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await otraEmpresa.GetAsync(new Uri($"/comisiones/liquidaciones/{liquidacion.Id}", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await otraEmpresa.GetFromJsonAsync<List<LiquidacionResp>>("/comisiones/liquidaciones"))!.Should().BeEmpty();
    }

    [Fact]
    public async Task Una_factura_liquidada_que_se_anula_o_se_rectifica_resta_su_comision_en_la_siguiente()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (comercial, cliente) = await ComercialConClienteAsync(c, new { Nombre = "Iván Prats", ComisionPorcentaje = 10m });
        var f1 = await FacturaAsync(c, cliente, "2026-04-10", 1000m);
        var f2 = await FacturaAsync(c, cliente, "2026-04-20", 500m);
        (await LiquidarAsync(c, new { ComercialId = comercial, Desde = Q2Desde, Hasta = Q2Hasta })).Importe.Should().Be(150m);

        (await c.PostAsJsonAsync($"/facturas/{f1}/anular", new { Motivo = "Emitida por error" })).StatusCode.Should().Be(HttpStatusCode.OK);
        var rect = await c.PostAsJsonAsync($"/facturas/{f2}/rectificar", new
        {
            Motivo = "Precio mal puesto",
            FechaEmision = "2026-08-10",
            Lineas = new[] { new { Cantidad = 1m, Descripcion = "Servicio", PrecioUnitario = 300m, CodigoIva = "IVA21" } },
        });
        rect.StatusCode.Should().Be(HttpStatusCode.Created, await rect.Content.ReadAsStringAsync());

        var q3 = await PendienteAsync(c, comercial, Q3Desde, Q3Hasta);
        q3.Lineas.Select(l => (l.YaLiquidado, l.Importe)).Should().BeEquivalentTo(new[] { (100m, -100m), (50m, -50m), (0m, 30m) });
        q3.Importe.Should().Be(-120m);

        var liquidacion = await LiquidarAsync(c, new { ComercialId = comercial, Desde = Q3Desde, Hasta = Q3Hasta });
        liquidacion.Importe.Should().Be(-120m, "resulta a favor de la empresa");
        (await PendienteAsync(c, comercial, Q3Desde, Q3Hasta)).Importe.Should().Be(0m);
    }

    [Fact]
    public async Task Al_cobrar_se_liquida_lo_cobrado_hasta_el_fin_del_periodo()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (comercial, cliente) = await ComercialConClienteAsync(c, new { Nombre = "Sara Mas", ComisionPorcentaje = 10m });
        (await c.PutAsJsonAsync($"/comerciales/{comercial}", new { Devengo = "AlCobrar" })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await c.GetFromJsonAsync<ComercialResp>($"/comerciales/{comercial}"))!.Devengo.Should().Be("AlCobrar");

        var f = await FacturaAsync(c, cliente, "2026-04-10", 1000m);
        (await c.PostAsJsonAsync("/cobros", new { FacturaId = f, Importe = 605m, Fecha = "2026-05-05" })).IsSuccessStatusCode.Should().BeTrue();
        (await c.PostAsJsonAsync("/cobros", new { FacturaId = f, Importe = 605m, Fecha = "2026-07-05" })).IsSuccessStatusCode.Should().BeTrue();

        var q2 = await PendienteAsync(c, comercial, Q2Desde, Q2Hasta);
        q2.Devengo.Should().Be("AlCobrar");
        var linea = q2.Lineas.Should().ContainSingle().Subject;
        linea.Comision.Should().Be(100m);
        linea.PorcentajeDevengado.Should().Be(50m);
        linea.Importe.Should().Be(50m);
        (await LiquidarAsync(c, new { ComercialId = comercial, Desde = Q2Desde, Hasta = Q2Hasta })).Importe.Should().Be(50m);

        var q3 = await PendienteAsync(c, comercial, Q3Desde, Q3Hasta);
        q3.Lineas.Should().ContainSingle().Which.Should().Match<LineaResp>(l => l.YaLiquidado == 50m && l.Importe == 50m && l.PorcentajeDevengado == 100m);
    }

    [Fact]
    public async Task El_agente_factura_sus_comisiones_como_gasto_a_su_ficha_de_acreedor_con_su_IVA_e_IRPF()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var acreedor = await IdAsync(await c.PostAsJsonAsync("/proveedores", new
        {
            Nombre = "Lorena Vidal (agente)", NifFiscal = Ayudas.GenerarNif(), EsAcreedor = true, TipoAcreedor = "Comisionista",
            CodigoIvaDefecto = "IVA21", PorcentajeIrpfDefecto = 15m,
        }));
        var (agente, cliente) = await ComercialConClienteAsync(c, new { Nombre = "Lorena Vidal", Tipo = "Agente", ProveedorId = acreedor, ComisionPorcentaje = 10m });
        var (vendedor, clienteVendedor) = await ComercialConClienteAsync(c, new { Nombre = "Vendedor de casa", ComisionPorcentaje = 10m });
        var (sinAcreedor, clienteSinAcreedor) = await ComercialConClienteAsync(c, new { Nombre = "Agente sin ficha", Tipo = "Agente", ComisionPorcentaje = 10m });
        await FacturaAsync(c, cliente, "2026-04-10", 1000m);
        await FacturaAsync(c, clienteVendedor, "2026-04-11", 1000m);
        await FacturaAsync(c, clienteSinAcreedor, "2026-04-12", 1000m);

        (await PendienteAsync(c, agente, Q2Desde, Q2Hasta)).FacturaAgente.Should().BeTrue();
        (await PendienteAsync(c, sinAcreedor, Q2Desde, Q2Hasta)).FacturaAgente.Should().BeFalse();

        var deVendedor = await c.PostAsJsonAsync("/comisiones/liquidaciones", new { ComercialId = vendedor, Desde = Q2Desde, Hasta = Q2Hasta, RegistrarFacturaAgente = true });
        (await CodigoAsync(deVendedor)).Should().Be("liquidacion_comisiones.no_agente");
        var deSinAcreedor = await c.PostAsJsonAsync("/comisiones/liquidaciones", new { ComercialId = sinAcreedor, Desde = Q2Desde, Hasta = Q2Hasta, RegistrarFacturaAgente = true });
        (await CodigoAsync(deSinAcreedor)).Should().Be("liquidacion_comisiones.sin_acreedor");
        (await c.GetFromJsonAsync<List<LiquidacionResp>>("/comisiones/liquidaciones"))!.Should().BeEmpty("si la factura no se puede registrar, no se liquida");

        var liquidacion = await LiquidarAsync(c, new
        {
            ComercialId = agente, Desde = Q2Desde, Hasta = Q2Hasta, RegistrarFacturaAgente = true, NumeroFacturaAgente = "LV-2026-07", FechaFacturaAgente = "2026-07-03",
        });
        liquidacion.Agente.Should().BeTrue();
        liquidacion.NumeroFacturaAgente.Should().Be("LV-2026-07");
        var factura = liquidacion.FacturaAgente!;
        factura.BaseImponible.Should().Be(100m);
        factura.CodigoIva.Should().Be("IVA21");
        factura.CuotaIva.Should().Be(21m);
        factura.PorcentajeIrpf.Should().Be(15m);
        factura.RetencionIrpf.Should().Be(15m);
        factura.Total.Should().Be(106m);
        factura.Fecha.Should().Be(new DateOnly(2026, 7, 3));
        factura.Estado.Should().Be("Registrado");

        var gasto = await c.GetFromJsonAsync<GastoResp>($"/gastos/{factura.GastoId}");
        gasto!.ProveedorId.Should().Be(acreedor);
        gasto.NumeroFacturaProveedor.Should().Be("LV-2026-07");
        gasto.Concepto.Should().Contain(liquidacion.Numero);

        var otra = await c.PostAsJsonAsync($"/comisiones/liquidaciones/{liquidacion.Id}/factura-agente", new { Numero = "LV-2" });
        otra.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await CodigoAsync(otra)).Should().Be("liquidacion_comisiones.ya_facturada");
    }

    [Fact]
    public async Task La_factura_del_agente_se_registra_despues_y_si_se_anula_desde_gastos_la_liquidacion_queda_sin_ella()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var acreedor = await IdAsync(await c.PostAsJsonAsync("/proveedores", new { Nombre = "Agencia Norte SL", EsAcreedor = true, TipoAcreedor = "Comisionista" }));
        var (agente, cliente) = await ComercialConClienteAsync(c, new { Nombre = "Agencia Norte", Tipo = "Agente", ProveedorId = acreedor, ComisionPorcentaje = 5m });
        await FacturaAsync(c, cliente, "2026-05-10", 2000m);

        var liquidacion = await LiquidarAsync(c, new { ComercialId = agente, Desde = Q2Desde, Hasta = Q2Hasta });
        liquidacion.GastoId.Should().BeNull();

        var registrar = await c.PostAsJsonAsync($"/comisiones/liquidaciones/{liquidacion.Id}/factura-agente", new { Numero = "AN-1" });
        registrar.StatusCode.Should().Be(HttpStatusCode.OK, await registrar.Content.ReadAsStringAsync());
        var conFactura = (await registrar.Content.ReadFromJsonAsync<LiquidacionResp>())!;
        conFactura.FacturaAgente!.BaseImponible.Should().Be(100m);

        (await c.PostAsync(new Uri($"/gastos/{conFactura.GastoId}/anular", UriKind.Relative), null)).StatusCode.Should().Be(HttpStatusCode.OK);
        var sinFactura = await c.GetFromJsonAsync<LiquidacionResp>($"/comisiones/liquidaciones/{liquidacion.Id}");
        sinFactura!.Estado.Should().Be("Emitida");
        sinFactura.GastoId.Should().BeNull();
        sinFactura.NumeroFacturaAgente.Should().BeNull();

        var otraVez = await c.PostAsJsonAsync($"/comisiones/liquidaciones/{liquidacion.Id}/factura-agente", new { Numero = "AN-1 bis" });
        otraVez.StatusCode.Should().Be(HttpStatusCode.OK, await otraVez.Content.ReadAsStringAsync());
        (await otraVez.Content.ReadFromJsonAsync<LiquidacionResp>())!.NumeroFacturaAgente.Should().Be("AN-1 bis");
    }

    [Fact]
    public async Task Anular_la_liquidacion_anula_la_factura_del_agente_y_lo_liquidado_vuelve_a_estar_pendiente()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var acreedor = await IdAsync(await c.PostAsJsonAsync("/proveedores", new { Nombre = "Agencia Sur SL", EsAcreedor = true, TipoAcreedor = "Comisionista" }));
        var (agente, cliente) = await ComercialConClienteAsync(c, new { Nombre = "Agencia Sur", Tipo = "Agente", ProveedorId = acreedor, ComisionPorcentaje = 10m });
        await FacturaAsync(c, cliente, "2026-06-10", 1000m);

        var pagada = await LiquidarAsync(c, new { ComercialId = agente, Desde = Q2Desde, Hasta = Q2Hasta, RegistrarFacturaAgente = true, NumeroFacturaAgente = "S-1" });
        (await c.PostAsJsonAsync("/pagos", new { GastoId = pagada.GastoId, Importe = 50m, Fecha = "2026-07-10" })).IsSuccessStatusCode.Should().BeTrue();

        var sinMotivo = await c.PostAsJsonAsync($"/comisiones/liquidaciones/{pagada.Id}/anular", new { Motivo = " " });
        (await CodigoAsync(sinMotivo)).Should().Be("liquidacion_comisiones.sin_motivo");
        var conPago = await c.PostAsJsonAsync($"/comisiones/liquidaciones/{pagada.Id}/anular", new { Motivo = "Periodo equivocado" });
        conPago.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await CodigoAsync(conPago)).Should().Be("liquidacion_comisiones.factura_agente");
        (await c.GetFromJsonAsync<LiquidacionResp>($"/comisiones/liquidaciones/{pagada.Id}"))!.Estado.Should().Be("Emitida");
        (await PendienteAsync(c, agente, Q2Desde, Q2Hasta)).Importe.Should().Be(0m);

        // Sin pagos, la anulación arrastra la factura del agente.
        var (c2, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var acreedor2 = await IdAsync(await c2.PostAsJsonAsync("/proveedores", new { Nombre = "Agencia Este SL", EsAcreedor = true, TipoAcreedor = "Comisionista" }));
        var (agente2, cliente2) = await ComercialConClienteAsync(c2, new { Nombre = "Agencia Este", Tipo = "Agente", ProveedorId = acreedor2, ComisionPorcentaje = 10m });
        await FacturaAsync(c2, cliente2, "2026-06-10", 1000m);
        var liquidacion = await LiquidarAsync(c2, new { ComercialId = agente2, Desde = Q2Desde, Hasta = Q2Hasta, RegistrarFacturaAgente = true });

        var anular = await c2.PostAsJsonAsync($"/comisiones/liquidaciones/{liquidacion.Id}/anular", new { Motivo = "Periodo equivocado" });
        anular.StatusCode.Should().Be(HttpStatusCode.OK, await anular.Content.ReadAsStringAsync());
        var anulada = (await anular.Content.ReadFromJsonAsync<LiquidacionResp>())!;
        anulada.Estado.Should().Be("Anulada");
        anulada.MotivoAnulacion.Should().Be("Periodo equivocado");
        anulada.FacturaAgente!.Estado.Should().Be("Anulado");
        (await c2.GetFromJsonAsync<GastoResp>($"/gastos/{liquidacion.GastoId}"))!.Estado.Should().Be("Anulado");
        (await PendienteAsync(c2, agente2, Q2Desde, Q2Hasta)).Importe.Should().Be(100m);

        var otraVez = await c2.PostAsJsonAsync($"/comisiones/liquidaciones/{liquidacion.Id}/anular", new { Motivo = "Otra vez" });
        otraVez.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await CodigoAsync(otraVez)).Should().Be("liquidacion_comisiones.anulada");

        var nueva = await LiquidarAsync(c2, new { ComercialId = agente2, Desde = Q2Desde, Hasta = Q2Hasta });
        nueva.Numero.Should().EndWith("00002");
        nueva.Importe.Should().Be(100m);
    }
}
