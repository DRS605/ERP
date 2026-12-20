using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Pruebas de las colecciones 1:N de un sujeto: direcciones, contactos y cuentas bancarias.</summary>
public sealed class ContactabilidadSujetoEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public ContactabilidadSujetoEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdDto(Guid Id);
    private sealed record DireccionDto(Guid Id, string Uso, string? Nombre, string Poblacion, bool Predeterminada);
    private sealed record ContactoDto(Guid Id, string Nombre, string? Cargo, string? Email, bool Principal);
    private sealed record CuentaDto(Guid Id, string Iban, string? Bic, bool PredeterminadaCobros, bool PredeterminadaPagos);

    private async Task<Guid> SujetoAsync(HttpClient cli, string nif)
    {
        var s = await (await cli.PostAsJsonAsync("/sujetos", new { Tipo = "Juridica", TipoIdentificador = "Nif", Identificador = nif, Nombre = "Sujeto " + nif })).Content.ReadFromJsonAsync<IdDto>();
        return s!.Id;
    }

    [Fact]
    public async Task Direcciones_crear_listar_editar_borrar()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var sid = await SujetoAsync(cli, "B10000001");

        var crear = await cli.PostAsJsonAsync($"/sujetos/{sid}/direcciones", new { Uso = "Envio", Nombre = "Almacén", Calle = "C/ Mayor 1", CodigoPostal = "44600", Poblacion = "Alcañiz", Provincia = "Teruel", Predeterminada = true });
        crear.StatusCode.Should().Be(HttpStatusCode.OK);
        var d = await crear.Content.ReadFromJsonAsync<DireccionDto>();
        d!.Uso.Should().Be("Envio");

        var lista = await cli.GetFromJsonAsync<List<DireccionDto>>($"/sujetos/{sid}/direcciones");
        lista!.Should().ContainSingle(x => x.Id == d.Id);

        var editar = await cli.PutAsJsonAsync($"/sujetos/direcciones/{d.Id}", new { Uso = "Fiscal", Nombre = "Sede", Calle = "C/ Nueva 2", CodigoPostal = "44600", Poblacion = "Alcañiz", Provincia = "Teruel", Predeterminada = false });
        editar.StatusCode.Should().Be(HttpStatusCode.OK);

        var borrar = await cli.DeleteAsync(new Uri($"/sujetos/direcciones/{d.Id}", UriKind.Relative));
        borrar.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await cli.GetFromJsonAsync<List<DireccionDto>>($"/sujetos/{sid}/direcciones"))!.Should().BeEmpty();
    }

    [Fact]
    public async Task Contactos_crear_y_listar()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var sid = await SujetoAsync(cli, "B10000002");

        await cli.PostAsJsonAsync($"/sujetos/{sid}/contactos", new { Nombre = "Ana García", Cargo = "Compras", Telefono = "978111222", Email = "ana@cliente.es", Principal = true });
        var lista = await cli.GetFromJsonAsync<List<ContactoDto>>($"/sujetos/{sid}/contactos");
        lista!.Should().ContainSingle(c => c.Nombre == "Ana García" && c.Principal);
    }

    [Fact]
    public async Task Cuentas_bancarias_normalizan_iban()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var sid = await SujetoAsync(cli, "B10000003");

        var crear = await cli.PostAsJsonAsync($"/sujetos/{sid}/cuentas-bancarias", new { Iban = "es91 2100 0418 4502 0005 1332", Bic = "CAIXESBBXXX", PredeterminadaCobros = true });
        var c = await crear.Content.ReadFromJsonAsync<CuentaDto>();
        c!.Iban.Should().Be("ES9121000418450200051332");
        c.PredeterminadaCobros.Should().BeTrue();
        c.PredeterminadaPagos.Should().BeTrue("es la única cuenta: vale para los dos usos");
    }

    [Fact]
    public async Task Cuenta_con_iban_invalido_devuelve_400()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var sid = await SujetoAsync(cli, "B10000004");
        var r = await cli.PostAsJsonAsync($"/sujetos/{sid}/cuentas-bancarias", new { Iban = "ES1" });
        r.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Contacto_en_sujeto_inexistente_devuelve_404()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var r = await cli.PostAsJsonAsync($"/sujetos/{Guid.NewGuid()}/contactos", new { Nombre = "X" });
        r.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
