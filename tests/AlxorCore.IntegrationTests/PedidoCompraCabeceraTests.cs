using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Cabecera de gestión del pedido de compra (Inc ALB2b) y su HERENCIA: el pedido lleva almacén previsto
/// de entrada, expedición, centro de coste y observaciones; el albarán de recepción la hereda cuando la
/// recepción no indica otra cosa (pedido → albarán).
/// </summary>
public sealed class PedidoCompraCabeceraTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;
    public PedidoCompraCabeceraTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record LineaPedidoResp(Guid Id, decimal Cantidad);
    private sealed record PedidoResp(
        Guid Id, List<LineaPedidoResp> Lineas,
        Guid? AlmacenId, string? AlmacenNombre, string? Incoterm, Guid? TransportistaId, string? TransportistaNombre, string Portes,
        Guid? CentroCosteId, string? Observaciones);
    private sealed record AlbaranResp(
        Guid Id, Guid? AlmacenId, string? AlmacenNombre, string? Incoterm, Guid? TransportistaId, string? TransportistaNombre, string Portes,
        Guid? CentroCosteId, string? Observaciones);

    [Fact]
    public async Task El_pedido_persiste_la_cabecera_y_el_albaran_la_hereda()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var prov = (await (await c.PostAsJsonAsync("/proveedores", new { Nombre = "Suministros Pedido SL" })).Content.ReadFromJsonAsync<IdResp>())!;
        var almacen = (await (await c.PostAsJsonAsync("/inventario/almacenes", new { Codigo = "CEN", Nombre = "Almacén Central" })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        var transportista = (await (await c.PostAsJsonAsync("/transportistas", new { Nombre = "Transportes Sur SA" })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        var centro = await Ayudas.CrearCentroAsync(c);

        // Línea de texto libre (sin artículo): no activa la entrada automática de inventario al recibir.
        var pedido = (await (await c.PostAsJsonAsync("/compras/pedidos", new
        {
            ProveedorId = prov.Id,
            Lineas = new[] { new { Descripcion = "Material", Cantidad = 10m, PrecioUnitario = 100m } },
            AlmacenId = almacen,
            AlmacenNombre = "Almacén Central",
            Incoterm = "fob",
            TransportistaId = transportista,
            TransportistaNombre = "Transportes Sur SA",
            Portes = "Pagados",
            CentroCosteId = centro,
            Observaciones = "Avisar antes de la entrega.",
        })).Content.ReadFromJsonAsync<PedidoResp>())!;

        // El pedido persiste la cabecera.
        pedido.AlmacenId.Should().Be(almacen);
        pedido.AlmacenNombre.Should().Be("Almacén Central");
        pedido.Incoterm.Should().Be("FOB");
        pedido.TransportistaId.Should().Be(transportista);
        pedido.Portes.Should().Be("Pagados");
        pedido.CentroCosteId.Should().Be(centro);
        pedido.Observaciones.Should().Be("Avisar antes de la entrega.");

        (await c.PostAsync($"/compras/pedidos/{pedido.Id}/confirmar", null)).StatusCode.Should().Be(HttpStatusCode.OK);

        // Recepción SIN cabecera → el albarán HEREDA la del pedido.
        (await c.PostAsJsonAsync($"/compras/pedidos/{pedido.Id}/recibir", new
        {
            Lineas = new[] { new { LineaPedidoId = pedido.Lineas.Single().Id, Cantidad = 10m } },
        })).StatusCode.Should().Be(HttpStatusCode.Created);

        var albaran = (await c.GetFromJsonAsync<List<AlbaranResp>>($"/compras/pedidos/{pedido.Id}/albaranes"))!.Single();
        albaran.AlmacenId.Should().Be(almacen);
        albaran.AlmacenNombre.Should().Be("Almacén Central");
        albaran.Incoterm.Should().Be("FOB");
        albaran.TransportistaId.Should().Be(transportista);
        albaran.Portes.Should().Be("Pagados");
        albaran.CentroCosteId.Should().Be(centro);
        albaran.Observaciones.Should().Be("Avisar antes de la entrega.");
    }

    [Fact]
    public async Task La_recepcion_puede_sobrescribir_la_cabecera_heredada()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var prov = (await (await c.PostAsJsonAsync("/proveedores", new { Nombre = "Suministros Pedido 2 SL" })).Content.ReadFromJsonAsync<IdResp>())!;

        var pedido = (await (await c.PostAsJsonAsync("/compras/pedidos", new
        {
            ProveedorId = prov.Id,
            Lineas = new[] { new { Descripcion = "Material", Cantidad = 10m, PrecioUnitario = 100m } },
            Incoterm = "fob",
            Observaciones = "Del pedido.",
        })).Content.ReadFromJsonAsync<PedidoResp>())!;
        (await c.PostAsync($"/compras/pedidos/{pedido.Id}/confirmar", null)).StatusCode.Should().Be(HttpStatusCode.OK);

        // La recepción indica sus propios valores → prevalecen sobre los del pedido.
        (await c.PostAsJsonAsync($"/compras/pedidos/{pedido.Id}/recibir", new
        {
            Lineas = new[] { new { LineaPedidoId = pedido.Lineas.Single().Id, Cantidad = 10m } },
            Incoterm = "cif",
            Observaciones = "De la recepción.",
        })).StatusCode.Should().Be(HttpStatusCode.Created);

        var albaran = (await c.GetFromJsonAsync<List<AlbaranResp>>($"/compras/pedidos/{pedido.Id}/albaranes"))!.Single();
        albaran.Incoterm.Should().Be("CIF");
        albaran.Observaciones.Should().Be("De la recepción.");
    }
}
