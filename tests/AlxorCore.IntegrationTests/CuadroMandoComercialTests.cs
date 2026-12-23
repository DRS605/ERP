using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Cuadro de mando comercial: embudo presupuesto→pedido→albarán→factura y KPIs.</summary>
public sealed class CuadroMandoComercialTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public CuadroMandoComercialTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record LineaPedidoResp(Guid Id, decimal Cantidad);
    private sealed record PedidoResp(Guid Id, List<LineaPedidoResp> Lineas);
    private sealed record EtapaResp(string Etapa, int Numero, decimal Importe, decimal? ConversionPorcentaje);
    private sealed record VentaClienteResp(string Cliente, int NumFacturas, decimal Base);
    private sealed record CuadroResp(decimal Facturado, decimal MargenBruto, decimal MargenPorcentaje, int NumFacturas,
        decimal TicketMedio, int NumClientes, List<EtapaResp> Embudo, List<VentaClienteResp> TopClientes, List<object> TopArticulos);

    [Fact]
    public async Task El_cuadro_de_mando_recorre_el_embudo_y_calcula_los_kpis()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cli = (await (await cliente.PostAsJsonAsync("/clientes", new { Nombre = "Comercial Sur SL", NifFiscal = "B12345674" })).Content.ReadFromJsonAsync<IdResp>())!;
        var prod = (await (await cliente.PostAsJsonAsync("/productos", new { Nombre = "Caja", PrecioUnitario = 100m, PrecioCompra = 60m, CodigoIva = "IVA21" })).Content.ReadFromJsonAsync<IdResp>())!;

        // Presupuesto → pedido → albarán → factura.
        var presu = (await (await cliente.PostAsJsonAsync("/presupuestos", new
        {
            ClienteId = cli.Id,
            Validez = Ayudas.Hoy.AddDays(15).ToString("yyyy-MM-dd"),
            Lineas = new[] { new { ProductoId = prod.Id, Descripcion = "Caja", Cantidad = 10m, PrecioUnitario = 100m, CodigoIva = "IVA21", PorcentajeDescuento = 0m } },
        })).Content.ReadFromJsonAsync<IdResp>())!;

        var pedido = (await (await cliente.PostAsJsonAsync("/pedidos-venta/desde-presupuesto", new { PresupuestoId = presu.Id })).Content.ReadFromJsonAsync<PedidoResp>())!;
        await cliente.PostAsync($"/pedidos-venta/{pedido.Id}/confirmar", null);
        await cliente.PostAsJsonAsync($"/pedidos-venta/{pedido.Id}/entregar", new
        {
            Lineas = new[] { new { LineaPedidoId = pedido.Lineas.Single().Id, Cantidad = 10m } },
        });
        (await cliente.PostAsJsonAsync($"/pedidos-venta/{pedido.Id}/facturar", new { })).EnsureSuccessStatusCode();

        var cm = await cliente.GetFromJsonAsync<CuadroResp>($"/informes/cuadro-mando-comercial?desde={Ayudas.Hoy:yyyy}-01-01&hasta={Ayudas.Hoy:yyyy}-12-31");

        var etapas = cm!.Embudo.ToDictionary(e => e.Etapa, e => e);
        etapas["Presupuestos"].Numero.Should().BeGreaterThanOrEqualTo(1);
        etapas["Pedidos"].Numero.Should().BeGreaterThanOrEqualTo(1);
        etapas["Albaranes"].Numero.Should().BeGreaterThanOrEqualTo(1);
        etapas["Facturas"].Numero.Should().BeGreaterThanOrEqualTo(1);

        // La etapa de pedidos lleva su importe base (10 × 100 = 1000) y conversión respecto a presupuestos.
        etapas["Pedidos"].Importe.Should().BeGreaterThanOrEqualTo(1000m);
        etapas["Pedidos"].ConversionPorcentaje.Should().NotBeNull();

        // KPIs: facturado (base) ≥ 1000, margen bruto = 1000 − 600 = 400, ticket medio > 0.
        cm.Facturado.Should().BeGreaterThanOrEqualTo(1000m);
        cm.MargenBruto.Should().BeGreaterThanOrEqualTo(400m);
        cm.NumFacturas.Should().BeGreaterThanOrEqualTo(1);
        cm.TicketMedio.Should().BeGreaterThan(0m);
        cm.TopClientes.Should().Contain(c => c.Cliente == "Comercial Sur SL");
    }
}
