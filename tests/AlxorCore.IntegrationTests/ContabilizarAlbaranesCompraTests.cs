using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Contabilización opcional del albarán de COMPRA (modelo 4009, devengo anticipado): al recibir
/// mercancía se reconoce el gasto contra «proveedores, facturas pendientes de recibir» (4009) sin IVA,
/// y la factura de compra regulariza (Debe 4009 + 472 IVA / Haber 400), sin duplicar el gasto.
/// </summary>
public sealed class ContabilizarAlbaranesCompraTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;
    public ContabilizarAlbaranesCompraTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record LineaPedidoResp(Guid Id, decimal Cantidad);
    private sealed record PedidoResp(Guid Id, string Estado, List<LineaPedidoResp> Lineas);
    private sealed record ApunteResp(string CuentaCodigo, decimal Debe, decimal Haber);
    private sealed record AsientoResp(Guid Id, int Ejercicio, int Numero, string Concepto, string Origen, decimal Total, List<ApunteResp> Apuntes);

    private static async Task<PedidoResp> PedidoCompraConfirmadoAsync(HttpClient c)
    {
        var prov = (await (await c.PostAsJsonAsync("/proveedores", new { Nombre = "Suministros Albarán SL" })).Content.ReadFromJsonAsync<IdResp>())!;
        var prod = (await (await c.PostAsJsonAsync("/productos", new { Nombre = "Material", PrecioUnitario = 100m, PrecioCompra = 100m, CodigoIva = "IVA21" })).Content.ReadFromJsonAsync<IdResp>())!;
        var pedido = (await (await c.PostAsJsonAsync("/compras/pedidos", new
        {
            ProveedorId = prov.Id,
            Lineas = new[] { new { ProductoId = prod.Id, Descripcion = "Material", Cantidad = 10m, PrecioUnitario = 100m } },
        })).Content.ReadFromJsonAsync<PedidoResp>())!;
        (await c.PostAsync($"/compras/pedidos/{pedido.Id}/confirmar", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        return pedido;
    }

    private static async Task<List<AsientoResp>> DiarioAsync(HttpClient c, int ejercicio) =>
        (await c.GetFromJsonAsync<List<AsientoResp>>($"/contabilidad/diario?ejercicio={ejercicio}"))!;

    [Fact]
    public async Task Con_el_ajuste_activo_el_albaran_de_compra_reconoce_4009_y_la_factura_lo_regulariza()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await c.PutAsJsonAsync("/contabilidad/modo", new { Modo = "Completo" })).StatusCode.Should().Be(HttpStatusCode.OK);
        await c.PutAsJsonAsync("/contabilidad/contabilizacion-automatica", new { Automatica = true });
        (await c.PutAsJsonAsync("/contabilidad/contabilizar-albaranes", new { Contabilizar = true })).StatusCode.Should().Be(HttpStatusCode.OK);

        var pedido = await PedidoCompraConfirmadoAsync(c);
        var ejercicio = DateOnly.FromDateTime(DateTime.UtcNow).Year;

        // Recepción total → albarán de compra contabilizado: Debe 629 / Haber 4009 por la base (sin IVA).
        (await c.PostAsJsonAsync($"/compras/pedidos/{pedido.Id}/recibir", new
        {
            Lineas = new[] { new { LineaPedidoId = pedido.Lineas.Single().Id, Cantidad = 10m } },
        })).StatusCode.Should().Be(HttpStatusCode.Created);

        var trasAlbaran = await DiarioAsync(c, ejercicio);
        var asientoAlbaran = trasAlbaran.Single();
        asientoAlbaran.Apuntes.Sum(x => x.Debe).Should().Be(asientoAlbaran.Apuntes.Sum(x => x.Haber));
        asientoAlbaran.Apuntes.Should().Contain(x => x.CuentaCodigo == "629" && x.Debe == 1000m);
        asientoAlbaran.Apuntes.Should().Contain(x => x.CuentaCodigo == "4009" && x.Haber == 1000m);

        // Factura de compra → regulariza: Debe 4009 (base) + 472 (IVA) / Haber 400 (total). No repite 629.
        (await c.PostAsJsonAsync($"/compras/pedidos/{pedido.Id}/facturar", new { CodigoIva = "IVA21", PorcentajeIrpf = 0m })).StatusCode.Should().Be(HttpStatusCode.OK);

        var diario = await DiarioAsync(c, ejercicio);
        diario.Should().HaveCount(2);
        var asientoFactura = diario.Single(a => a.Id != asientoAlbaran.Id);
        asientoFactura.Apuntes.Sum(x => x.Debe).Should().Be(asientoFactura.Apuntes.Sum(x => x.Haber));
        asientoFactura.Apuntes.Should().Contain(x => x.CuentaCodigo == "4009" && x.Debe == 1000m);
        asientoFactura.Apuntes.Should().Contain(x => x.CuentaCodigo == "472" && x.Debe == 210m);
        asientoFactura.Apuntes.Should().Contain(x => x.CuentaCodigo == "400" && x.Haber == 1210m);
        asientoFactura.Apuntes.Should().NotContain(x => x.CuentaCodigo == "629");

        // El gasto (629) se reconoce UNA sola vez (en el albarán); 4009 queda saldado.
        diario.SelectMany(a => a.Apuntes).Where(x => x.CuentaCodigo == "629").Sum(x => x.Debe).Should().Be(1000m);
        var c4009 = diario.SelectMany(a => a.Apuntes).Where(x => x.CuentaCodigo == "4009").ToList();
        c4009.Sum(x => x.Debe).Should().Be(c4009.Sum(x => x.Haber));
    }

    [Fact]
    public async Task Sin_el_ajuste_el_albaran_de_compra_no_contabiliza_y_la_factura_lleva_el_gasto_a_629()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await c.PutAsJsonAsync("/contabilidad/modo", new { Modo = "Completo" })).StatusCode.Should().Be(HttpStatusCode.OK);
        await c.PutAsJsonAsync("/contabilidad/contabilizacion-automatica", new { Automatica = true });
        // contabilizar-albaranes se deja en false.

        var pedido = await PedidoCompraConfirmadoAsync(c);
        var ejercicio = DateOnly.FromDateTime(DateTime.UtcNow).Year;

        (await c.PostAsJsonAsync($"/compras/pedidos/{pedido.Id}/recibir", new
        {
            Lineas = new[] { new { LineaPedidoId = pedido.Lineas.Single().Id, Cantidad = 10m } },
        })).StatusCode.Should().Be(HttpStatusCode.Created);

        // El albarán de compra NO genera asiento.
        (await DiarioAsync(c, ejercicio)).Should().BeEmpty();

        // La factura contabiliza el gasto clásico 629/472/400, sin usar 4009.
        (await c.PostAsJsonAsync($"/compras/pedidos/{pedido.Id}/facturar", new { CodigoIva = "IVA21", PorcentajeIrpf = 0m })).StatusCode.Should().Be(HttpStatusCode.OK);
        var asiento = (await DiarioAsync(c, ejercicio)).Single();
        asiento.Apuntes.Should().Contain(x => x.CuentaCodigo == "629" && x.Debe == 1000m);
        asiento.Apuntes.Should().Contain(x => x.CuentaCodigo == "472" && x.Debe == 210m);
        asiento.Apuntes.Should().Contain(x => x.CuentaCodigo == "400" && x.Haber == 1210m);
        asiento.Apuntes.Should().NotContain(x => x.CuentaCodigo == "4009");
    }
}
