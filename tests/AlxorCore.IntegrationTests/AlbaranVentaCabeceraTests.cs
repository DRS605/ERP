using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Cabecera de gestión y logística del albarán de venta (Inc ALB1): la entrega acepta comercial,
/// almacén de salida, dirección de envío, expedición (incoterm/transportista/portes), transporte físico
/// y observaciones, y todo ello se persiste y se lee de vuelta en el albarán.
/// </summary>
public sealed class AlbaranVentaCabeceraTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;
    public AlbaranVentaCabeceraTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record LineaPedidoResp(Guid Id, string Descripcion, decimal Cantidad);
    private sealed record PedidoResp(Guid Id, string Estado, decimal Total, List<LineaPedidoResp> Lineas);
    private sealed record AlbaranResp(
        Guid Id, Guid PedidoId, int Numero, string NumeroCompleto, DateOnly Fecha, string? Referencia,
        Guid? ComercialId, string? ComercialNombre, Guid? AlmacenId, string? AlmacenNombre, string? DireccionEnvio,
        string? Incoterm, Guid? TransportistaId, string? TransportistaNombre, string Portes,
        string? Matricula, string? Conductor, DateOnly? FechaSalida, DateOnly? FechaLlegada,
        Guid? CentroCosteId, string? Observaciones);

    private static async Task<PedidoResp> PedidoConfirmadoAsync(HttpClient c)
    {
        var clienteId = (await (await c.PostAsJsonAsync("/clientes", new { Nombre = "Cliente Albarán SL", NifFiscal = "B12345674" }))
            .Content.ReadFromJsonAsync<IdResp>())!.Id;
        var pedido = (await (await c.PostAsJsonAsync("/pedidos-venta", new
        {
            ClienteId = clienteId,
            Lineas = new[] { new { Descripcion = "Servicio", Cantidad = 10m, PrecioUnitario = 100m, CodigoIva = "IVA21", PorcentajeDescuento = 0m } },
        })).Content.ReadFromJsonAsync<PedidoResp>())!;
        (await c.PostAsync($"/pedidos-venta/{pedido.Id}/confirmar", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        return pedido;
    }

    [Fact]
    public async Task La_entrega_persiste_la_cabecera_de_gestion_y_se_lee_de_vuelta()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var pedido = await PedidoConfirmadoAsync(c);

        async Task<Guid> CrearAsync(string ruta, object datos) => (await (await c.PostAsJsonAsync(ruta, datos)).Content.ReadFromJsonAsync<IdResp>())!.Id;
        var comercial = await CrearAsync("/comerciales", new { Nombre = "Ana Vega", ComisionPorcentaje = 3m });
        var almacen = (await (await c.PostAsJsonAsync("/inventario/almacenes", new { Codigo = "CEN", Nombre = "Almacén Central" })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        var transportista = await CrearAsync("/transportistas", new { Nombre = "Transportes Sur SA" });
        var centro = await Ayudas.CrearCentroAsync(c);

        (await c.PostAsJsonAsync($"/pedidos-venta/{pedido.Id}/entregar", new
        {
            Lineas = new[] { new { LineaPedidoId = pedido.Lineas.Single().Id, Cantidad = 10m } },
            Referencia = "PED-2026-77",
            ComercialId = comercial,
            AlmacenId = almacen,
            DireccionEnvio = "Pol. Ind. La Vega, nave 7",
            Incoterm = "cif",
            TransportistaId = transportista,
            Portes = "Debidos",
            Matricula = "1234 ABC",
            Conductor = "Juan Ruiz",
            FechaSalida = "2026-03-01",
            FechaLlegada = "2026-03-02",
            CentroCosteId = centro,
            Observaciones = "Entregar en horario de mañana.",
        })).StatusCode.Should().Be(HttpStatusCode.OK);

        var albaranes = (await c.GetFromJsonAsync<List<AlbaranResp>>($"/pedidos-venta/{pedido.Id}/albaranes"))!;
        var a = albaranes.Single();

        a.Referencia.Should().Be("PED-2026-77");
        a.ComercialId.Should().Be(comercial);
        a.ComercialNombre.Should().Be("Ana Vega");
        a.AlmacenId.Should().Be(almacen);
        a.AlmacenNombre.Should().Be("Almacén Central");
        a.DireccionEnvio.Should().Be("Pol. Ind. La Vega, nave 7");
        a.Incoterm.Should().Be("CIF");
        a.TransportistaId.Should().Be(transportista);
        a.TransportistaNombre.Should().Be("Transportes Sur SA");
        a.Portes.Should().Be("Debidos");
        a.Matricula.Should().Be("1234 ABC");
        a.Conductor.Should().Be("Juan Ruiz");
        a.FechaSalida.Should().Be(new DateOnly(2026, 3, 1));
        a.FechaLlegada.Should().Be(new DateOnly(2026, 3, 2));
        a.CentroCosteId.Should().Be(centro);
        a.Observaciones.Should().Be("Entregar en horario de mañana.");
    }

    [Fact]
    public async Task La_entrega_sin_cabecera_deja_las_dimensiones_vacias()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var pedido = await PedidoConfirmadoAsync(c);

        (await c.PostAsJsonAsync($"/pedidos-venta/{pedido.Id}/entregar", new
        {
            Lineas = new[] { new { LineaPedidoId = pedido.Lineas.Single().Id, Cantidad = 10m } },
        })).StatusCode.Should().Be(HttpStatusCode.OK);

        var a = (await c.GetFromJsonAsync<List<AlbaranResp>>($"/pedidos-venta/{pedido.Id}/albaranes"))!.Single();
        a.ComercialId.Should().BeNull();
        a.AlmacenId.Should().BeNull();
        a.TransportistaId.Should().BeNull();
        a.Portes.Should().Be("NoAplica");
        a.Matricula.Should().BeNull();
        a.CentroCosteId.Should().BeNull();
        a.Observaciones.Should().BeNull();
    }
}
