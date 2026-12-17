using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Almacén compartible de grupo (modelo híbrido): un almacén puede ser privado de su empresa o
/// compartido con todo el grupo. Si es compartido, las empresas hermanas lo ven y pueden operar en él;
/// si es privado, solo lo ve su empresa. (El stock sigue siendo por empresa, como el catálogo.)
/// </summary>
public sealed class AlmacenCompartidoTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public AlmacenCompartidoTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record GrupoResp(Guid Id);
    private sealed record EmpresaResp(Guid Id);
    private sealed record SeleccionResp(string Token);
    private sealed record AlmacenResp(Guid Id, string Codigo, string Nombre, bool Activo, bool EsCompartido);

    private static async Task SeleccionarAsync(HttpClient cli, Guid empresaId)
    {
        var sel = await (await cli.PostAsync(new Uri($"/empresas/{empresaId}/seleccionar", UriKind.Relative), null))
            .Content.ReadFromJsonAsync<SeleccionResp>();
        cli.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", sel!.Token);
    }

    private static async Task<List<AlmacenResp>> AlmacenesAsync(HttpClient cli) =>
        (await cli.GetFromJsonAsync<List<AlmacenResp>>("/inventario/almacenes"))!;

    [Fact]
    public async Task El_almacen_compartido_se_ve_desde_otra_empresa_del_grupo_y_el_privado_no()
    {
        // Empresa A crea un almacén compartido y otro privado.
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var grupo = (await cli.GetFromJsonAsync<GrupoResp>("/grupos/actual"))!.Id;

        var compartido = (await (await cli.PostAsJsonAsync("/inventario/almacenes",
            new { Codigo = "COMUN", Nombre = "Almacén común", EsCompartido = true }))
            .Content.ReadFromJsonAsync<AlmacenResp>())!;
        compartido.EsCompartido.Should().BeTrue();

        var privado = (await (await cli.PostAsJsonAsync("/inventario/almacenes",
            new { Codigo = "PRIV-A", Nombre = "Almacén privado de A" }))
            .Content.ReadFromJsonAsync<AlmacenResp>())!;
        privado.EsCompartido.Should().BeFalse();

        // Empresa B en el MISMO grupo.
        var empresaB = (await (await cli.PostAsJsonAsync("/empresas", new { Nif = Ayudas.GenerarNif(), RazonSocial = "Empresa B SL", GrupoId = grupo }))
            .Content.ReadFromJsonAsync<EmpresaResp>())!.Id;
        await SeleccionarAsync(cli, empresaB);

        // B ve el compartido, no el privado de A.
        var idsB = (await AlmacenesAsync(cli)).Select(a => a.Id).ToList();
        idsB.Should().Contain(compartido.Id);
        idsB.Should().NotContain(privado.Id);

        // B puede crear ubicaciones en el almacén compartido.
        var ubi = await cli.PostAsJsonAsync("/inventario/ubicaciones", new { AlmacenId = compartido.Id, Codigo = "B-1", Nombre = "Zona B" });
        ubi.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Compartir_un_almacen_privado_lo_hace_visible_a_la_empresa_hermana()
    {
        var (cli, empresaA) = await Ayudas.ConEmpresaAsync(_fabrica);
        var grupo = (await cli.GetFromJsonAsync<GrupoResp>("/grupos/actual"))!.Id;

        var alm = (await (await cli.PostAsJsonAsync("/inventario/almacenes",
            new { Codigo = "MOV", Nombre = "Almacén a compartir" }))
            .Content.ReadFromJsonAsync<AlmacenResp>())!;

        var empresaB = (await (await cli.PostAsJsonAsync("/empresas", new { Nif = Ayudas.GenerarNif(), RazonSocial = "Empresa C SL", GrupoId = grupo }))
            .Content.ReadFromJsonAsync<EmpresaResp>())!.Id;

        // Aún privado: B no lo ve.
        await SeleccionarAsync(cli, empresaB);
        (await AlmacenesAsync(cli)).Select(a => a.Id).Should().NotContain(alm.Id);

        // A lo comparte.
        await SeleccionarAsync(cli, empresaA);
        var r = await cli.PutAsJsonAsync($"/inventario/almacenes/{alm.Id}/compartir", new { Compartido = true });
        r.StatusCode.Should().Be(HttpStatusCode.OK);

        // Ahora B sí lo ve.
        await SeleccionarAsync(cli, empresaB);
        (await AlmacenesAsync(cli)).Select(a => a.Id).Should().Contain(alm.Id);
    }
}
