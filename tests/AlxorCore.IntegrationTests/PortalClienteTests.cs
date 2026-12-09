using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Portal de cliente (self-service): acceso acotado por cliente, resumen, PDFs y aislamiento.</summary>
public sealed class PortalClienteTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public PortalClienteTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record AccesoResp(string Token, DateTimeOffset ExpiraEn, string Enlace);
    private sealed record FacturaPortalResp(Guid Id, string NumeroCompleto, decimal Total, decimal Pendiente, string Estado);
    private sealed record ResumenResp(decimal TotalFacturado, decimal TotalPendiente, List<FacturaPortalResp> Facturas);

    private static async Task<Guid> EmitirFacturaAsync(HttpClient c, Guid clienteId, decimal precio)
    {
        var r = await c.PostAsJsonAsync("/facturas", new
        {
            ClienteId = clienteId,
            Lineas = new[] { new { Cantidad = 1m, Descripcion = "Servicio", PrecioUnitario = precio, CodigoIva = "IVA21" } },
        });
        r.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await r.Content.ReadFromJsonAsync<IdResp>())!.Id;
    }

    [Fact]
    public async Task El_cliente_ve_sus_facturas_y_estado_de_cuenta_pero_no_las_de_otros()
    {
        var (erp, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteA = (await (await erp.PostAsJsonAsync("/clientes", new { Nombre = "Cliente A SL", NifFiscal = "B12345674" })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        var clienteB = (await (await erp.PostAsJsonAsync("/clientes", new { Nombre = "Cliente B SL", NifFiscal = "B12345674" })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        var facturaA = await EmitirFacturaAsync(erp, clienteA, 100m);
        var facturaB = await EmitirFacturaAsync(erp, clienteB, 50m);

        // La empresa emite un acceso de portal para el cliente A.
        var acceso = (await (await erp.PostAsJsonAsync($"/clientes/{clienteA}/portal/acceso", new { DiasValidez = 30 })).Content.ReadFromJsonAsync<AccesoResp>())!;
        acceso.Enlace.Should().Contain("portal.html");

        // Cliente del portal: solo con el token de portal.
        var portal = _fabrica.CreateClient();
        portal.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", acceso.Token);

        var resumen = await portal.GetFromJsonAsync<ResumenResp>("/portal/resumen");
        resumen!.Facturas.Should().ContainSingle(f => f.Id == facturaA);
        resumen.Facturas.Should().NotContain(f => f.Id == facturaB);
        resumen.TotalFacturado.Should().Be(121m); // 100 + 21% IVA
        resumen.TotalPendiente.Should().Be(121m); // sin cobros registrados

        // Puede descargar el PDF de su factura…
        var pdf = await portal.GetAsync($"/portal/facturas/{facturaA}/pdf");
        pdf.StatusCode.Should().Be(HttpStatusCode.OK);
        pdf.Content.Headers.ContentType!.MediaType.Should().Be("application/pdf");

        // …pero no la de otro cliente (404), ni operar el ERP (403).
        (await portal.GetAsync($"/portal/facturas/{facturaB}/pdf")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await portal.GetAsync("/clientes")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Sin_token_de_portal_no_se_entra()
    {
        var anonimo = _fabrica.CreateClient();
        (await anonimo.GetAsync("/portal/resumen")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
