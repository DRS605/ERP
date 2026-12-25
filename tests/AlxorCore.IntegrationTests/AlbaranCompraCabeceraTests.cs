using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Cabecera de gestión y logística del albarán de compra (Inc ALB1b): la recepción acepta almacén de
/// entrada, expedición (incoterm/transportista/portes), transporte físico, centro de coste y
/// observaciones, y todo ello se persiste y se lee de vuelta en el albarán.
/// </summary>
public sealed class AlbaranCompraCabeceraTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;
    public AlbaranCompraCabeceraTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record LineaPedidoResp(Guid Id, decimal Cantidad);
    private sealed record PedidoResp(Guid Id, string Estado, List<LineaPedidoResp> Lineas);
    private sealed record AlbaranResp(
        Guid Id, Guid PedidoId, int Numero, string NumeroCompleto, DateOnly Fecha, string? Referencia,
        Guid? AlmacenId, string? AlmacenNombre, string? Incoterm, Guid? TransportistaId, string? TransportistaNombre, string Portes,
        string? Matricula, string? Conductor, DateOnly? FechaSalida, DateOnly? FechaLlegada,
        Guid? CentroCosteId, string? Observaciones);

    private static async Task<PedidoResp> PedidoCompraConfirmadoAsync(HttpClient c)
    {
        var prov = (await (await c.PostAsJsonAsync("/proveedores", new { Nombre = "Suministros Albarán SL" })).Content.ReadFromJsonAsync<IdResp>())!;
        // Línea de texto libre (sin artículo) para no activar la entrada automática de inventario.
        var pedido = (await (await c.PostAsJsonAsync("/compras/pedidos", new
        {
            ProveedorId = prov.Id,
            Lineas = new[] { new { Descripcion = "Material", Cantidad = 10m, PrecioUnitario = 100m } },
        })).Content.ReadFromJsonAsync<PedidoResp>())!;
        (await c.PostAsync($"/compras/pedidos/{pedido.Id}/confirmar", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        return pedido;
    }

    [Fact]
    public async Task La_recepcion_persiste_la_cabecera_de_gestion_y_se_lee_de_vuelta()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var pedido = await PedidoCompraConfirmadoAsync(c);

        var almacen = (await (await c.PostAsJsonAsync("/inventario/almacenes", new { Codigo = "CEN", Nombre = "Almacén Central" })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        var transportista = (await (await c.PostAsJsonAsync("/transportistas", new { Nombre = "Transportes Sur SA" })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        var centro = await Ayudas.CrearCentroAsync(c);

        (await c.PostAsJsonAsync($"/compras/pedidos/{pedido.Id}/recibir", new
        {
            Lineas = new[] { new { LineaPedidoId = pedido.Lineas.Single().Id, Cantidad = 10m } },
            Referencia = "ALB-PROV-55",
            AlmacenId = almacen,
            AlmacenNombre = "Almacén Central",
            Incoterm = "fob",
            TransportistaId = transportista,
            TransportistaNombre = "Transportes Sur SA",
            Portes = "Pagados",
            Matricula = "1234 ABC",
            Conductor = "Juan Ruiz",
            FechaSalida = "2026-02-28",
            FechaLlegada = "2026-03-01",
            CentroCosteId = centro,
            Observaciones = "Mercancía paletizada.",
        })).StatusCode.Should().Be(HttpStatusCode.Created);

        var a = (await c.GetFromJsonAsync<List<AlbaranResp>>($"/compras/pedidos/{pedido.Id}/albaranes"))!.Single();

        a.Referencia.Should().Be("ALB-PROV-55");
        a.AlmacenId.Should().Be(almacen);
        a.AlmacenNombre.Should().Be("Almacén Central");
        a.Incoterm.Should().Be("FOB");
        a.TransportistaId.Should().Be(transportista);
        a.TransportistaNombre.Should().Be("Transportes Sur SA");
        a.Portes.Should().Be("Pagados");
        a.Matricula.Should().Be("1234 ABC");
        a.Conductor.Should().Be("Juan Ruiz");
        a.FechaSalida.Should().Be(new DateOnly(2026, 2, 28));
        a.FechaLlegada.Should().Be(new DateOnly(2026, 3, 1));
        a.CentroCosteId.Should().Be(centro);
        a.Observaciones.Should().Be("Mercancía paletizada.");
    }

    [Fact]
    public async Task La_recepcion_sin_cabecera_deja_las_dimensiones_vacias()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var pedido = await PedidoCompraConfirmadoAsync(c);

        (await c.PostAsJsonAsync($"/compras/pedidos/{pedido.Id}/recibir", new
        {
            Lineas = new[] { new { LineaPedidoId = pedido.Lineas.Single().Id, Cantidad = 10m } },
        })).StatusCode.Should().Be(HttpStatusCode.Created);

        var a = (await c.GetFromJsonAsync<List<AlbaranResp>>($"/compras/pedidos/{pedido.Id}/albaranes"))!.Single();
        a.AlmacenId.Should().BeNull();
        a.TransportistaId.Should().BeNull();
        a.Portes.Should().Be("NoAplica");
        a.Matricula.Should().BeNull();
        a.CentroCosteId.Should().BeNull();
        a.Observaciones.Should().BeNull();
    }
}
