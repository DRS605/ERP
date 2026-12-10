using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Pruebas de integración del <b>comercial/agente</b> atribuido a la factura.</summary>
public sealed class FacturaComercialTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public FacturaComercialTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);

    private sealed record FacturaResp(Guid Id, Guid? ComercialId, string? ComercialNombre);

    private static object LineaBasica => new { Cantidad = 1m, Descripcion = "Servicio", PrecioUnitario = 100m, CodigoIva = "IVA21" };

    [Fact]
    public async Task Toma_el_comercial_indicado_en_el_comando_y_congela_su_nombre()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var comercialId = (await (await cli.PostAsJsonAsync("/comerciales", new { Nombre = "Lucía Vendedora", Email = (string?)null, ComisionPorcentaje = 3m })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        var clienteId = (await (await cli.PostAsJsonAsync("/clientes", new { Nombre = "Cliente com", NifFiscal = "B12345674" })).Content.ReadFromJsonAsync<IdResp>())!.Id;

        var creada = (await (await cli.PostAsJsonAsync("/facturas", new
        {
            ClienteId = clienteId,
            ComercialId = comercialId,
            Lineas = new[] { LineaBasica },
        })).Content.ReadFromJsonAsync<FacturaResp>())!;

        creada.ComercialId.Should().Be(comercialId);
        creada.ComercialNombre.Should().Be("Lucía Vendedora");

        var leida = await cli.GetFromJsonAsync<FacturaResp>($"/facturas/{creada.Id}");
        leida!.ComercialId.Should().Be(comercialId);
        leida.ComercialNombre.Should().Be("Lucía Vendedora");
    }

    [Fact]
    public async Task Hereda_el_comercial_del_cliente_cuando_el_comando_no_lo_indica()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var comercialId = (await (await cli.PostAsJsonAsync("/comerciales", new { Nombre = "Agente habitual", Email = (string?)null, ComisionPorcentaje = 2m })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        var clienteId = (await (await cli.PostAsJsonAsync("/clientes", new { Nombre = "Cliente con agente", NifFiscal = "B12345675", ComercialId = comercialId })).Content.ReadFromJsonAsync<IdResp>())!.Id;

        var creada = (await (await cli.PostAsJsonAsync("/facturas", new { ClienteId = clienteId, Lineas = new[] { LineaBasica } })).Content.ReadFromJsonAsync<FacturaResp>())!;

        creada.ComercialId.Should().Be(comercialId);
        creada.ComercialNombre.Should().Be("Agente habitual");
    }

    [Fact]
    public async Task Sin_comercial_ni_en_comando_ni_en_cliente_queda_nulo()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = (await (await cli.PostAsJsonAsync("/clientes", new { Nombre = "Cliente sin agente", NifFiscal = "B12345676" })).Content.ReadFromJsonAsync<IdResp>())!.Id;

        var creada = (await (await cli.PostAsJsonAsync("/facturas", new { ClienteId = clienteId, Lineas = new[] { LineaBasica } })).Content.ReadFromJsonAsync<FacturaResp>())!;

        creada.ComercialId.Should().BeNull();
        creada.ComercialNombre.Should().BeNull();
    }
}
