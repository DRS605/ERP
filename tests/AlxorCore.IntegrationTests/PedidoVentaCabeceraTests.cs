using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Cabecera de gestión del pedido de venta (Inc ALB2) y su HERENCIA: el pedido lleva comercial, almacén,
/// dirección de envío, expedición, centro de coste y observaciones; el albarán y la factura la heredan
/// cuando no se indica otra cosa (pedido → albarán → factura).
/// </summary>
public sealed class PedidoVentaCabeceraTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;
    public PedidoVentaCabeceraTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record LineaPedidoResp(Guid Id, decimal Cantidad);
    private sealed record PedidoResp(
        Guid Id, List<LineaPedidoResp> Lineas,
        Guid? ComercialId, string? ComercialNombre, Guid? AlmacenId, string? AlmacenNombre, string? DireccionEnvio,
        string? Incoterm, Guid? TransportistaId, string? TransportistaNombre, string Portes,
        Guid? CentroCosteId, string? Observaciones);
    private sealed record AlbaranResp(
        Guid Id, Guid? ComercialId, string? ComercialNombre, Guid? AlmacenId, string? AlmacenNombre, string? DireccionEnvio,
        string? Incoterm, Guid? TransportistaId, string? TransportistaNombre, string Portes,
        Guid? CentroCosteId, string? Observaciones);
    private sealed record FacturaResp(
        Guid Id, string NumeroCompleto, Guid? CentroCosteId, string? Observaciones,
        string? DireccionEnvio, string? Incoterm, string Portes);

    private static async Task<Guid> CrearClienteAsync(HttpClient c) =>
        (await (await c.PostAsJsonAsync("/clientes", new { Nombre = "Cliente Pedido SL", NifFiscal = "B12345674" })).Content.ReadFromJsonAsync<IdResp>())!.Id;

    [Fact]
    public async Task El_pedido_persiste_la_cabecera_y_el_albaran_la_hereda()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = await CrearClienteAsync(c);
        // El comercial y el transportista han de existir: con uno que no existe no se hace el pedido.
        var comercial = (await (await c.PostAsJsonAsync("/comerciales", new { Nombre = "Ana Vega" })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        var almacen = (await (await c.PostAsJsonAsync("/inventario/almacenes", new { Codigo = "CEN", Nombre = "Almacén Central" })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        var transportista = (await (await c.PostAsJsonAsync("/transportistas", new { Nombre = "Transportes Sur SA" })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        var centro = await Ayudas.CrearCentroAsync(c);
        (await c.PostAsJsonAsync("/pedidos-venta", new { ClienteId = clienteId, Lineas = new[] { new { Descripcion = "Servicio", Cantidad = 1m, PrecioUnitario = 1m } }, TransportistaId = Guid.NewGuid() }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var pedido = (await (await c.PostAsJsonAsync("/pedidos-venta", new
        {
            ClienteId = clienteId,
            Lineas = new[] { new { Descripcion = "Servicio", Cantidad = 10m, PrecioUnitario = 100m, CodigoIva = "IVA21" } },
            ComercialId = comercial,
            AlmacenId = almacen,
            DireccionEnvio = "Pol. Ind. La Vega, nave 7",
            Incoterm = "cif",
            TransportistaId = transportista,
            Portes = "Debidos",
            CentroCosteId = centro,
            Observaciones = "Preparar para el lunes.",
        })).Content.ReadFromJsonAsync<PedidoResp>())!;

        // El pedido persiste la cabecera.
        pedido.ComercialId.Should().Be(comercial);
        pedido.ComercialNombre.Should().Be("Ana Vega");
        pedido.AlmacenId.Should().Be(almacen);
        pedido.DireccionEnvio.Should().Be("Pol. Ind. La Vega, nave 7");
        pedido.Incoterm.Should().Be("CIF");
        (pedido.TransportistaId, pedido.TransportistaNombre).Should().Be((transportista, "Transportes Sur SA"));
        pedido.Portes.Should().Be("Debidos");
        pedido.CentroCosteId.Should().Be(centro);
        pedido.Observaciones.Should().Be("Preparar para el lunes.");

        (await c.PostAsync($"/pedidos-venta/{pedido.Id}/confirmar", null)).StatusCode.Should().Be(HttpStatusCode.OK);

        // Entrega SIN cabecera → el albarán HEREDA la del pedido.
        (await c.PostAsJsonAsync($"/pedidos-venta/{pedido.Id}/entregar", new
        {
            Lineas = new[] { new { LineaPedidoId = pedido.Lineas.Single().Id, Cantidad = 10m } },
        })).StatusCode.Should().Be(HttpStatusCode.OK);

        var albaran = (await c.GetFromJsonAsync<List<AlbaranResp>>($"/pedidos-venta/{pedido.Id}/albaranes"))!.Single();
        albaran.ComercialId.Should().Be(comercial);
        albaran.ComercialNombre.Should().Be("Ana Vega");
        albaran.AlmacenId.Should().Be(almacen);
        albaran.AlmacenNombre.Should().Be("Almacén Central");
        albaran.DireccionEnvio.Should().Be("Pol. Ind. La Vega, nave 7");
        albaran.Incoterm.Should().Be("CIF");
        albaran.TransportistaId.Should().Be(transportista);
        albaran.Portes.Should().Be("Debidos");
        albaran.CentroCosteId.Should().Be(centro);
        albaran.Observaciones.Should().Be("Preparar para el lunes.");
    }

    [Fact]
    public async Task La_factura_hereda_la_cabecera_del_pedido()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = await CrearClienteAsync(c);
        var centro = await Ayudas.CrearCentroAsync(c);

        // Solo campos que no requieren maestro (dirección/incoterm/portes/centro/observaciones), para
        // comprobar la herencia en la factura sin depender de comerciales/almacenes dados de alta.
        var pedido = (await (await c.PostAsJsonAsync("/pedidos-venta", new
        {
            ClienteId = clienteId,
            Lineas = new[] { new { Descripcion = "Servicio", Cantidad = 10m, PrecioUnitario = 100m, CodigoIva = "IVA21" } },
            DireccionEnvio = "Muelle 3",
            Incoterm = "fob",
            Portes = "Pagados",
            CentroCosteId = centro,
            Observaciones = "Factura con sus condiciones.",
        })).Content.ReadFromJsonAsync<PedidoResp>())!;

        (await c.PostAsync($"/pedidos-venta/{pedido.Id}/confirmar", null)).StatusCode.Should().Be(HttpStatusCode.OK);

        var factura = (await (await c.PostAsJsonAsync($"/pedidos-venta/{pedido.Id}/facturar", new { })).Content.ReadFromJsonAsync<FacturaResp>())!;
        factura.CentroCosteId.Should().Be(centro);
        factura.Observaciones.Should().Be("Factura con sus condiciones.");
        factura.DireccionEnvio.Should().Be("Muelle 3");
        factura.Incoterm.Should().Be("FOB");
        factura.Portes.Should().Be("Pagados");
    }
}
