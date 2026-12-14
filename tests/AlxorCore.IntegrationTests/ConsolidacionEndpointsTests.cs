using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Pruebas de integración de la <b>consolidación de grupo</b>: dos sociedades del mismo grupo,
/// cada una con sus ventas y gastos, deben sumarse en el cuadro de mando consolidado.
/// </summary>
public sealed class ConsolidacionEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public ConsolidacionEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record EmpresaResp(Guid Id);
    private sealed record SeleccionResp(string Token, Guid EmpresaId);
    private sealed record GrupoResp(Guid Id);
    private sealed record SociedadResp(Guid EmpresaId, string Sociedad, decimal Ventas, decimal Gastos, decimal Resultado, decimal Tesoreria);
    private sealed record ConsolidadoResp(int Ejercicio, int SociedadesGrupo, int SociedadesVisibles, decimal Ventas, decimal Gastos, decimal Resultado, decimal Tesoreria, List<SociedadResp> Sociedades);

    private static async Task SeleccionarAsync(HttpClient cli, Guid empresaId)
    {
        var sel = await cli.PostAsync(new Uri($"/empresas/{empresaId}/seleccionar", UriKind.Relative), content: null);
        var alcance = await sel.Content.ReadFromJsonAsync<SeleccionResp>();
        cli.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", alcance!.Token);
    }

    private static async Task FacturaYGastoAsync(HttpClient cli, Guid clienteId, decimal baseVenta, decimal baseGasto)
    {
        var f = await cli.PostAsJsonAsync("/facturas", new
        {
            ClienteId = clienteId,
            Lineas = new[] { new { Cantidad = 1m, Descripcion = "Servicio", PrecioUnitario = baseVenta, CodigoIva = "IVA21" } },
        });
        f.StatusCode.Should().Be(HttpStatusCode.Created);

        var g = await cli.PostAsJsonAsync("/gastos", new { Concepto = "Gasto", BaseImponible = baseGasto, CodigoIva = "IVA21" });
        g.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Consolida_dos_sociedades_del_mismo_grupo()
    {
        var (cli, empresa1) = await Ayudas.ConEmpresaAsync(_fabrica);

        // Grupo activo (holding) de la primera sociedad.
        var grupo = (await cli.GetFromJsonAsync<GrupoResp>("/grupos/actual"))!.Id;

        // Cliente compartido del grupo + movimientos de la sociedad 1 (venta 300, gasto 100).
        var clienteId = (await (await cli.PostAsJsonAsync("/clientes", new { Nombre = "Cliente Grupo", NifFiscal = "B12345674" })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        await FacturaYGastoAsync(cli, clienteId, baseVenta: 300m, baseGasto: 100m);

        // Segunda sociedad en el MISMO grupo.
        var crear2 = await cli.PostAsJsonAsync("/empresas", new { Nif = Ayudas.GenerarNif(), RazonSocial = "Filial Dos SL", GrupoId = grupo });
        crear2.StatusCode.Should().Be(HttpStatusCode.Created);
        var empresa2 = (await crear2.Content.ReadFromJsonAsync<EmpresaResp>())!.Id;

        // Movimientos de la sociedad 2 (venta 500, gasto 200).
        await SeleccionarAsync(cli, empresa2);
        await FacturaYGastoAsync(cli, clienteId, baseVenta: 500m, baseGasto: 200m);

        // Consolidado del grupo.
        var anio = DateTime.UtcNow.Year;
        var c = await cli.GetFromJsonAsync<ConsolidadoResp>($"/grupo/consolidado?ejercicio={anio}");

        c!.SociedadesGrupo.Should().Be(2);
        c.SociedadesVisibles.Should().Be(2);
        c.Ventas.Should().Be(800m);   // 300 + 500
        c.Gastos.Should().Be(300m);   // 100 + 200
        c.Resultado.Should().Be(500m);
        c.Sociedades.Should().HaveCount(2);
        c.Sociedades.Sum(s => s.Ventas).Should().Be(800m);
        c.Sociedades.Should().Contain(s => s.EmpresaId == empresa1 && s.Ventas == 300m);
        c.Sociedades.Should().Contain(s => s.EmpresaId == empresa2 && s.Ventas == 500m);
    }
}
