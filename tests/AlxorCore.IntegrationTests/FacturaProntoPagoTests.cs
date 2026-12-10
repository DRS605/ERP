using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Pruebas de integración del <b>descuento por pronto pago</b> de la factura.</summary>
public sealed class FacturaProntoPagoTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public FacturaProntoPagoTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);

    private sealed record FacturaResp(Guid Id, decimal BaseImponible, decimal CuotaIva, decimal Total, decimal DescuentoProntoPago);

    private static object LineaCien => new { Cantidad = 1m, Descripcion = "Servicio", PrecioUnitario = 100m, CodigoIva = "IVA21" };

    [Fact]
    public async Task Aplica_el_descuento_por_pronto_pago_a_base_iva_y_total()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = (await (await cli.PostAsJsonAsync("/clientes", new { Nombre = "Cliente pp", NifFiscal = "B12345674" })).Content.ReadFromJsonAsync<IdResp>())!.Id;

        var creada = (await (await cli.PostAsJsonAsync("/facturas", new
        {
            ClienteId = clienteId,
            DescuentoProntoPago = 10m,
            Lineas = new[] { LineaCien },
        })).Content.ReadFromJsonAsync<FacturaResp>())!;

        // 100 − 10% = 90 de base; IVA 21% = 18,90; total 108,90.
        creada.BaseImponible.Should().Be(90m);
        creada.CuotaIva.Should().Be(18.90m);
        creada.Total.Should().Be(108.90m);
        creada.DescuentoProntoPago.Should().Be(10m);
    }

    [Fact]
    public async Task Sin_descuento_por_pronto_pago_no_altera_los_importes()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = (await (await cli.PostAsJsonAsync("/clientes", new { Nombre = "Cliente sin pp", NifFiscal = "B12345675" })).Content.ReadFromJsonAsync<IdResp>())!.Id;

        var creada = (await (await cli.PostAsJsonAsync("/facturas", new { ClienteId = clienteId, Lineas = new[] { LineaCien } })).Content.ReadFromJsonAsync<FacturaResp>())!;

        creada.BaseImponible.Should().Be(100m);
        creada.Total.Should().Be(121m);
        creada.DescuentoProntoPago.Should().Be(0m);
    }
}
