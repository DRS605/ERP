using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using AlxorCore.Api.Endpoints;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Portal B2B self-service: el cliente ve su catálogo con el precio de su tarifa y hace un pedido, que
/// entra en el ERP como Pedido de venta en borrador.
/// </summary>
public sealed class PortalPedidoEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public PortalPedidoEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record AccesoResp(string Token, string Enlace);
    private sealed record ArticuloResp(Guid Id, string Nombre, decimal Precio, decimal PorcentajeIva, bool ControlarStock, decimal Stock);
    private sealed record PedidoCreadoResp(Guid Id, string Numero, decimal Total, string Estado);
    private sealed record PedidoVentaResp(Guid Id, string Estado, decimal Total);

    private async Task<(HttpClient erp, HttpClient portal, Guid cliente, Guid prod)> PrepararAsync(decimal precio = 10m)
    {
        var (erp, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = (await (await erp.PostAsJsonAsync("/clientes", new { Nombre = "Cliente Portal SL", NifFiscal = "B12345674" })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        var prod = (await (await erp.PostAsJsonAsync("/productos", new
        {
            Nombre = "Tornillo M8", Referencia = "T-8", PrecioUnitario = precio, PrecioCompra = 2m, CodigoIva = "IVA21", Tipo = "Bien",
        })).Content.ReadFromJsonAsync<IdResp>())!.Id;

        var acceso = (await (await erp.PostAsJsonAsync($"/clientes/{cliente}/portal/acceso", new { DiasValidez = 30 })).Content.ReadFromJsonAsync<AccesoResp>())!;
        var portal = _fabrica.CreateClient();
        portal.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", acceso.Token);
        return (erp, portal, cliente, prod);
    }

    [Fact]
    public async Task El_cliente_ve_el_catalogo_con_el_precio_base_sin_tarifa()
    {
        var (_, portal, _, prod) = await PrepararAsync(10m);

        var catalogo = await portal.GetFromJsonAsync<List<ArticuloResp>>("/portal/catalogo");
        var art = catalogo!.Single(a => a.Id == prod);
        art.Nombre.Should().Be("Tornillo M8");
        art.Precio.Should().Be(10m);
        art.PorcentajeIva.Should().Be(21m);
    }

    [Fact]
    public async Task El_catalogo_muestra_la_disponibilidad_de_stock()
    {
        var (erp, portal, _, _) = await PrepararAsync();
        var conStock = (await (await erp.PostAsJsonAsync("/productos", new
        {
            Nombre = "Brida inox", Referencia = "BR-1", PrecioUnitario = 3m, PrecioCompra = 1m, CodigoIva = "IVA21", Tipo = "Bien",
            ControlarStock = true, StockInicial = 50m,
        })).Content.ReadFromJsonAsync<IdResp>())!.Id;

        var catalogo = await portal.GetFromJsonAsync<List<ArticuloResp>>("/portal/catalogo");
        var art = catalogo!.Single(a => a.Id == conStock);
        art.ControlarStock.Should().BeTrue();
        art.Stock.Should().Be(50m);
    }

    [Fact]
    public async Task Un_pedido_del_portal_entra_como_borrador_en_el_ERP()
    {
        var (erp, portal, _, prod) = await PrepararAsync(10m);

        var creado = (await (await portal.PostAsJsonAsync("/portal/pedidos", new { Lineas = new[] { new { ProductoId = prod, Cantidad = 3m } } }))
            .Content.ReadFromJsonAsync<PedidoCreadoResp>())!;
        creado.Estado.Should().Be("Borrador");
        creado.Total.Should().Be(30m);   // 3 × 10 (base imponible del pedido)

        // El pedido existe en el ERP y es un borrador.
        var pedidos = await erp.GetFromJsonAsync<List<PedidoVentaResp>>("/pedidos-venta");
        pedidos!.Single(p => p.Id == creado.Id).Estado.Should().Be("Borrador");
    }

    [Fact]
    public async Task El_pedido_sin_lineas_se_rechaza()
    {
        var (_, portal, _, _) = await PrepararAsync();
        (await portal.PostAsJsonAsync("/portal/pedidos", new { Lineas = Array.Empty<object>() }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    private sealed record LineaDetalleResp(Guid? ProductoId, string Descripcion, decimal Cantidad);
    private sealed record PedidoDetalleResp(Guid Id, string Numero, List<LineaDetalleResp> Lineas);

    [Fact]
    public async Task El_detalle_de_un_pedido_devuelve_sus_lineas_para_repetirlo()
    {
        var (_, portal, _, prod) = await PrepararAsync(10m);
        var creado = (await (await portal.PostAsJsonAsync("/portal/pedidos", new { Lineas = new[] { new { ProductoId = prod, Cantidad = 4m } } }))
            .Content.ReadFromJsonAsync<PedidoCreadoResp>())!;

        var detalle = await portal.GetFromJsonAsync<PedidoDetalleResp>($"/portal/pedidos/{creado.Id}");
        detalle!.Lineas.Should().ContainSingle(l => l.ProductoId == prod && l.Cantidad == 4m);
    }

    [Fact]
    public async Task No_se_ve_el_detalle_del_pedido_de_otro_cliente()
    {
        var (erp, portal, _, prod) = await PrepararAsync(10m);
        // Otro cliente con su propio pedido (creado en el ERP).
        var otro = (await (await erp.PostAsJsonAsync("/clientes", new { Nombre = "Otro SL", NifFiscal = "B12345674" })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        var pedidoOtro = (await (await erp.PostAsJsonAsync("/pedidos-venta", new { ClienteId = otro, Lineas = new[] { new { Descripcion = "X", Cantidad = 1m, PrecioUnitario = 5m, ProductoId = prod } } }))
            .Content.ReadFromJsonAsync<IdResp>())!.Id;

        (await portal.GetAsync($"/portal/pedidos/{pedidoOtro}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task El_token_de_portal_no_sirve_para_operar_el_ERP()
    {
        var (_, portal, _, _) = await PrepararAsync();
        (await portal.GetAsync("/productos")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public void El_aviso_de_pedido_compone_asunto_y_cuerpo()
    {
        var (asunto, cuerpo) = AvisoPedidoPortal.Componer("Distribuciones García SL", "PV/2026/0007", 1234.5m);
        asunto.Should().Be("Nuevo pedido del portal: PV/2026/0007");
        cuerpo.Should().Contain("Distribuciones García SL");
        cuerpo.Should().Contain("PV/2026/0007");
        cuerpo.Should().Contain("1.234,50");   // importe en formato es-ES
        cuerpo.Should().Contain("borrador");
    }

    [Fact]
    public async Task El_precio_lo_pone_el_servidor_no_el_cliente()
    {
        var (erp, portal, _, prod) = await PrepararAsync(10m);

        // El cliente intenta colar un precio: el servidor lo ignora y usa el del catálogo.
        var creado = (await (await portal.PostAsJsonAsync("/portal/pedidos", new { Lineas = new[] { new { ProductoId = prod, Cantidad = 1m, PrecioUnitario = 0.01m } } }))
            .Content.ReadFromJsonAsync<PedidoCreadoResp>())!;
        creado.Total.Should().Be(10m);   // precio del catálogo, no el 0,01 que mandó el cliente
    }
}
