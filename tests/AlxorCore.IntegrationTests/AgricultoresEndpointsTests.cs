using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Pruebas de integración del maestro de <b>agricultores/socios</b>: alta con código autonumerado,
/// condición de socio, validaciones, edición/baja y búsqueda.
/// </summary>
public sealed class AgricultoresEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public AgricultoresEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record AgricultorResp(
        Guid Id, string Nombre, string? Codigo, string? NifFiscal, decimal PorcentajeIrpfDefecto,
        string? Iban, bool EsSocio, string? NumeroSocio, DateOnly? FechaAlta, bool Activo);

    private sealed record Pagina(List<AgricultorResp> Elementos, int Total);

    [Fact]
    public async Task Crea_un_agricultor_con_codigo_autonumerado_y_lo_lista()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var crear = await cli.PostAsJsonAsync("/agricultores", new { Nombre = "Finca El Olivar", NifFiscal = "12345678Z", PorcentajeIrpfDefecto = 2m });
        crear.StatusCode.Should().Be(HttpStatusCode.Created);
        var creado = await crear.Content.ReadFromJsonAsync<AgricultorResp>();
        creado!.Codigo.Should().NotBeNullOrWhiteSpace();

        var lista = await cli.GetFromJsonAsync<List<AgricultorResp>>("/agricultores");
        lista!.Should().ContainSingle(a => a.Nombre == "Finca El Olivar" && a.PorcentajeIrpfDefecto == 2m && a.Activo);
    }

    [Fact]
    public async Task Da_de_alta_un_socio_con_numero_de_socio()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var crear = await cli.PostAsJsonAsync("/agricultores", new { Nombre = "Socio Pepe", PorcentajeIrpfDefecto = 0m, EsSocio = true, NumeroSocio = "S-0007" });
        var creado = await crear.Content.ReadFromJsonAsync<AgricultorResp>();

        creado!.EsSocio.Should().BeTrue();
        creado.NumeroSocio.Should().Be("S-0007");
    }

    [Fact]
    public async Task Rechaza_un_irpf_fuera_de_rango()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var r = await cli.PostAsJsonAsync("/agricultores", new { Nombre = "Mal IRPF", PorcentajeIrpfDefecto = 150m });

        r.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task No_admite_codigo_duplicado()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await cli.PostAsJsonAsync("/agricultores", new { Nombre = "Uno", Codigo = "500", PorcentajeIrpfDefecto = 0m });

        var dup = await cli.PostAsJsonAsync("/agricultores", new { Nombre = "Otro", Codigo = "500", PorcentajeIrpfDefecto = 0m });

        dup.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Edita_desactiva_y_borra_un_agricultor()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var id = (await (await cli.PostAsJsonAsync("/agricultores", new { Nombre = "Temporal", PorcentajeIrpfDefecto = 1m })).Content.ReadFromJsonAsync<AgricultorResp>())!.Id;

        var editar = await cli.PutAsJsonAsync($"/agricultores/{id}", new { Nombre = "Definitivo", PorcentajeIrpfDefecto = 2m, EsSocio = true, NumeroSocio = "S-1", Activo = false });
        editar.StatusCode.Should().Be(HttpStatusCode.OK);
        var actualizado = await editar.Content.ReadFromJsonAsync<AgricultorResp>();
        actualizado!.Nombre.Should().Be("Definitivo");
        actualizado.Activo.Should().BeFalse();

        var activos = await cli.GetFromJsonAsync<List<AgricultorResp>>("/agricultores");
        activos!.Should().NotContain(a => a.Id == id);

        var borrar = await cli.DeleteAsync(new Uri($"/agricultores/{id}", UriKind.Relative));
        borrar.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Busca_por_texto_en_nombre_y_numero_de_socio()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await cli.PostAsJsonAsync("/agricultores", new { Nombre = "Cooperativa Norte", PorcentajeIrpfDefecto = 0m, EsSocio = true, NumeroSocio = "NORTE-9" });

        var porNombre = await cli.GetFromJsonAsync<Pagina>("/agricultores/buscar?texto=Cooperativa");
        porNombre!.Elementos.Should().Contain(a => a.Nombre == "Cooperativa Norte");

        var porSocio = await cli.GetFromJsonAsync<Pagina>("/agricultores/buscar?texto=NORTE-9");
        porSocio!.Elementos.Should().Contain(a => a.NumeroSocio == "NORTE-9");
    }
}
