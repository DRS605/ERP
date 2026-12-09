using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Pruebas de los tipos impositivos: versiones por fecha/centro y resolución del vigente.</summary>
public sealed class TiposImpositivosEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public TiposImpositivosEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record TipoIvaResp(Guid Id, string Codigo);
    private sealed record ImpositivoResp(Guid Id, Guid TipoIvaId, DateOnly FechaAplicacion, decimal PorcentajeIva, string Territorio, string Regimen, string Libro, bool EsDeducible);
    private sealed record VigenteResp(decimal PorcentajeIva, decimal PorcentajeRecargo, string Territorio, string Regimen, string Libro, bool EsDeducible);

    private static async Task<Guid> IdTipoIvaAsync(HttpClient cli, string codigo)
    {
        var tipos = await cli.GetFromJsonAsync<List<TipoIvaResp>>("/tipos-iva");
        return tipos!.Single(t => t.Codigo == codigo).Id;
    }

    private static object Linea(string fecha, decimal pct, string? territorio = "Peninsular") => new
    {
        CentroId = (Guid?)null,
        FechaAplicacion = fecha,
        Orden = 1,
        PorcentajeIva = pct,
        PorcentajeRecargo = 0m,
        Territorio = territorio,
        Regimen = "General",
        Libro = "Repercutido",
        EsDeducible = true,
    };

    [Fact]
    public async Task Resuelve_el_porcentaje_vigente_segun_la_fecha_de_operacion()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var ivaId = await IdTipoIvaAsync(cli, "IVA21");

        await cli.PostAsJsonAsync($"/tipos-iva/{ivaId}/impositivos", Linea("2010-07-01", 18m));
        await cli.PostAsJsonAsync($"/tipos-iva/{ivaId}/impositivos", Linea("2012-09-01", 21m));

        var lista = await cli.GetFromJsonAsync<List<ImpositivoResp>>($"/tipos-iva/{ivaId}/impositivos");
        lista!.Count.Should().Be(2);

        var antiguo = await cli.GetFromJsonAsync<VigenteResp>($"/tipos-iva/{ivaId}/impositivos/vigente?fecha=2012-01-15");
        antiguo!.PorcentajeIva.Should().Be(18m);

        var actual = await cli.GetFromJsonAsync<VigenteResp>($"/tipos-iva/{ivaId}/impositivos/vigente?fecha=2024-01-01");
        actual!.PorcentajeIva.Should().Be(21m);
    }

    [Fact]
    public async Task Sin_tipo_anterior_a_la_fecha_devuelve_404()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var ivaId = await IdTipoIvaAsync(cli, "IVA10");
        await cli.PostAsJsonAsync($"/tipos-iva/{ivaId}/impositivos", Linea("2012-09-01", 10m));

        var r = await cli.GetAsync(new Uri($"/tipos-iva/{ivaId}/impositivos/vigente?fecha=2010-01-01", UriKind.Relative));
        r.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Alta_edicion_y_borrado_de_un_tipo_impositivo()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var ivaId = await IdTipoIvaAsync(cli, "IVA4");

        var crear = await cli.PostAsJsonAsync($"/tipos-iva/{ivaId}/impositivos", Linea("2012-09-01", 4m));
        crear.StatusCode.Should().Be(HttpStatusCode.Created);
        var creado = await crear.Content.ReadFromJsonAsync<ImpositivoResp>();

        var editar = await cli.PutAsJsonAsync($"/tipos-iva/impositivos/{creado!.Id}", new
        {
            CentroId = (Guid?)null,
            FechaAplicacion = "2012-09-01",
            Orden = 1,
            PorcentajeIva = 4m,
            PorcentajeRecargo = 0.5m,
            Territorio = "Peninsular",
            Regimen = "General",
            Libro = "Repercutido",
            EsDeducible = true,
        });
        editar.StatusCode.Should().Be(HttpStatusCode.OK);

        var borrar = await cli.DeleteAsync(new Uri($"/tipos-iva/impositivos/{creado.Id}", UriKind.Relative));
        borrar.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var lista = await cli.GetFromJsonAsync<List<ImpositivoResp>>($"/tipos-iva/{ivaId}/impositivos");
        lista!.Should().BeEmpty();
    }

    [Fact]
    public async Task Rechaza_porcentaje_invalido()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var ivaId = await IdTipoIvaAsync(cli, "IVA21");
        var r = await cli.PostAsJsonAsync($"/tipos-iva/{ivaId}/impositivos", Linea("2012-09-01", 150m));
        r.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
}
