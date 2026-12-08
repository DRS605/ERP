using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Pruebas del maestro de cuentas bancarias de la empresa (alias, IBAN, predeterminada).</summary>
public sealed class CuentasBancariasEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public CuentasBancariasEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record CuentaResp(Guid Id, string Alias, string Iban, string? Banco, bool Predeterminada, bool Activa);

    [Fact]
    public async Task La_primera_cuenta_es_predeterminada_y_el_iban_se_normaliza()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var creada = await (await cliente.PostAsJsonAsync("/tesoreria/cuentas-bancarias", new
        {
            Alias = "Cuenta principal", Iban = "es91 2100 0418 4502 0005 1332", Banco = "CaixaBank",
        })).Content.ReadFromJsonAsync<CuentaResp>();

        creada!.Predeterminada.Should().BeTrue();              // la primera es predeterminada
        creada.Iban.Should().Be("ES9121000418450200051332");  // sin espacios y en mayúsculas
    }

    [Fact]
    public async Task Marcar_otra_como_predeterminada_desmarca_la_anterior()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await cliente.PostAsJsonAsync("/tesoreria/cuentas-bancarias", new { Alias = "A", Iban = "ES9121000418450200051332" });
        var segunda = await (await cliente.PostAsJsonAsync("/tesoreria/cuentas-bancarias", new { Alias = "B", Iban = "ES7620770024003102575766" })).Content.ReadFromJsonAsync<CuentaResp>();

        (await cliente.PostAsync(new Uri($"/tesoreria/cuentas-bancarias/{segunda!.Id}/predeterminada", UriKind.Relative), null))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        var lista = await cliente.GetFromJsonAsync<List<CuentaResp>>("/tesoreria/cuentas-bancarias");
        lista!.Single(c => c.Id == segunda.Id).Predeterminada.Should().BeTrue();
        lista.Count(c => c.Predeterminada).Should().Be(1);   // solo una predeterminada
    }

    [Fact]
    public async Task No_admite_un_iban_con_formato_invalido()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await cliente.PostAsJsonAsync("/tesoreria/cuentas-bancarias", new { Alias = "Mala", Iban = "esto-no-es-un-iban" }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
}
