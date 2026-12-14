using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Pruebas de integración del control de aprobación en los gastos que entran por <b>recepción</b> de
/// facturas de proveedor: al contabilizar una factura recibida cuyo importe supera el umbral, el gasto
/// generado queda pendiente de aprobación (el usuario que la contabiliza es el solicitante).
/// </summary>
public sealed class AprobacionRecepcionEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;
    public AprobacionRecepcionEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record RecibidaResp(Guid Id, string Estado, Guid? GastoId);
    private sealed record GastoResp(Guid Id, string Estado, decimal Total);
    private sealed record SolicitudResp(Guid Id, string TipoDocumento, Guid DocumentoId, string Estado);

    private static string PdfDemo() => Convert.ToBase64String(new byte[] { 0x25, 0x50, 0x44, 0x46, 0x2D, 0x31, 0x2E, 0x34 });

    [Fact]
    public async Task Contabilizar_una_recibida_sobre_umbral_deja_el_gasto_pendiente_de_aprobacion()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await cli.PutAsJsonAsync("/aprobaciones/reglas", new { TipoDocumento = "Gasto", UmbralImporte = 1000m, Activa = true });

        var recibida = await (await cli.PostAsJsonAsync("/recepcion/facturas", new
        {
            NombreArchivo = "factura.pdf",
            ContenidoBase64 = PdfDemo(),
            TipoContenido = "application/pdf",
        })).Content.ReadFromJsonAsync<RecibidaResp>();

        // Validada con base 2000 € (total 2420 €, por encima del umbral).
        await cli.PostAsJsonAsync($"/recepcion/facturas/{recibida!.Id}/validar", new
        {
            BaseImponible = 2000m,
            FechaFactura = "2026-08-01",
            ProveedorTexto = "Maquinaria Industrial SA",
            NumeroFactura = "P-2026-99",
            CodigoIva = "IVA21",
            PorcentajeIrpf = 0m,
        });

        var contab = await (await cli.PostAsync($"/recepcion/facturas/{recibida.Id}/contabilizar", null))
            .Content.ReadFromJsonAsync<RecibidaResp>();
        contab!.Estado.Should().Be("Contabilizada");
        contab.GastoId.Should().NotBeNull();

        // El gasto generado quedó pendiente de aprobación (no contabilizado todavía).
        var gasto = await cli.GetFromJsonAsync<GastoResp>($"/gastos/{contab.GastoId}");
        gasto!.Estado.Should().Be("PendienteAprobacion");
        gasto.Total.Should().Be(2420m);

        // Se abrió la solicitud de aprobación para ese gasto.
        var solicitud = (await cli.GetFromJsonAsync<List<SolicitudResp>>("/aprobaciones/solicitudes?estado=Pendiente"))!
            .Single(s => s.TipoDocumento == "Gasto" && s.DocumentoId == contab.GastoId!.Value);
        solicitud.Estado.Should().Be("Pendiente");
    }

    [Fact]
    public async Task Contabilizar_bajo_umbral_registra_el_gasto_normalmente()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await cli.PutAsJsonAsync("/aprobaciones/reglas", new { TipoDocumento = "Gasto", UmbralImporte = 5000m, Activa = true });

        var recibida = await (await cli.PostAsJsonAsync("/recepcion/facturas", new
        {
            NombreArchivo = "factura.pdf",
            ContenidoBase64 = PdfDemo(),
            TipoContenido = "application/pdf",
        })).Content.ReadFromJsonAsync<RecibidaResp>();

        await cli.PostAsJsonAsync($"/recepcion/facturas/{recibida!.Id}/validar", new
        {
            BaseImponible = 100m,
            FechaFactura = "2026-08-01",
            ProveedorTexto = "Papelería SL",
            NumeroFactura = "P-2026-1",
            CodigoIva = "IVA21",
            PorcentajeIrpf = 0m,
        });

        var contab = await (await cli.PostAsync($"/recepcion/facturas/{recibida.Id}/contabilizar", null))
            .Content.ReadFromJsonAsync<RecibidaResp>();
        var gasto = await cli.GetFromJsonAsync<GastoResp>($"/gastos/{contab!.GastoId}");
        gasto!.Estado.Should().Be("Registrado");
    }
}
