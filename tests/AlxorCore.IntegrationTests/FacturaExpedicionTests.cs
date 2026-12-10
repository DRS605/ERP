using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Pruebas de integración de la condición de entrega: <b>Incoterm</b>, <b>transportista</b> y <b>portes</b>.</summary>
public sealed class FacturaExpedicionTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public FacturaExpedicionTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);

    private sealed record FacturaResp(Guid Id, string? Incoterm, Guid? TransportistaId, string? TransportistaNombre, string? Portes);

    private static object LineaBasica => new { Cantidad = 1m, Descripcion = "Servicio", PrecioUnitario = 100m, CodigoIva = "IVA21" };

    [Fact]
    public async Task Guarda_incoterm_transportista_y_portes()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var transId = (await (await cli.PostAsJsonAsync("/transportistas", new { Nombre = "Transportes del Turia" })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        var clienteId = (await (await cli.PostAsJsonAsync("/clientes", new { Nombre = "Cliente exp", NifFiscal = "B12345674" })).Content.ReadFromJsonAsync<IdResp>())!.Id;

        var creada = (await (await cli.PostAsJsonAsync("/facturas", new
        {
            ClienteId = clienteId,
            Incoterm = "cif",
            TransportistaId = transId,
            Portes = "Pagados",
            Lineas = new[] { LineaBasica },
        })).Content.ReadFromJsonAsync<FacturaResp>())!;

        creada.Incoterm.Should().Be("CIF");
        creada.TransportistaId.Should().Be(transId);
        creada.TransportistaNombre.Should().Be("Transportes del Turia");
        creada.Portes.Should().Be("Pagados");
    }

    [Fact]
    public async Task Hereda_el_transportista_habitual_del_cliente()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var transId = (await (await cli.PostAsJsonAsync("/transportistas", new { Nombre = "Logística Mediterránea" })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        var clienteId = (await (await cli.PostAsJsonAsync("/clientes", new { Nombre = "Cliente con transp", NifFiscal = "B12345675", TransportistaHabitualId = transId })).Content.ReadFromJsonAsync<IdResp>())!.Id;

        var creada = (await (await cli.PostAsJsonAsync("/facturas", new { ClienteId = clienteId, Lineas = new[] { LineaBasica } })).Content.ReadFromJsonAsync<FacturaResp>())!;

        creada.TransportistaId.Should().Be(transId);
        creada.TransportistaNombre.Should().Be("Logística Mediterránea");
    }

    [Fact]
    public async Task Incoterm_invalido_se_ignora_y_portes_por_defecto_no_aplica()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = (await (await cli.PostAsJsonAsync("/clientes", new { Nombre = "Cliente inco malo", NifFiscal = "B12345676" })).Content.ReadFromJsonAsync<IdResp>())!.Id;

        var creada = (await (await cli.PostAsJsonAsync("/facturas", new { ClienteId = clienteId, Incoterm = "ZZZ", Lineas = new[] { LineaBasica } })).Content.ReadFromJsonAsync<FacturaResp>())!;

        creada.Incoterm.Should().BeNull();
        creada.TransportistaId.Should().BeNull();
        creada.Portes.Should().Be("NoAplica");
    }
}
