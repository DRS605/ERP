using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Cumplimiento: una empresa puede exigir 2FA a sus usuarios; quien no lo tenga no puede entrar.</summary>
public sealed class ExigirDobleFactorTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public ExigirDobleFactorTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record EmpresaResp(Guid Id, bool ExigirDobleFactor);

    [Fact]
    public async Task Si_la_empresa_exige_2fa_un_usuario_sin_2fa_no_puede_seleccionarla()
    {
        // El propietario entra (sin 2FA) y activa la política de exigir 2FA en su empresa.
        var (cliente, empresaId) = await Ayudas.ConEmpresaAsync(_fabrica);

        (await cliente.PutAsJsonAsync("/empresas/actual/exigir-2fa", new { Exigir = true })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await cliente.GetFromJsonAsync<EmpresaResp>("/empresas/actual"))!.ExigirDobleFactor.Should().BeTrue();

        // Ahora, como no tiene 2FA activo, no puede volver a seleccionar la empresa: la política lo bloquea.
        var bloqueado = await cliente.PostAsync($"/empresas/{empresaId}/seleccionar", null);
        bloqueado.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // Al quitar la exigencia, vuelve a poder entrar.
        (await cliente.PutAsJsonAsync("/empresas/actual/exigir-2fa", new { Exigir = false })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await cliente.PostAsync($"/empresas/{empresaId}/seleccionar", null)).StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
