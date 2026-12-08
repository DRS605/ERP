using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// La cartera inicial (cobros de apertura) también se puede domiciliar: una partida vinculada a un
/// cliente con IBAN y mandato entra en la remesa de adeudos SEPA como una factura más.
/// </summary>
public sealed class CarteraRemesaSepaTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public CarteraRemesaSepaTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record RemesaResp(string FicheroXml, string NombreArchivo, int NumeroAdeudos, decimal Total, List<string> Omitidas);

    [Fact]
    public async Task Una_partida_de_cartera_de_cliente_con_mandato_entra_en_la_remesa()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await cliente.PutAsJsonAsync("/empresas/actual/cobro", new { Iban = "ES9121000418450200051332", IdentificadorAcreedor = "ES12345M1234567890" });

        var clienteId = (await (await cliente.PostAsJsonAsync("/clientes", new
        {
            Nombre = "Cliente Domiciliado SL",
            NifFiscal = "B12345674",
            Iban = "ES7620770024003102575766",
            MandatoReferencia = "MND-APERTURA",
            MandatoFecha = "2025-01-10",
        })).Content.ReadFromJsonAsync<IdResp>())!.Id;

        var partidaId = (await (await cliente.PostAsJsonAsync("/cartera-inicial", new
        {
            Sentido = "Cobro",
            TerceroId = clienteId,
            TerceroNombre = "Cliente Domiciliado SL",
            Referencia = "F-2025/0199",
            Importe = 200m,
            FechaEmision = "2025-12-01",
            Vencimiento = "2026-02-01",
        })).Content.ReadFromJsonAsync<IdResp>())!.Id;

        var resp = await cliente.PostAsJsonAsync("/tesoreria/remesa", new { CarteraIds = new[] { partidaId } });

        var remesa = await resp.Content.ReadFromJsonAsync<RemesaResp>();
        remesa!.NumeroAdeudos.Should().Be(1);
        remesa.Total.Should().Be(200m);
        remesa.FicheroXml.Should().Contain("pain.008.001.02");
        remesa.FicheroXml.Should().Contain("ES7620770024003102575766"); // IBAN del deudor
        remesa.FicheroXml.Should().Contain("MND-APERTURA");              // mandato
        remesa.FicheroXml.Should().Contain("F-2025/0199");               // referencia de la partida
        remesa.FicheroXml.Should().Contain("200.00");
    }
}
