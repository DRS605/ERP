using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Pruebas de integración de los <b>campos personalizados</b>: una empresa define campos sobre sus
/// entidades (p. ej. «nº de socio» en el cliente) y guarda/lee sus valores, sin tocar código.
/// </summary>
public sealed class PersonalizacionEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public PersonalizacionEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record CampoResp(Guid Id, string Entidad, string Clave, string Etiqueta, string Tipo, bool Obligatorio, int Orden, string[] Opciones, bool Activo);
    private sealed record ValorResp(Guid Id, string Clave, string Etiqueta, string Tipo, bool Obligatorio, int Orden, string[] Opciones, string? Valor);

    private static object Campo(string entidad, string etiqueta, string tipo, bool obligatorio = false, int orden = 0, string? opciones = null) =>
        new { Entidad = entidad, Clave = (string?)null, Etiqueta = etiqueta, Tipo = tipo, Obligatorio = obligatorio, Orden = orden, Opciones = opciones };

    [Fact]
    public async Task Define_un_campo_guarda_su_valor_y_lo_lee()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var crear = await cli.PostAsJsonAsync("/personalizacion/campos", Campo("cliente", "Nº de socio", "Texto"));
        crear.StatusCode.Should().Be(HttpStatusCode.Created);
        var campo = await crear.Content.ReadFromJsonAsync<CampoResp>();
        campo!.Clave.Should().Be("n_de_socio");

        var clienteId = (await (await cli.PostAsJsonAsync("/clientes", new { Nombre = "Bodega X", NifFiscal = "B12345674" })).Content.ReadFromJsonAsync<IdResp>())!.Id;

        // Antes de guardar, el campo aparece con valor nulo.
        var antes = await cli.GetFromJsonAsync<List<ValorResp>>($"/personalizacion/valores/cliente/{clienteId}");
        antes.Should().ContainSingle(v => v.Clave == "n_de_socio" && v.Valor == null);

        // Guardar el valor.
        var guardar = await cli.PutAsJsonAsync($"/personalizacion/valores/cliente/{clienteId}", new { Valores = new Dictionary<string, string?> { ["n_de_socio"] = "1234" } });
        guardar.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var despues = await cli.GetFromJsonAsync<List<ValorResp>>($"/personalizacion/valores/cliente/{clienteId}");
        despues.Should().ContainSingle(v => v.Clave == "n_de_socio" && v.Valor == "1234");
    }

    [Fact]
    public async Task Un_campo_obligatorio_sin_valor_se_rechaza()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await cli.PostAsJsonAsync("/personalizacion/campos", Campo("cliente", "DNI responsable", "Texto", obligatorio: true));
        var clienteId = (await (await cli.PostAsJsonAsync("/clientes", new { Nombre = "Cli", NifFiscal = "B12345683" })).Content.ReadFromJsonAsync<IdResp>())!.Id;

        var guardar = await cli.PutAsJsonAsync($"/personalizacion/valores/cliente/{clienteId}", new { Valores = new Dictionary<string, string?>() });

        guardar.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Un_numero_con_texto_se_rechaza_y_una_lista_valida_su_opcion()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await cli.PostAsJsonAsync("/personalizacion/campos", Campo("articulo", "Peso neto", "Numero"));
        await cli.PostAsJsonAsync("/personalizacion/campos", Campo("articulo", "Calibre", "Lista", opciones: "Grande\nMediano\nPequeño"));
        var articuloId = (await (await cli.PostAsJsonAsync("/productos", new { Nombre = "Naranjas", PrecioUnitario = 2m, Tipo = "Bien", CodigoIva = "IVA21" })).Content.ReadFromJsonAsync<IdResp>())!.Id;

        var malNumero = await cli.PutAsJsonAsync($"/personalizacion/valores/articulo/{articuloId}", new { Valores = new Dictionary<string, string?> { ["peso_neto"] = "abc" } });
        malNumero.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var malOpcion = await cli.PutAsJsonAsync($"/personalizacion/valores/articulo/{articuloId}", new { Valores = new Dictionary<string, string?> { ["calibre"] = "Enorme" } });
        malOpcion.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var bien = await cli.PutAsJsonAsync($"/personalizacion/valores/articulo/{articuloId}", new { Valores = new Dictionary<string, string?> { ["peso_neto"] = "12,5", ["calibre"] = "Mediano" } });
        bien.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task No_se_pueden_duplicar_claves_en_la_misma_entidad()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var uno = await cli.PostAsJsonAsync("/personalizacion/campos", Campo("cliente", "Zona", "Texto"));
        uno.StatusCode.Should().Be(HttpStatusCode.Created);

        var dos = await cli.PostAsJsonAsync("/personalizacion/campos", Campo("cliente", "Zona", "Texto"));
        dos.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Los_campos_estan_aislados_por_empresa()
    {
        var (empresaA, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await empresaA.PostAsJsonAsync("/personalizacion/campos", Campo("cliente", "Secreto A", "Texto"));

        var (empresaB, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var camposB = await empresaB.GetFromJsonAsync<List<CampoResp>>("/personalizacion/campos?entidad=cliente");

        camposB.Should().NotContain(c => c.Clave == "secreto_a");
    }

    [Fact]
    public async Task Borrar_un_campo_elimina_tambien_sus_valores()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var campo = await (await cli.PostAsJsonAsync("/personalizacion/campos", Campo("cliente", "Zona", "Texto"))).Content.ReadFromJsonAsync<CampoResp>();
        var clienteId = (await (await cli.PostAsJsonAsync("/clientes", new { Nombre = "Cli", NifFiscal = "B12345692" })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        await cli.PutAsJsonAsync($"/personalizacion/valores/cliente/{clienteId}", new { Valores = new Dictionary<string, string?> { ["zona"] = "Norte" } });

        var borrar = await cli.DeleteAsync(new Uri($"/personalizacion/campos/{campo!.Id}", UriKind.Relative));
        borrar.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var despues = await cli.GetFromJsonAsync<List<ValorResp>>($"/personalizacion/valores/cliente/{clienteId}");
        despues.Should().BeEmpty();
    }

    [Fact]
    public async Task Lista_las_entidades_personalizables()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var entidades = await cli.GetFromJsonAsync<List<Dictionary<string, string>>>("/personalizacion/entidades");

        entidades.Should().NotBeNull();
        entidades!.Should().Contain(e => e["clave"] == "cliente");
        entidades.Should().Contain(e => e["clave"] == "articulo");
    }
}
