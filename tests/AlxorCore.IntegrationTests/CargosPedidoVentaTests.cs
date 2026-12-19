using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Cargos/abonos de documento en el pedido de venta (Inc DOC1): se guardan en el pedido, ajustan su total
/// y, al facturar, se heredan a la factura como líneas con su IVA (entran en base, IVA y total).
/// </summary>
public sealed class CargosPedidoVentaTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;
    public CargosPedidoVentaTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record CargoResp(string Concepto, decimal Valor, bool Porcentaje, bool EsAbono);
    private sealed record PedidoResp(Guid Id, decimal Total, decimal TotalCargos, List<CargoResp> Cargos);
    private sealed record LineaFacturaResp(string Descripcion, decimal Base);
    private sealed record FacturaResp(Guid Id, decimal BaseImponible, decimal CuotaIva, decimal Total, List<LineaFacturaResp> Lineas);

    private static async Task<Guid> CrearClienteAsync(HttpClient c) =>
        (await (await c.PostAsJsonAsync("/clientes", new { Nombre = "Cliente Cargos SL", NifFiscal = "B12345674" })).Content.ReadFromJsonAsync<IdResp>())!.Id;

    [Fact]
    public async Task El_pedido_guarda_el_cargo_y_la_factura_lo_hereda()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = await CrearClienteAsync(c);

        var pedido = (await (await c.PostAsJsonAsync("/pedidos-venta", new
        {
            ClienteId = clienteId,
            Lineas = new[] { new { Descripcion = "Servicio", Cantidad = 10m, PrecioUnitario = 100m, CodigoIva = "IVA21" } },
            Cargos = new[] { new { Concepto = "Portes", Valor = 50m, CodigoIva = "IVA21", Porcentaje = false, EsAbono = false } },
        })).Content.ReadFromJsonAsync<PedidoResp>())!;

        // El pedido guarda el cargo y su total lo refleja (1000 + 50).
        pedido.Cargos.Should().ContainSingle(x => x.Concepto == "Portes" && x.Valor == 50m);
        pedido.TotalCargos.Should().Be(50m);
        pedido.Total.Should().Be(1050m);

        (await c.PostAsync($"/pedidos-venta/{pedido.Id}/confirmar", null)).StatusCode.Should().Be(HttpStatusCode.OK);

        // La factura hereda el cargo como una línea con su IVA: base 1000 + 50, IVA 21%.
        var factura = (await (await c.PostAsJsonAsync($"/pedidos-venta/{pedido.Id}/facturar", new { })).Content.ReadFromJsonAsync<FacturaResp>())!;
        factura.Lineas.Should().Contain(l => l.Descripcion == "Portes" && l.Base == 50m);
        factura.BaseImponible.Should().Be(1050m);
        factura.CuotaIva.Should().Be(220.50m);
        factura.Total.Should().Be(1270.50m);
    }

    [Fact]
    public async Task Un_abono_porcentual_descuenta_en_el_pedido_y_en_la_factura()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = await CrearClienteAsync(c);

        var pedido = (await (await c.PostAsJsonAsync("/pedidos-venta", new
        {
            ClienteId = clienteId,
            Lineas = new[] { new { Descripcion = "Servicio", Cantidad = 10m, PrecioUnitario = 100m, CodigoIva = "IVA21" } },
            Cargos = new[] { new { Concepto = "Descuento campaña", Valor = 10m, CodigoIva = "IVA21", Porcentaje = true, EsAbono = true } },
        })).Content.ReadFromJsonAsync<PedidoResp>())!;

        pedido.TotalCargos.Should().Be(-100m); // -10% de 1000
        pedido.Total.Should().Be(900m);

        (await c.PostAsync($"/pedidos-venta/{pedido.Id}/confirmar", null)).StatusCode.Should().Be(HttpStatusCode.OK);

        var factura = (await (await c.PostAsJsonAsync($"/pedidos-venta/{pedido.Id}/facturar", new { })).Content.ReadFromJsonAsync<FacturaResp>())!;
        factura.BaseImponible.Should().Be(900m);
        factura.Lineas.Should().Contain(l => l.Descripcion.Contains("Descuento") && l.Base == -100m);
    }

    [Fact]
    public async Task Un_cargo_porcentual_mayor_que_cien_rechaza_el_pedido()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = await CrearClienteAsync(c);

        var r = await c.PostAsJsonAsync("/pedidos-venta", new
        {
            ClienteId = clienteId,
            Lineas = new[] { new { Descripcion = "Servicio", Cantidad = 1m, PrecioUnitario = 100m, CodigoIva = "IVA21" } },
            Cargos = new[] { new { Concepto = "Recargo", Valor = 150m, CodigoIva = "IVA21", Porcentaje = true, EsAbono = false } },
        });
        r.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
}
