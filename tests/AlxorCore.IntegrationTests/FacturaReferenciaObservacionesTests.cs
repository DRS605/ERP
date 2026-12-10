using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Pruebas de integración de los campos <b>referencia</b> y <b>observaciones</b> de la factura.</summary>
public sealed class FacturaReferenciaObservacionesTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public FacturaReferenciaObservacionesTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);

    private sealed record FacturaResp(Guid Id, string? Referencia, string? Observaciones);

    [Fact]
    public async Task Guarda_referencia_y_observaciones_en_la_factura()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = (await (await cli.PostAsJsonAsync("/clientes", new { Nombre = "Cliente ref", NifFiscal = "B12345674" })).Content.ReadFromJsonAsync<IdResp>())!.Id;

        var emitir = await cli.PostAsJsonAsync("/facturas", new
        {
            ClienteId = clienteId,
            Referencia = "PED-2026-0042",
            Observaciones = "Entregar en horario de mañana. Gracias por su confianza.",
            Lineas = new[] { new { Cantidad = 1m, Descripcion = "Servicio", PrecioUnitario = 100m, CodigoIva = "IVA21" } },
        });
        var creada = (await emitir.Content.ReadFromJsonAsync<FacturaResp>())!;
        creada.Referencia.Should().Be("PED-2026-0042");
        creada.Observaciones.Should().StartWith("Entregar en horario");

        var leida = await cli.GetFromJsonAsync<FacturaResp>($"/facturas/{creada.Id}");
        leida!.Referencia.Should().Be("PED-2026-0042");
        leida.Observaciones.Should().Contain("confianza");
    }

    [Fact]
    public async Task Sin_referencia_ni_observaciones_quedan_nulas()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = (await (await cli.PostAsJsonAsync("/clientes", new { Nombre = "Cliente sin ref", NifFiscal = "B12345675" })).Content.ReadFromJsonAsync<IdResp>())!.Id;

        var creada = (await (await cli.PostAsJsonAsync("/facturas", new { ClienteId = clienteId, Lineas = new[] { new { Cantidad = 1m, Descripcion = "X", PrecioUnitario = 50m, CodigoIva = "IVA21" } } })).Content.ReadFromJsonAsync<FacturaResp>())!;

        creada.Referencia.Should().BeNull();
        creada.Observaciones.Should().BeNull();
    }
}
