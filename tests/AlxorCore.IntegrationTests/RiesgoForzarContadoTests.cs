using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Pruebas de la acción de riesgo <b>forzar cobro al contado</b> al superar el límite.</summary>
public sealed class RiesgoForzarContadoTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public RiesgoForzarContadoTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);

    private sealed record FacturaResp(Guid Id, DateOnly FechaEmision, DateOnly FechaVencimiento, decimal Total, string? AvisoRiesgo);

    private static async Task<Guid> ClienteConLimiteAsync(HttpClient c, decimal limite, string nif) =>
        (await (await c.PostAsJsonAsync("/clientes", new { Nombre = "Cliente FC", NifFiscal = nif, LimiteRiesgo = limite })).Content.ReadFromJsonAsync<IdResp>())!.Id;

    private static object FacturaDe(Guid clienteId, decimal precio) => new
    {
        ClienteId = clienteId,
        FechaEmision = "2025-03-10",
        DiasVencimiento = 30,
        Lineas = new[] { new { Cantidad = 1m, Descripcion = "Servicio", PrecioUnitario = precio, CodigoIva = "IVA0" } },
    };

    [Fact]
    public async Task Al_superar_el_limite_emite_pero_fuerza_el_vencimiento_a_la_fecha_de_emision()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await cli.PutAsJsonAsync("/empresas/actual/control-riesgo", new { ControlRiesgo = "ForzarContado" })).StatusCode.Should().Be(HttpStatusCode.OK);
        var clienteId = await ClienteConLimiteAsync(cli, 100m, "B12345674");

        // 150 > 100 → supera; se emite (no bloquea) pero al contado.
        var resp = await cli.PostAsJsonAsync("/facturas", FacturaDe(clienteId, 150m));
        resp.StatusCode.Should().Be(HttpStatusCode.Created);
        var f = (await resp.Content.ReadFromJsonAsync<FacturaResp>())!;
        f.AvisoRiesgo.Should().NotBeNullOrEmpty();
        f.FechaVencimiento.Should().Be(f.FechaEmision); // contado
    }

    [Fact]
    public async Task Dentro_del_limite_respeta_el_aplazamiento()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await cli.PutAsJsonAsync("/empresas/actual/control-riesgo", new { ControlRiesgo = "ForzarContado" });
        var clienteId = await ClienteConLimiteAsync(cli, 1000m, "B12345675");

        var resp = await cli.PostAsJsonAsync("/facturas", FacturaDe(clienteId, 150m));
        resp.StatusCode.Should().Be(HttpStatusCode.Created);
        var f = (await resp.Content.ReadFromJsonAsync<FacturaResp>())!;
        f.AvisoRiesgo.Should().BeNull();
        f.FechaVencimiento.Should().BeAfter(f.FechaEmision); // aplazado 30 días
    }
}
