using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// El <b>código de IVA por defecto</b> (ajuste <c>ventas.iva_defecto</c>) se aplica a las líneas de venta
/// sin IVA ni artículo. Sin configurar, se usa IVA21; configurado por empresa, se usa el elegido.
/// </summary>
public sealed class IvaDefectoFacturaTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public IvaDefectoFacturaTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record LineaResp(string Descripcion, string CodigoIva, decimal PorcentajeIva, decimal CuotaIva);
    private sealed record FacturaResp(Guid Id, List<LineaResp> Lineas);

    private static async Task<Guid> CrearClienteAsync(HttpClient cli, string nif) =>
        (await (await cli.PostAsJsonAsync("/clientes", new { Nombre = "Cliente IVA", NifFiscal = nif })).Content.ReadFromJsonAsync<IdResp>())!.Id;

    [Fact]
    public async Task Sin_configurar_una_linea_sin_iva_usa_IVA21()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = await CrearClienteAsync(cli, "B12345674");

        var factura = (await (await cli.PostAsJsonAsync("/facturas", new
        {
            ClienteId = clienteId,
            Lineas = new[] { new { Cantidad = 1m, Descripcion = "Servicio suelto", PrecioUnitario = 100m } },
        })).Content.ReadFromJsonAsync<FacturaResp>())!;

        factura.Lineas[0].CodigoIva.Should().Be("IVA21");
        factura.Lineas[0].PorcentajeIva.Should().Be(21m);
    }

    [Fact]
    public async Task Con_iva_por_defecto_configurado_la_linea_sin_iva_lo_usa()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await cli.PutAsJsonAsync("/parametros/ajustes", new[]
        {
            new { Clave = "ventas.iva_defecto", Ambito = "empresa", Valor = "IVA10" },
        })).StatusCode.Should().Be(HttpStatusCode.NoContent);
        var clienteId = await CrearClienteAsync(cli, "B12345675");

        var factura = (await (await cli.PostAsJsonAsync("/facturas", new
        {
            ClienteId = clienteId,
            Lineas = new[] { new { Cantidad = 1m, Descripcion = "Servicio suelto", PrecioUnitario = 100m } },
        })).Content.ReadFromJsonAsync<FacturaResp>())!;

        factura.Lineas[0].CodigoIva.Should().Be("IVA10");
        factura.Lineas[0].PorcentajeIva.Should().Be(10m);
        factura.Lineas[0].CuotaIva.Should().Be(10m);
    }
}
