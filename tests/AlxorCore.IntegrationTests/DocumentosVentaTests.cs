using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>PDF y envío por correo de pedido de venta y albarán de entrega.</summary>
public sealed class DocumentosVentaTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public DocumentosVentaTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record LineaPedidoResp(Guid Id, decimal Cantidad);
    private sealed record PedidoResp(Guid Id, string NumeroCompleto, List<LineaPedidoResp> Lineas);
    private sealed record AlbaranResp(Guid Id, string NumeroCompleto);

    private static async Task<bool> EsPdfAsync(HttpResponseMessage r)
    {
        if (r.StatusCode != HttpStatusCode.OK || r.Content.Headers.ContentType?.MediaType != "application/pdf")
        {
            return false;
        }

        var bytes = await r.Content.ReadAsByteArrayAsync();
        return bytes.Length > 4 && bytes[0] == (byte)'%' && bytes[1] == (byte)'P' && bytes[2] == (byte)'D' && bytes[3] == (byte)'F';
    }

    [Fact]
    public async Task Pedido_de_venta_tiene_pdf_y_se_puede_enviar_por_correo()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cli = (await (await cliente.PostAsJsonAsync("/clientes", new { Nombre = "Cliente Docs SL", NifFiscal = "B12345674" })).Content.ReadFromJsonAsync<IdResp>())!;
        var pedido = (await (await cliente.PostAsJsonAsync("/pedidos-venta", new
        {
            ClienteId = cli.Id,
            Lineas = new[] { new { Descripcion = "Servicio", Cantidad = 2m, PrecioUnitario = 100m, CodigoIva = "IVA21", PorcentajeDescuento = 0m } },
        })).Content.ReadFromJsonAsync<PedidoResp>())!;

        (await EsPdfAsync(await cliente.GetAsync($"/pedidos-venta/{pedido.Id}/pdf"))).Should().BeTrue();

        var enviar = await cliente.PostAsJsonAsync($"/pedidos-venta/{pedido.Id}/enviar", new { Email = "cliente@ejemplo.es" });
        enviar.StatusCode.Should().Be(HttpStatusCode.NoContent);

        // Sin email → 400.
        (await cliente.PostAsJsonAsync($"/pedidos-venta/{pedido.Id}/enviar", new { Email = "" })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Albaran_de_entrega_tiene_pdf_y_se_puede_enviar_por_correo()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cli = (await (await cliente.PostAsJsonAsync("/clientes", new { Nombre = "Cliente Albarán SL", NifFiscal = "B12345674" })).Content.ReadFromJsonAsync<IdResp>())!;
        var pedido = (await (await cliente.PostAsJsonAsync("/pedidos-venta", new
        {
            ClienteId = cli.Id,
            Lineas = new[] { new { Descripcion = "Mercancía", Cantidad = 3m, PrecioUnitario = 50m, CodigoIva = "IVA21", PorcentajeDescuento = 0m } },
        })).Content.ReadFromJsonAsync<PedidoResp>())!;
        await cliente.PostAsync($"/pedidos-venta/{pedido.Id}/confirmar", null);

        var albaran = (await (await cliente.PostAsJsonAsync($"/pedidos-venta/{pedido.Id}/entregar", new
        {
            Lineas = new[] { new { LineaPedidoId = pedido.Lineas.Single().Id, Cantidad = 3m } },
        })).Content.ReadFromJsonAsync<AlbaranResp>())!;

        (await EsPdfAsync(await cliente.GetAsync($"/albaranes-venta/{albaran.Id}/pdf"))).Should().BeTrue();

        var enviar = await cliente.PostAsJsonAsync($"/albaranes-venta/{albaran.Id}/enviar", new { Email = "cliente@ejemplo.es" });
        enviar.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task El_pdf_de_un_pedido_inexistente_da_404()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await cliente.GetAsync($"/pedidos-venta/{Guid.NewGuid()}/pdf")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await cliente.GetAsync($"/albaranes-venta/{Guid.NewGuid()}/pdf")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
