using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Pruebas de integración del informe de <b>comisiones de comerciales</b>: la comisión se calcula
/// factura → cliente → comercial sobre la base imponible facturada en el periodo.
/// </summary>
public sealed class ComisionesEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public ComisionesEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);

    private sealed record LineaComision(Guid? ComercialId, string Comercial, decimal ComisionPorcentaje, int NumFacturas, decimal BaseFacturada, decimal Comision);

    private sealed record ComisionesResp(decimal BaseTotal, decimal ComisionTotal, List<LineaComision> Comerciales);

    [Fact]
    public async Task Calcula_la_comision_del_comercial_del_cliente()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var comercialId = (await (await cli.PostAsJsonAsync("/comerciales", new { Nombre = "Juan Ruiz", ComisionPorcentaje = 5m })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        var clienteConAgente = (await (await cli.PostAsJsonAsync("/clientes", new { Nombre = "Cliente con agente", NifFiscal = "B12345674", ComercialId = comercialId })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        var clienteSin = (await (await cli.PostAsJsonAsync("/clientes", new { Nombre = "Cliente sin agente", NifFiscal = "B12345675" })).Content.ReadFromJsonAsync<IdResp>())!.Id;

        // Base 1000 al cliente con agente (comisión 5% = 50) y base 400 al cliente sin agente.
        await cli.PostAsJsonAsync("/facturas", new { ClienteId = clienteConAgente, Lineas = new[] { new { Cantidad = 1m, Descripcion = "Servicio", PrecioUnitario = 1000m, CodigoIva = "IVA21" } } });
        await cli.PostAsJsonAsync("/facturas", new { ClienteId = clienteSin, Lineas = new[] { new { Cantidad = 1m, Descripcion = "Otro", PrecioUnitario = 400m, CodigoIva = "IVA21" } } });

        var r = await cli.GetFromJsonAsync<ComisionesResp>("/informes/comisiones");

        var juan = r!.Comerciales.Single(c => c.ComercialId == comercialId);
        juan.BaseFacturada.Should().Be(1000m);
        juan.ComisionPorcentaje.Should().Be(5m);
        juan.Comision.Should().Be(50m);
        juan.NumFacturas.Should().Be(1);

        r.Comerciales.Should().Contain(c => c.ComercialId == null && c.Comercial == "Sin comercial" && c.BaseFacturada == 400m && c.Comision == 0m);
        r.ComisionTotal.Should().Be(50m);
    }
}
