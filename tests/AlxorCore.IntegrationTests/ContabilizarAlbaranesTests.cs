using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Contabilización opcional del albarán de venta (modelo 4309, devengo anticipado): al emitir el
/// albarán se reconoce la venta contra «clientes, facturas pendientes de formalizar» (4309) sin IVA, y
/// la factura posterior regulariza (430 / 4309) y añade el IVA, sin duplicar el ingreso.
/// </summary>
public sealed class ContabilizarAlbaranesTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;
    public ContabilizarAlbaranesTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record LineaPedidoResp(Guid Id, string Descripcion, decimal Cantidad);
    private sealed record PedidoResp(Guid Id, string Estado, decimal Total, List<LineaPedidoResp> Lineas);
    private sealed record ApunteResp(string CuentaCodigo, decimal Debe, decimal Haber);
    private sealed record AsientoResp(Guid Id, int Ejercicio, int Numero, string Concepto, string Origen, decimal Total, List<ApunteResp> Apuntes);

    private static async Task<Guid> CrearClienteAsync(HttpClient c) =>
        (await (await c.PostAsJsonAsync("/clientes", new { Nombre = "Cliente Albarán SL", NifFiscal = "B12345674" })).Content.ReadFromJsonAsync<IdResp>())!.Id;

    private static async Task<PedidoResp> PedidoConfirmadoAsync(HttpClient c)
    {
        var clienteId = await CrearClienteAsync(c);
        var pedido = (await (await c.PostAsJsonAsync("/pedidos-venta", new
        {
            ClienteId = clienteId,
            Lineas = new[] { new { Descripcion = "Servicio", Cantidad = 10m, PrecioUnitario = 100m, CodigoIva = "IVA21", PorcentajeDescuento = 0m } },
        })).Content.ReadFromJsonAsync<PedidoResp>())!;
        (await c.PostAsync($"/pedidos-venta/{pedido.Id}/confirmar", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        return pedido;
    }

    private static async Task<List<AsientoResp>> DiarioAsync(HttpClient c, int ejercicio) =>
        (await c.GetFromJsonAsync<List<AsientoResp>>($"/contabilidad/diario?ejercicio={ejercicio}"))!;

    [Fact]
    public async Task Con_el_ajuste_activo_el_albaran_reconoce_la_venta_en_4309_y_la_factura_la_regulariza()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await c.PutAsJsonAsync("/contabilidad/modo", new { Modo = "Completo" })).StatusCode.Should().Be(HttpStatusCode.OK);
        await c.PutAsJsonAsync("/contabilidad/contabilizacion-automatica", new { Automatica = true });
        (await c.PutAsJsonAsync("/contabilidad/contabilizar-albaranes", new { Contabilizar = true })).StatusCode.Should().Be(HttpStatusCode.OK);

        var pedido = await PedidoConfirmadoAsync(c);
        var ejercicio = DateOnly.FromDateTime(DateTime.UtcNow).Year;

        // Entrega total → albarán contabilizado: Debe 4309 / Haber 705 por la base (sin IVA).
        (await c.PostAsJsonAsync($"/pedidos-venta/{pedido.Id}/entregar", new
        {
            Lineas = new[] { new { LineaPedidoId = pedido.Lineas.Single().Id, Cantidad = 10m } },
        })).StatusCode.Should().Be(HttpStatusCode.OK);

        var trasAlbaran = await DiarioAsync(c, ejercicio);
        var asientoAlbaran = trasAlbaran.Single();
        asientoAlbaran.Apuntes.Sum(x => x.Debe).Should().Be(asientoAlbaran.Apuntes.Sum(x => x.Haber));
        asientoAlbaran.Apuntes.Should().Contain(x => x.CuentaCodigo == "4309" && x.Debe == 1000m);
        asientoAlbaran.Apuntes.Should().Contain(x => x.CuentaCodigo == "705" && x.Haber == 1000m);

        // Factura → regulariza: Debe 430 (total) / Haber 4309 (base) + 477 (IVA). No vuelve a tocar 705.
        (await c.PostAsJsonAsync($"/pedidos-venta/{pedido.Id}/facturar", new { })).StatusCode.Should().Be(HttpStatusCode.Created);

        var diario = await DiarioAsync(c, ejercicio);
        diario.Should().HaveCount(2);
        var asientoFactura = diario.Single(a => a.Id != asientoAlbaran.Id);
        asientoFactura.Apuntes.Sum(x => x.Debe).Should().Be(asientoFactura.Apuntes.Sum(x => x.Haber));
        asientoFactura.Apuntes.Should().Contain(x => x.CuentaCodigo == "430" && x.Debe == 1210m);
        asientoFactura.Apuntes.Should().Contain(x => x.CuentaCodigo == "4309" && x.Haber == 1000m);
        asientoFactura.Apuntes.Should().Contain(x => x.CuentaCodigo == "477" && x.Haber == 210m);
        asientoFactura.Apuntes.Should().NotContain(x => x.CuentaCodigo == "705");

        // El ingreso (705) se reconoce UNA sola vez en todo el diario; 4309 queda saldado (debe = haber).
        diario.SelectMany(a => a.Apuntes).Where(x => x.CuentaCodigo == "705").Sum(x => x.Haber).Should().Be(1000m);
        var cuatro309 = diario.SelectMany(a => a.Apuntes).Where(x => x.CuentaCodigo == "4309").ToList();
        cuatro309.Sum(x => x.Debe).Should().Be(cuatro309.Sum(x => x.Haber));
    }

    [Fact]
    public async Task Sin_el_ajuste_el_albaran_no_contabiliza_y_la_factura_lleva_el_ingreso_a_705()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await c.PutAsJsonAsync("/contabilidad/modo", new { Modo = "Completo" })).StatusCode.Should().Be(HttpStatusCode.OK);
        await c.PutAsJsonAsync("/contabilidad/contabilizacion-automatica", new { Automatica = true });
        // contabilizar-albaranes se deja en false (por defecto).

        var pedido = await PedidoConfirmadoAsync(c);
        var ejercicio = DateOnly.FromDateTime(DateTime.UtcNow).Year;

        (await c.PostAsJsonAsync($"/pedidos-venta/{pedido.Id}/entregar", new
        {
            Lineas = new[] { new { LineaPedidoId = pedido.Lineas.Single().Id, Cantidad = 10m } },
        })).StatusCode.Should().Be(HttpStatusCode.OK);

        // El albarán NO genera asiento.
        (await DiarioAsync(c, ejercicio)).Should().BeEmpty();

        // La factura contabiliza el ingreso clásico 430/705/477, sin usar 4309.
        (await c.PostAsJsonAsync($"/pedidos-venta/{pedido.Id}/facturar", new { })).StatusCode.Should().Be(HttpStatusCode.Created);
        var asiento = (await DiarioAsync(c, ejercicio)).Single();
        asiento.Apuntes.Should().Contain(x => x.CuentaCodigo == "430" && x.Debe == 1210m);
        asiento.Apuntes.Should().Contain(x => x.CuentaCodigo == "705" && x.Haber == 1000m);
        asiento.Apuntes.Should().Contain(x => x.CuentaCodigo == "477" && x.Haber == 210m);
        asiento.Apuntes.Should().NotContain(x => x.CuentaCodigo == "4309");
    }
}
