using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Pruebas de integración del <b>almacén de salida</b> y la <b>dirección de envío</b> de la factura.</summary>
public sealed class FacturaAlmacenEnvioTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public FacturaAlmacenEnvioTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);

    private sealed record FacturaResp(Guid Id, Guid? AlmacenId, string? AlmacenNombre, string? DireccionEnvio);

    private static object LineaBasica => new { Cantidad = 1m, Descripcion = "Servicio", PrecioUnitario = 100m, CodigoIva = "IVA21" };

    [Fact]
    public async Task Guarda_almacen_y_direccion_de_envio_en_la_factura()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var almacenId = (await (await cli.PostAsJsonAsync("/inventario/almacenes", new { Codigo = "ALM1", Nombre = "Almacén Central" })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        var clienteId = (await (await cli.PostAsJsonAsync("/clientes", new { Nombre = "Cliente env", NifFiscal = "B12345674" })).Content.ReadFromJsonAsync<IdResp>())!.Id;

        var creada = (await (await cli.PostAsJsonAsync("/facturas", new
        {
            ClienteId = clienteId,
            AlmacenId = almacenId,
            DireccionEnvio = "Pol. Ind. La Vega, nave 7, 46200 Paiporta (Valencia)",
            Lineas = new[] { LineaBasica },
        })).Content.ReadFromJsonAsync<FacturaResp>())!;

        creada.AlmacenId.Should().Be(almacenId);
        creada.AlmacenNombre.Should().Be("Almacén Central");
        creada.DireccionEnvio.Should().Contain("Paiporta");

        var leida = await cli.GetFromJsonAsync<FacturaResp>($"/facturas/{creada.Id}");
        leida!.AlmacenNombre.Should().Be("Almacén Central");
        leida.DireccionEnvio.Should().Contain("nave 7");
    }

    [Fact]
    public async Task Sin_almacen_ni_direccion_quedan_nulos()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = (await (await cli.PostAsJsonAsync("/clientes", new { Nombre = "Cliente sin env", NifFiscal = "B12345675" })).Content.ReadFromJsonAsync<IdResp>())!.Id;

        var creada = (await (await cli.PostAsJsonAsync("/facturas", new { ClienteId = clienteId, Lineas = new[] { LineaBasica } })).Content.ReadFromJsonAsync<FacturaResp>())!;

        creada.AlmacenId.Should().BeNull();
        creada.AlmacenNombre.Should().BeNull();
        creada.DireccionEnvio.Should().BeNull();
    }

    [Fact]
    public async Task Almacen_inexistente_se_ignora_pero_conserva_la_direccion_de_envio()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = (await (await cli.PostAsJsonAsync("/clientes", new { Nombre = "Cliente alm fantasma", NifFiscal = "B12345676" })).Content.ReadFromJsonAsync<IdResp>())!.Id;

        var creada = (await (await cli.PostAsJsonAsync("/facturas", new
        {
            ClienteId = clienteId,
            AlmacenId = Guid.NewGuid(),
            DireccionEnvio = "Calle del Puerto 3",
            Lineas = new[] { LineaBasica },
        })).Content.ReadFromJsonAsync<FacturaResp>())!;

        creada.AlmacenId.Should().BeNull();
        creada.AlmacenNombre.Should().BeNull();
        creada.DireccionEnvio.Should().Be("Calle del Puerto 3");
    }
}
