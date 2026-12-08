using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Pruebas de integración de los <b>módulos activables</b> por empresa: el plan fija la base y cada
/// empresa puede forzar módulos encendidos o apagados por encima del plan.
/// </summary>
public sealed class ModulosEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public ModulosEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record ModuloResp(string Clave, string Nombre, string Grupo, int PlanMinimo, bool Nucleo, bool IncluidoEnPlan, bool Activo, bool Personalizado);

    private static Task<List<string>?> ActivosAsync(HttpClient cli) =>
        cli.GetFromJsonAsync<List<string>>("/modulos/activos");

    [Fact]
    public async Task Por_defecto_los_modulos_activos_siguen_el_plan()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica); // plan Pyme (nivel 2) por defecto

        var activos = await ActivosAsync(cli);

        activos.Should().Contain("inicio").And.Contain("facturas").And.Contain("ajustes");
        activos.Should().Contain("inventario").And.Contain("contabilidad"); // plan 2 (Pyme)
        activos.Should().NotContain("produccion");                          // plan 3 (Empresa)
    }

    [Fact]
    public async Task Se_puede_forzar_un_modulo_por_encima_del_plan()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var r = await cli.PutAsJsonAsync("/modulos/produccion", new { Activo = true }); // plan 3, por encima de Pyme
        r.StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await ActivosAsync(cli)).Should().Contain("produccion");
    }

    [Fact]
    public async Task Se_puede_apagar_un_modulo_incluido_en_el_plan()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        await cli.PutAsJsonAsync("/modulos/facturas", new { Activo = false });

        (await ActivosAsync(cli)).Should().NotContain("facturas");
    }

    [Fact]
    public async Task Un_modulo_nucleo_no_se_puede_apagar()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var r = await cli.PutAsJsonAsync("/modulos/ajustes", new { Activo = false });

        r.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Restaurar_al_plan_quita_el_override()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await cli.PutAsJsonAsync("/modulos/produccion", new { Activo = true });
        (await ActivosAsync(cli)).Should().Contain("produccion");

        await cli.PutAsJsonAsync("/modulos/produccion", new { Activo = (bool?)null });

        (await ActivosAsync(cli)).Should().NotContain("produccion"); // vuelve a mandar el plan
    }

    [Fact]
    public async Task Un_modulo_desconocido_da_404()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var r = await cli.PutAsJsonAsync("/modulos/inventado", new { Activo = true });

        r.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task La_lista_marca_los_modulos_personalizados()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await cli.PutAsJsonAsync("/modulos/produccion", new { Activo = true });

        var ms = await cli.GetFromJsonAsync<List<ModuloResp>>("/modulos");

        ms!.Single(m => m.Clave == "produccion").Personalizado.Should().BeTrue();
        ms.Single(m => m.Clave == "produccion").Activo.Should().BeTrue();
        ms.Single(m => m.Clave == "facturas").Personalizado.Should().BeFalse();
    }

    [Fact]
    public async Task Los_overrides_estan_aislados_por_empresa()
    {
        var (empresaA, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await empresaA.PutAsJsonAsync("/modulos/produccion", new { Activo = true }); // plan 3, apagado por defecto

        var (empresaB, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        (await ActivosAsync(empresaB)).Should().NotContain("produccion");
    }
}
