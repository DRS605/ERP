using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// El ERP aprende qué suele comprar cada cliente (del histórico de facturas emitidas) y lo propone con
/// su último precio de venta al emitir una factura.
/// </summary>
public sealed class SugerenciasVentaTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public SugerenciasVentaTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record SugVenta(Guid? ProductoId, string Descripcion, int Veces, decimal UltimoPrecio);

    private static Task Emitir(HttpClient c, Guid clienteId, string descripcion, decimal precio, string fecha) =>
        c.PostAsJsonAsync("/facturas", new
        {
            ClienteId = clienteId,
            FechaEmision = fecha,
            Lineas = new[] { new { Descripcion = descripcion, Cantidad = 1m, PrecioUnitario = precio, CodigoIva = "IVA21" } },
        });

    [Fact]
    public async Task Propone_lo_que_el_cliente_suele_comprar_con_su_ultimo_precio()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = (await (await cliente.PostAsJsonAsync("/clientes", new { Nombre = "Bodega Río SL", NifFiscal = "B12345674" })).Content.ReadFromJsonAsync<IdResp>())!.Id;

        await Emitir(cliente, clienteId, "Consultoría mensual", 100m, "2026-01-10");
        await Emitir(cliente, clienteId, "Consultoría mensual", 150m, "2026-03-10");
        await Emitir(cliente, clienteId, "Formación", 300m, "2026-02-01");

        var sug = await cliente.GetFromJsonAsync<List<SugVenta>>($"/facturas/sugerencias/cliente/{clienteId}");

        sug!.Should().HaveCountGreaterThanOrEqualTo(2);
        var consultoria = sug.First(s => s.Descripcion == "Consultoría mensual");
        consultoria.Veces.Should().Be(2);
        consultoria.UltimoPrecio.Should().Be(150m);   // aprende el último precio de venta
        sug.Should().Contain(s => s.Descripcion == "Formación" && s.Veces == 1);
    }
}
