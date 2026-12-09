using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Pruebas de integración de la distinción <b>acreedor / proveedor</b>: un acreedor usa la raíz contable
/// 410 (prestaciones de servicios) en vez de la 400 de los proveedores de la actividad.
/// </summary>
public sealed class AcreedorEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public AcreedorEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record ProveedorResp(Guid Id, string Nombre, bool EsAcreedor);
    private sealed record SubcuentaResp(string Tipo, string CuentaCodigo);

    [Fact]
    public async Task Un_proveedor_puede_crearse_como_acreedor()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var acreedor = await (await cli.PostAsJsonAsync("/proveedores", new { Nombre = "Gestoría", EsAcreedor = true })).Content.ReadFromJsonAsync<ProveedorResp>();
        var proveedor = await (await cli.PostAsJsonAsync("/proveedores", new { Nombre = "Mayorista" })).Content.ReadFromJsonAsync<ProveedorResp>();

        acreedor!.EsAcreedor.Should().BeTrue();
        proveedor!.EsAcreedor.Should().BeFalse();
    }

    [Fact]
    public async Task La_cuenta_siguiente_de_un_acreedor_cuelga_de_la_410()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var acreedor = await cli.GetFromJsonAsync<SubcuentaResp>("/contabilidad/subcuenta-siguiente?tipo=Acreedor");
        var proveedor = await cli.GetFromJsonAsync<SubcuentaResp>("/contabilidad/subcuenta-siguiente?tipo=Proveedor");

        acreedor!.CuentaCodigo.Should().StartWith("410");
        proveedor!.CuentaCodigo.Should().StartWith("400");
    }
}
