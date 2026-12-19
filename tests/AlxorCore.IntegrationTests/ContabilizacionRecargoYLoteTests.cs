using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// B0-3: el recargo de equivalencia de una factura de venta va a su cuenta (4771) y el asiento cuadra;
/// el lote de contabilización es tolerante (un documento que falla no frena a los demás y deja su motivo).
/// </summary>
public sealed class ContabilizacionRecargoYLoteTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public ContabilizacionRecargoYLoteTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record ApunteResp(string CuentaCodigo, decimal Debe, decimal Haber);
    private sealed record AsientoResp(Guid Id, string Concepto, string Origen, decimal Total, List<ApunteResp> Apuntes);
    private sealed record PendienteResp(Guid Id, string Sentido, string Referencia, decimal Total, decimal CuotaRecargo, string Estado, string? UltimoError);
    private sealed record ErrorResp(Guid Id, string Referencia, string Codigo, string Mensaje);
    private sealed record LoteResp(int Contabilizados, List<ErrorResp> Errores);
    private sealed record FacturaResp(Guid Id, string NumeroCompleto, decimal Total, decimal RecargoTotal);

    private static async Task ModoCompletoAsync(HttpClient c, bool automatica = false)
    {
        (await c.PutAsJsonAsync("/contabilidad/modo", new { Modo = "Completo" })).StatusCode.Should().Be(HttpStatusCode.OK);
        if (automatica)
        {
            (await c.PutAsJsonAsync("/contabilidad/contabilizacion-automatica", new { Automatica = true })).IsSuccessStatusCode.Should().BeTrue();
        }
    }

    private static async Task<Guid> ClienteAsync(HttpClient c) =>
        (await (await c.PostAsJsonAsync("/clientes", new { Nombre = "Minorista RE SL", NifFiscal = "B12345674" })).Content.ReadFromJsonAsync<IdResp>())!.Id;

    private static async Task<FacturaResp> FacturaAsync(HttpClient c, Guid clienteId, string fecha, decimal precio, bool recargo)
    {
        var resp = await c.PostAsJsonAsync("/facturas", new
        {
            ClienteId = clienteId,
            FechaEmision = fecha,
            RecargoEquivalencia = recargo,
            Lineas = new[] { new { Cantidad = 1m, Descripcion = "Género", PrecioUnitario = precio, CodigoIva = "IVA21" } },
        });
        resp.StatusCode.Should().Be(HttpStatusCode.Created, await resp.Content.ReadAsStringAsync());
        return (await resp.Content.ReadFromJsonAsync<FacturaResp>())!;
    }

    private static async Task<List<PendienteResp>> PendientesAsync(HttpClient c) =>
        (await c.GetFromJsonAsync<List<PendienteResp>>("/contabilidad/pendientes"))!;

    private static async Task<List<AsientoResp>> DiarioAsync(HttpClient c) =>
        (await c.GetFromJsonAsync<List<AsientoResp>>("/contabilidad/diario?ejercicio=2026"))!;

    [Fact]
    public async Task La_factura_con_recargo_se_contabiliza_con_el_recargo_en_su_cuenta_y_cuadra()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await ModoCompletoAsync(cliente);
        var clienteId = await ClienteAsync(cliente);
        var factura = await FacturaAsync(cliente, clienteId, "2026-08-10", 1000m, recargo: true);
        factura.RecargoTotal.Should().Be(52m);
        factura.Total.Should().Be(1262m);

        var venta = (await PendientesAsync(cliente)).Single(p => p.Sentido == "Venta");
        venta.CuotaRecargo.Should().Be(52m);

        var lote = await (await cliente.PostAsJsonAsync("/contabilidad/pendientes/contabilizar", new { Ids = new[] { venta.Id } }))
            .Content.ReadFromJsonAsync<LoteResp>();
        lote!.Contabilizados.Should().Be(1);
        lote.Errores.Should().BeEmpty();

        var asiento = (await DiarioAsync(cliente)).Single(a => a.Origen == "Venta");
        asiento.Apuntes.Sum(x => x.Debe).Should().Be(asiento.Apuntes.Sum(x => x.Haber));
        asiento.Apuntes.Should().Contain(x => x.CuentaCodigo == "430" && x.Debe == 1262m);
        asiento.Apuntes.Should().Contain(x => x.CuentaCodigo == "705" && x.Haber == 1000m);
        asiento.Apuntes.Should().Contain(x => x.CuentaCodigo == "477" && x.Haber == 210m);
        asiento.Apuntes.Should().Contain(x => x.CuentaCodigo == "4771" && x.Haber == 52m);
    }

    [Fact]
    public async Task Con_contabilizacion_automatica_la_factura_con_recargo_se_asienta_al_emitir()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await ModoCompletoAsync(cliente, automatica: true);
        var clienteId = await ClienteAsync(cliente);

        await FacturaAsync(cliente, clienteId, "2026-08-10", 500m, recargo: true);

        (await PendientesAsync(cliente)).Should().BeEmpty();
        var asiento = (await DiarioAsync(cliente)).Single(a => a.Origen == "Venta");
        asiento.Apuntes.Should().Contain(x => x.CuentaCodigo == "4771" && x.Haber == 26m);
        asiento.Apuntes.Sum(x => x.Debe).Should().Be(asiento.Apuntes.Sum(x => x.Haber));
    }

    [Fact]
    public async Task La_cuenta_del_recargo_esta_en_el_plan()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await ModoCompletoAsync(cliente);

        var plan = await cliente.GetStringAsync("/contabilidad/cuentas");

        plan.Should().Contain("4771");
    }

    [Fact]
    public async Task Un_documento_que_falla_no_frena_el_lote_y_queda_pendiente_con_su_motivo()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await ModoCompletoAsync(cliente);
        var clienteId = await ClienteAsync(cliente);
        var junio = await FacturaAsync(cliente, clienteId, "2026-06-15", 100m, recargo: false);
        var agosto = await FacturaAsync(cliente, clienteId, "2026-08-15", 200m, recargo: false);

        // Se cierra junio: la factura de junio ya no se puede asentar en su fecha.
        (await cliente.PutAsJsonAsync("/contabilidad/bloqueo", new { Fecha = "2026-06-30" })).IsSuccessStatusCode.Should().BeTrue();

        var ids = (await PendientesAsync(cliente)).Where(p => p.Sentido == "Venta").Select(p => p.Id).ToArray();
        ids.Should().HaveCount(2);
        var resp = await cliente.PostAsJsonAsync("/contabilidad/pendientes/contabilizar", new { Ids = ids });
        resp.StatusCode.Should().Be(HttpStatusCode.OK);
        var lote = (await resp.Content.ReadFromJsonAsync<LoteResp>())!;

        lote.Contabilizados.Should().Be(1);
        var error = lote.Errores.Should().ContainSingle().Subject;
        error.Referencia.Should().Be(junio.NumeroCompleto);
        error.Mensaje.Should().NotBeNullOrWhiteSpace();

        // El de agosto está en el diario; el de junio sigue pendiente y dice por qué.
        (await DiarioAsync(cliente)).Should().ContainSingle(a => a.Origen == "Venta" && a.Concepto.StartsWith(agosto.NumeroCompleto));
        var pendiente = (await PendientesAsync(cliente)).Single();
        pendiente.Referencia.Should().Be(junio.NumeroCompleto);
        pendiente.UltimoError.Should().Be(error.Mensaje);

        // Reabierto el periodo, se contabiliza y el motivo desaparece.
        await cliente.PutAsJsonAsync("/contabilidad/bloqueo", new { Fecha = (string?)null });
        var segundo = await (await cliente.PostAsJsonAsync("/contabilidad/pendientes/contabilizar", new { Ids = new[] { pendiente.Id } }))
            .Content.ReadFromJsonAsync<LoteResp>();
        segundo!.Contabilizados.Should().Be(1);
        segundo.Errores.Should().BeEmpty();
        (await PendientesAsync(cliente)).Should().BeEmpty();
    }

    [Fact]
    public async Task La_contabilizacion_automatica_que_falla_deja_el_motivo_en_el_pendiente()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await ModoCompletoAsync(cliente, automatica: true);
        (await cliente.PutAsJsonAsync("/contabilidad/bloqueo", new { Fecha = "2026-06-30" })).IsSuccessStatusCode.Should().BeTrue();
        var clienteId = await ClienteAsync(cliente);

        var factura = await FacturaAsync(cliente, clienteId, "2026-06-15", 100m, recargo: false);

        var pendiente = (await PendientesAsync(cliente)).Single();
        pendiente.Referencia.Should().Be(factura.NumeroCompleto);
        pendiente.UltimoError.Should().NotBeNullOrWhiteSpace();
    }
}
