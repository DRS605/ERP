using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// UI-1c2: actividad de clientes y proveedores para las listas y su vista rápida. Ventas (facturas emitidas) y
/// compras (gastos registrados) sin IVA del ejercicio, frente al anterior, con lo pendiente de cobro o pago y
/// los últimos documentos.
/// </summary>
public sealed class ActividadTercerosEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public ActividadTercerosEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record FacturaResp(Guid Id, string NumeroCompleto, decimal Total);
    private sealed record GastoResp(Guid Id, decimal Total);
    private sealed record ResumenResp(Guid TerceroId, int Documentos, decimal Base, decimal Total, decimal BaseAnteriorMismoPeriodo, decimal BaseAnterior, DateOnly? UltimoDocumento);
    private sealed record ListaResp(string Lado, int Ejercicio, DateOnly Hasta, decimal Base, decimal BaseAnterior, List<ResumenResp> Terceros);
    private sealed record DocumentoResp(Guid Id, string Numero, string? Concepto, DateOnly Fecha, decimal Total, decimal Pendiente, string Estado);
    private sealed record UnoResp(
        string Lado, Guid TerceroId, int Ejercicio, int Documentos, decimal Base, decimal Total, decimal BaseAnteriorMismoPeriodo, decimal BaseAnterior,
        decimal? Variacion, decimal Pendiente, int DocumentosPendientes, List<DocumentoResp> Recientes);

    private static async Task<Guid> CrearAsync(HttpClient c, string ruta, object cuerpo)
    {
        var r = await c.PostAsJsonAsync(ruta, cuerpo);
        r.StatusCode.Should().Be(HttpStatusCode.Created, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<IdResp>())!.Id;
    }

    private static async Task<FacturaResp> FacturaAsync(HttpClient c, Guid clienteId, decimal precio)
    {
        var r = await c.PostAsJsonAsync("/facturas", new
        {
            ClienteId = clienteId,
            Lineas = new[] { new { Cantidad = 1m, Descripcion = "Servicio", PrecioUnitario = precio, CodigoIva = "IVA21" } },
        });
        r.IsSuccessStatusCode.Should().BeTrue(await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<FacturaResp>())!;
    }

    [Fact]
    public async Task Ventas_del_ejercicio_por_cliente_con_lo_pendiente_y_las_ultimas_facturas()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var hoy = DateOnly.FromDateTime(DateTime.UtcNow);
        var grande = await CrearAsync(c, "/clientes", new { Nombre = "Grande SL", NifFiscal = Ayudas.GenerarNif() });
        var pequeno = await CrearAsync(c, "/clientes", new { Nombre = "Pequeño SL", NifFiscal = Ayudas.GenerarNif() });
        var primera = await FacturaAsync(c, grande, 100m);
        var segunda = await FacturaAsync(c, grande, 300m);
        await FacturaAsync(c, pequeno, 50m);
        (await c.PostAsJsonAsync("/cobros", new { FacturaId = primera.Id, Importe = 121m, Metodo = "Transferencia" })).IsSuccessStatusCode.Should().BeTrue();

        var lista = await c.GetFromJsonAsync<ListaResp>("/clientes/actividad");
        lista!.Lado.Should().Be("Clientes");
        lista.Ejercicio.Should().Be(hoy.Year);
        lista.Hasta.Should().Be(hoy);
        lista.Terceros.Select(t => t.TerceroId).Should().Equal(grande, pequeno);
        lista.Terceros[0].Should().Match<ResumenResp>(t => t.Documentos == 2 && t.Base == 400m && t.Total == 484m && t.BaseAnterior == 0m && t.UltimoDocumento == hoy);
        lista.Base.Should().Be(450m);

        var uno = await c.GetFromJsonAsync<UnoResp>($"/clientes/{grande}/actividad");
        uno!.Documentos.Should().Be(2);
        uno.Base.Should().Be(400m);
        uno.Variacion.Should().BeNull();
        uno.Pendiente.Should().Be(363m);
        uno.DocumentosPendientes.Should().Be(1);
        uno.Recientes.Select(d => d.Numero).Should().BeEquivalentTo(primera.NumeroCompleto, segunda.NumeroCompleto);
        uno.Recientes.Single(d => d.Id == primera.Id).Pendiente.Should().Be(0m);
        uno.Recientes.Single(d => d.Id == segunda.Id).Should().Match<DocumentoResp>(d => d.Pendiente == 363m && d.Estado == "Emitida" && d.Fecha == hoy);

        // Un ejercicio pasado se mira completo; uno que no tiene sentido no se acepta.
        var pasado = await c.GetFromJsonAsync<ListaResp>($"/clientes/actividad?ejercicio={hoy.Year - 1}");
        pasado!.Hasta.Should().Be(new DateOnly(hoy.Year - 1, 12, 31));
        pasado.Terceros.Should().BeEmpty();
        (await c.GetAsync(new Uri("/clientes/actividad?ejercicio=1999", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Compras_del_ejercicio_por_proveedor_frente_al_anterior_con_lo_pendiente_de_pago()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var hoy = DateOnly.FromDateTime(DateTime.UtcNow);
        var proveedor = await CrearAsync(c, "/proveedores", new { Nombre = "Abonos del Turia SL", NifFiscal = Ayudas.GenerarNif() });
        var anterior = await CrearAsync(c, "/gastos", new
        {
            ProveedorId = proveedor, Concepto = "Abono de fondo", BaseImponible = 200m, CodigoIva = "IVA21", Fecha = new DateOnly(hoy.Year - 1, 1, 1), NumeroFacturaProveedor = "F-10",
        });
        var actual = await CrearAsync(c, "/gastos", new
        {
            ProveedorId = proveedor, Concepto = "Abono foliar", BaseImponible = 100m, CodigoIva = "IVA21", NumeroFacturaProveedor = "F-77",
        });
        (await c.PostAsJsonAsync("/pagos", new { GastoId = anterior, Importe = 242m, Metodo = "Transferencia" })).IsSuccessStatusCode.Should().BeTrue();

        var lista = await c.GetFromJsonAsync<ListaResp>("/proveedores/actividad");
        lista!.Lado.Should().Be("Proveedores");
        lista.Terceros.Should().ContainSingle().Which.Should().Match<ResumenResp>(t =>
            t.TerceroId == proveedor && t.Documentos == 1 && t.Base == 100m && t.BaseAnteriorMismoPeriodo == 200m && t.BaseAnterior == 200m);

        var uno = await c.GetFromJsonAsync<UnoResp>($"/proveedores/{proveedor}/actividad");
        uno!.Variacion.Should().Be(-50m);
        uno.Pendiente.Should().Be(121m);
        uno.Recientes.Select(d => (d.Id, d.Numero, d.Concepto)).Should().Equal((actual, "F-77", "Abono foliar"), (anterior, "F-10", "Abono de fondo"));

        // Un gasto anulado deja de contar.
        (await c.PostAsync(new Uri($"/gastos/{actual}/anular", UriKind.Relative), null)).IsSuccessStatusCode.Should().BeTrue();
        var trasAnular = await c.GetFromJsonAsync<UnoResp>($"/proveedores/{proveedor}/actividad");
        trasAnular!.Should().Match<UnoResp>(u => u.Documentos == 0 && u.Base == 0m && u.Pendiente == 0m && u.Variacion == -100m);
        trasAnular.Recientes.First().Estado.Should().Be("Anulado");
    }
}
