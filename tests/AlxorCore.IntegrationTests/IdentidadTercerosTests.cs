using System.Net;
using System.Net.Http.Json;
using AlxorCore.Terceros.Infraestructura.Persistencia.Migraciones;
using FluentAssertions;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Npgsql;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// T1 (decisión D4): el alta de un cliente, proveedor o agricultor es «sujeto + rol». El sujeto es único
/// por NIF en el grupo y lleva la razón social; cada ficha tiene su nombre comercial. El NIF se valida al
/// darlo de alta o cambiarlo. Incluye el relleno de la migración para las bases ya en uso.
/// </summary>
public sealed class IdentidadTercerosTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public IdentidadTercerosTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdDto(Guid Id);
    private sealed record FichaDto(Guid Id, string Nombre, string? Codigo, string? NifFiscal, string? NifIva, string Pais, Guid? SujetoId, string? NombreComercial, DateTimeOffset? CreadoEn);
    private sealed record SujetoDto(Guid Id, string Tipo, string TipoIdentificador, string? Identificador, string Nombre, string NombreCompleto, string PaisEmisor, bool EsCliente, bool EsProveedor);
    private sealed record RolDto(string Rol, Guid Id, string? Codigo, string Nombre, string? NombreComercial, bool Activo);
    private sealed record IdentificacionDto(bool Valido, string? Mensaje, string? TipoPersona, string? TipoIdentificador, string? Identificador, string? PaisEmisor, SujetoDto? Sujeto, List<RolDto> Roles);
    private sealed record Problema(string? Title, string? Detail, string? Codigo);
    private sealed record ErrorFila(int Fila, string Mensaje);
    private sealed record ResultadoImportacion(int Total, int Correctas, int Importadas, bool Previsualizacion, List<ErrorFila> Errores);

    private static async Task<FichaDto> CrearAsync(HttpClient c, string ruta, object cuerpo)
    {
        var r = await c.PostAsJsonAsync(ruta, cuerpo);
        r.StatusCode.Should().Be(HttpStatusCode.Created, await r.Content.ReadAsStringAsync());
        var id = (await r.Content.ReadFromJsonAsync<IdDto>())!.Id;
        return (await c.GetFromJsonAsync<FichaDto>($"{ruta}/{id}"))!;
    }

    private static async Task<FichaDto> FichaAsync(HttpClient c, string ruta, Guid id) => (await c.GetFromJsonAsync<FichaDto>($"{ruta}/{id}"))!;

    private static async Task<SujetoDto> SujetoAsync(HttpClient c, Guid id) => (await c.GetFromJsonAsync<SujetoDto>($"/sujetos/{id}"))!;

    [Fact]
    public async Task El_alta_de_un_cliente_crea_su_sujeto_con_el_NIF_normalizado()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var cliente = await CrearAsync(c, "/clientes", new { Nombre = "Frutas Turia SL", NifFiscal = "b-1234 5674", NombreComercial = "Turia Norte" });

        cliente.SujetoId.Should().NotBeNull();
        cliente.NombreComercial.Should().Be("Turia Norte");
        cliente.CreadoEn.Should().NotBeNull();
        var sujeto = await SujetoAsync(c, cliente.SujetoId!.Value);
        sujeto.Identificador.Should().Be("B12345674");
        sujeto.Tipo.Should().Be("Juridica");
        sujeto.TipoIdentificador.Should().Be("Nif");
        sujeto.NombreCompleto.Should().Be("Frutas Turia SL");
        sujeto.EsCliente.Should().BeTrue();
    }

    [Fact]
    public async Task Un_DNI_da_un_sujeto_persona_fisica()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var agricultor = await CrearAsync(c, "/agricultores", new { Nombre = "Vicente Ferrer Climent", NifFiscal = "12345678Z" });

        var sujeto = await SujetoAsync(c, agricultor.SujetoId!.Value);
        sujeto.Tipo.Should().Be("Fisica");
        sujeto.Identificador.Should().Be("12345678Z");
    }

    [Fact]
    public async Task Un_proveedor_con_el_mismo_NIF_reutiliza_el_sujeto_y_la_razon_social_se_comparte()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await CrearAsync(c, "/clientes", new { Nombre = "Frutas Turia SL", NifFiscal = "B12345674" });

        // Con el prefijo ES (NIF-IVA español) también es el mismo sujeto.
        var proveedor = await CrearAsync(c, "/proveedores", new { Nombre = "Frutas Turia Sociedad Limitada", NifFiscal = "ESB12345674", NombreComercial = "Turia compras" });

        proveedor.SujetoId.Should().Be(cliente.SujetoId);
        (await FichaAsync(c, "/clientes", cliente.Id)).Nombre.Should().Be("Frutas Turia Sociedad Limitada");
        (await SujetoAsync(c, cliente.SujetoId!.Value)).NombreCompleto.Should().Be("Frutas Turia Sociedad Limitada");

        var roles = await c.GetFromJsonAsync<List<RolDto>>($"/sujetos/{cliente.SujetoId}/roles");
        roles!.Select(r => r.Rol).Should().BeEquivalentTo(["cliente", "proveedor"]);
        roles.Single(r => r.Rol == "proveedor").NombreComercial.Should().Be("Turia compras");
    }

    [Fact]
    public async Task Renombrar_una_ficha_renombra_las_demas_del_mismo_NIF_sin_tocar_su_nombre_comercial()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await CrearAsync(c, "/clientes", new { Nombre = "Frutas Turia SL", NifFiscal = "B12345674", NombreComercial = "Plataforma Norte" });
        var proveedor = await CrearAsync(c, "/proveedores", new { Nombre = "Frutas Turia SL", NifFiscal = "B12345674" });

        var put = await c.PutAsJsonAsync($"/proveedores/{proveedor.Id}", new { Nombre = "Frutas del Turia SA" });
        put.StatusCode.Should().Be(HttpStatusCode.OK, await put.Content.ReadAsStringAsync());

        var clienteDespues = await FichaAsync(c, "/clientes", cliente.Id);
        clienteDespues.Nombre.Should().Be("Frutas del Turia SA");
        clienteDespues.NombreComercial.Should().Be("Plataforma Norte");
    }

    [Fact]
    public async Task Dos_clientes_pueden_compartir_NIF_y_se_distinguen_por_el_nombre_comercial()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var norte = await CrearAsync(c, "/clientes", new { Nombre = "Mercados Levante SA", NifFiscal = "A58818501", NombreComercial = "Plataforma Norte" });
        var sur = await CrearAsync(c, "/clientes", new { Nombre = "Mercados Levante SA", NifFiscal = "A58818501", NombreComercial = "Plataforma Sur" });

        sur.SujetoId.Should().Be(norte.SujetoId);
        sur.Codigo.Should().NotBe(norte.Codigo);
        var roles = await c.GetFromJsonAsync<List<RolDto>>($"/sujetos/{norte.SujetoId}/roles");
        roles!.Select(r => r.NombreComercial).Should().BeEquivalentTo(["Plataforma Norte", "Plataforma Sur"]);
    }

    [Fact]
    public async Task Corregir_el_NIF_de_una_ficha_corrige_su_sujeto()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await CrearAsync(c, "/clientes", new { Nombre = "Ana García López", NifFiscal = "12345678Z" });

        var put = await c.PutAsJsonAsync($"/clientes/{cliente.Id}", new { NifFiscal = "X1234567L" });
        put.StatusCode.Should().Be(HttpStatusCode.OK, await put.Content.ReadAsStringAsync());

        var despues = await FichaAsync(c, "/clientes", cliente.Id);
        despues.SujetoId.Should().Be(cliente.SujetoId);
        var sujeto = await SujetoAsync(c, despues.SujetoId!.Value);
        sujeto.Identificador.Should().Be("X1234567L");
        sujeto.TipoIdentificador.Should().Be("Nie");
    }

    [Fact]
    public async Task Cambiar_a_un_NIF_que_ya_existe_lleva_la_ficha_al_sujeto_de_ese_NIF()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var proveedor = await CrearAsync(c, "/proveedores", new { Nombre = "Talleres Ebro SA", NifFiscal = "A58818501" });
        var cliente = await CrearAsync(c, "/clientes", new { Nombre = "Talleres Ebro", NifFiscal = "B12345674" });

        await c.PutAsJsonAsync($"/clientes/{cliente.Id}", new { NifFiscal = "A58818501", Nombre = "Talleres Ebro SA" });

        (await FichaAsync(c, "/clientes", cliente.Id)).SujetoId.Should().Be(proveedor.SujetoId);
    }

    [Theory]
    [InlineData("B12345675")]   // dígito de control incorrecto
    [InlineData("12345678A")]   // letra del DNI incorrecta
    [InlineData("ABC")]
    public async Task Un_NIF_espanol_incorrecto_se_rechaza_con_un_mensaje_claro(string nif)
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        foreach (var ruta in new[] { "/clientes", "/proveedores", "/agricultores" })
        {
            var r = await c.PostAsJsonAsync(ruta, new { Nombre = "Mal Identificado SL", NifFiscal = nif });
            r.StatusCode.Should().Be(HttpStatusCode.BadRequest, ruta);
            var cuerpo = await r.Content.ReadAsStringAsync();
            cuerpo.Should().Contain("tercero.nif_invalido").And.Contain("no es válido");
        }
    }

    [Fact]
    public async Task Un_cliente_extranjero_o_con_NIF_IVA_se_acepta()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var aleman = await CrearAsync(c, "/clientes", new { Nombre = "Obst GmbH", NifFiscal = "DE123456789" });
        var frances = await CrearAsync(c, "/clientes", new { Nombre = "Fruits SARL", NifFiscal = "12345678901", Pais = "FR" });
        var americano = await CrearAsync(c, "/proveedores", new { Nombre = "Seeds Inc", NifFiscal = "98-7654321", Pais = "US" });
        var soloNifIva = await CrearAsync(c, "/clientes", new { Nombre = "Frutas Lisboa Lda", NifIva = "PT500000000", Pais = "PT" });

        (await SujetoAsync(c, aleman.SujetoId!.Value)).Should().Match<SujetoDto>(s => s.TipoIdentificador == "NifIva" && s.PaisEmisor == "DE" && s.Identificador == "DE123456789");
        (await SujetoAsync(c, frances.SujetoId!.Value)).Should().Match<SujetoDto>(s => s.TipoIdentificador == "NifIva" && s.PaisEmisor == "FR");
        (await SujetoAsync(c, americano.SujetoId!.Value)).Should().Match<SujetoDto>(s => s.TipoIdentificador == "Otro" && s.PaisEmisor == "US");
        (await SujetoAsync(c, soloNifIva.SujetoId!.Value)).Should().Match<SujetoDto>(s => s.Identificador == "PT500000000");
        soloNifIva.NifFiscal.Should().BeNull();
    }

    [Fact]
    public async Task Las_fichas_sin_NIF_tienen_cada_una_su_sujeto()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var uno = await CrearAsync(c, "/clientes", new { Nombre = "Cliente de mostrador" });
        var otro = await CrearAsync(c, "/clientes", new { Nombre = "Cliente de mostrador" });

        uno.SujetoId.Should().NotBeNull();
        otro.SujetoId.Should().NotBeNull().And.NotBe(uno.SujetoId!.Value);
        (await SujetoAsync(c, uno.SujetoId!.Value)).TipoIdentificador.Should().Be("SinIdentificar");
    }

    [Fact]
    public async Task Una_ficha_antigua_con_el_NIF_mal_se_puede_editar_sin_tocar_el_NIF()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await CrearAsync(c, "/clientes", new { Nombre = "Cliente Antiguo SL", NifFiscal = "B12345674" });
        await EjecutarSqlAsync($"UPDATE terceros.cliente SET nif_fiscal = 'B12345675' WHERE id = '{cliente.Id}'");

        var editar = await c.PutAsJsonAsync($"/clientes/{cliente.Id}", new { Email = "admin@antiguo.es" });
        editar.StatusCode.Should().Be(HttpStatusCode.OK, await editar.Content.ReadAsStringAsync());

        // Pero si se cambia el NIF por otro también incorrecto, se avisa.
        var cambiar = await c.PutAsJsonAsync($"/clientes/{cliente.Id}", new { NifFiscal = "B12345676" });
        cambiar.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Identificar_avisa_de_las_fichas_que_ya_usan_el_NIF()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await CrearAsync(c, "/clientes", new { Nombre = "Frutas Turia SL", NifFiscal = "B12345674", NombreComercial = "Turia Norte" });

        var conocido = await c.GetFromJsonAsync<IdentificacionDto>("/sujetos/identificar?nif=b-12345674");
        conocido!.Valido.Should().BeTrue();
        conocido.TipoPersona.Should().Be("Juridica");
        conocido.Sujeto!.Id.Should().Be(cliente.SujetoId!.Value);
        conocido.Roles.Should().ContainSingle(r => r.Rol == "cliente" && r.Id == cliente.Id && r.NombreComercial == "Turia Norte");

        var nuevo = await c.GetFromJsonAsync<IdentificacionDto>("/sujetos/identificar?nif=12345678Z");
        nuevo!.Valido.Should().BeTrue();
        nuevo.TipoPersona.Should().Be("Fisica");
        nuevo.Sujeto.Should().BeNull();
        nuevo.Roles.Should().BeEmpty();

        var malo = await c.GetFromJsonAsync<IdentificacionDto>("/sujetos/identificar?nif=B12345675");
        malo!.Valido.Should().BeFalse();
        malo.Mensaje.Should().Contain("no es válido");

        var extranjero = await c.GetFromJsonAsync<IdentificacionDto>("/sujetos/identificar?nif=123456789&pais=FR");
        extranjero!.Valido.Should().BeTrue();
        extranjero.TipoIdentificador.Should().Be("NifIva");
        extranjero.TipoPersona.Should().BeNull(); // no se deduce de un identificador extranjero
    }

    [Fact]
    public async Task Identificar_no_ve_los_sujetos_de_otro_grupo()
    {
        var (a, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await CrearAsync(a, "/clientes", new { Nombre = "Solo de A SL", NifFiscal = "B12345674" });
        var (b, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var r = await b.GetFromJsonAsync<IdentificacionDto>("/sujetos/identificar?nif=B12345674");

        r!.Sujeto.Should().BeNull();
        r.Roles.Should().BeEmpty();
    }

    [Fact]
    public async Task Editar_el_sujeto_copia_razon_social_y_NIF_a_sus_fichas()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await CrearAsync(c, "/clientes", new { Nombre = "Frutas Turia SL", NifFiscal = "B12345674" });
        var proveedor = await CrearAsync(c, "/proveedores", new { Nombre = "Frutas Turia SL", NifFiscal = "B12345674" });

        var put = await c.PutAsJsonAsync($"/sujetos/{cliente.SujetoId}", new { Tipo = "Juridica", TipoIdentificador = "Nif", Identificador = "B12345674", Nombre = "Frutas Turia Grupo SL" });
        put.IsSuccessStatusCode.Should().BeTrue(await put.Content.ReadAsStringAsync());

        (await FichaAsync(c, "/clientes", cliente.Id)).Nombre.Should().Be("Frutas Turia Grupo SL");
        (await FichaAsync(c, "/proveedores", proveedor.Id)).Nombre.Should().Be("Frutas Turia Grupo SL");
    }

    [Fact]
    public async Task La_importacion_valida_el_NIF_y_agrupa_por_NIF_dentro_del_lote()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var csv = "codigo;nombre;nombre comercial;nif;pais\n"
                + "10;Mercados Levante SA;Plataforma Norte;A58818501;\n"
                + ";Mercados Levante SA;Plataforma Sur;A-58818501;\n"
                + ";Mal Identificado SL;;B12345675;\n"
                + "10;Código Repetido SL;;;\n"
                + ";Obst GmbH;;DE123456789;DE";

        var r = await (await c.PostAsJsonAsync("/clientes/importar", new { Contenido = csv, Previsualizar = false })).Content.ReadFromJsonAsync<ResultadoImportacion>();

        r!.Importadas.Should().Be(3);
        r.Errores.Select(e => e.Fila).Should().BeEquivalentTo([4, 5]);
        r.Errores.Single(e => e.Fila == 4).Mensaje.Should().Contain("no es válido");
        r.Errores.Single(e => e.Fila == 5).Mensaje.Should().Contain("«10»");

        var lista = await c.GetFromJsonAsync<List<FichaDto>>("/clientes");
        var levante = lista!.Where(x => x.Nombre == "Mercados Levante SA").ToList();
        levante.Should().HaveCount(2);
        levante.Select(x => x.SujetoId).Distinct().Should().ContainSingle();
        levante.Select(x => x.NombreComercial).Should().BeEquivalentTo(["Plataforma Norte", "Plataforma Sur"]);
        levante.Select(x => x.Codigo).Should().Contain("10").And.OnlyHaveUniqueItems();
        lista.Should().Contain(x => x.Nombre == "Obst GmbH" && x.Pais == "DE");
    }

    [Fact]
    public async Task El_relleno_de_la_migracion_vincula_las_fichas_existentes_a_su_sujeto()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await CrearAsync(c, "/clientes", new { Nombre = "Frutas Turia SL", NifFiscal = "B12345674" });
        var proveedor = await CrearAsync(c, "/proveedores", new { Nombre = "Frutas Turia SL", NifFiscal = "B12345674" });
        var agricultor = await CrearAsync(c, "/agricultores", new { Nombre = "Vicente Ferrer", NifFiscal = "12345678Z" });
        var mostrador = await CrearAsync(c, "/clientes", new { Nombre = "Cliente de mostrador" });
        var aleman = await CrearAsync(c, "/clientes", new { Nombre = "Obst GmbH", NifIva = "DE123456789", Pais = "DE" });
        var malo = await CrearAsync(c, "/clientes", new { Nombre = "Antiguo SL", NifFiscal = "A58818501" });

        // Se deja la base como estaba antes de T1: fichas sin sujeto, NIF escritos a mano y nombres distintos.
        var fichas = new[] { cliente.Id, proveedor.Id, agricultor.Id, mostrador.Id, aleman.Id, malo.Id };
        var ids = string.Join(",", fichas.Select(id => $"'{id}'"));
        await EjecutarSqlAsync($"""
            UPDATE terceros.cliente SET sujeto_id = NULL, nombre_comercial = NULL WHERE id IN ({ids});
            UPDATE terceros.proveedor SET sujeto_id = NULL, nombre_comercial = NULL, nombre = 'Turia Frutas', nif_fiscal = 'es-b 12345674' WHERE id IN ({ids});
            UPDATE terceros.agricultor SET sujeto_id = NULL, nombre_comercial = NULL WHERE id IN ({ids});
            UPDATE terceros.cliente SET nif_fiscal = 'B12345675' WHERE id = '{malo.Id}';
            DELETE FROM terceros.sujeto WHERE id IN ('{cliente.SujetoId}', '{agricultor.SujetoId}', '{mostrador.SujetoId}', '{aleman.SujetoId}', '{malo.SujetoId}');
            """);

        await EjecutarSqlAsync(SqlDe(new SujetoPorTercero()));
        var sujetos = await ContarAsync($"SELECT count(*) FROM terceros.sujeto s JOIN terceros.cliente c ON c.sujeto_id = s.id WHERE c.id IN ({ids})");
        await EjecutarSqlAsync(SqlDe(new SujetoPorTercero())); // idempotente
        (await ContarAsync($"SELECT count(*) FROM terceros.sujeto s JOIN terceros.cliente c ON c.sujeto_id = s.id WHERE c.id IN ({ids})")).Should().Be(sujetos);

        var c1 = await FichaAsync(c, "/clientes", cliente.Id);
        var p1 = await FichaAsync(c, "/proveedores", proveedor.Id);
        c1.SujetoId.Should().NotBeNull().And.Be(p1.SujetoId);
        c1.NombreComercial.Should().BeNull();
        p1.NombreComercial.Should().Be("Turia Frutas"); // conserva el nombre con el que se le conocía
        var turia = await SujetoAsync(c, c1.SujetoId!.Value);
        turia.Identificador.Should().Be("B12345674");
        turia.NombreCompleto.Should().Be("Frutas Turia SL"); // el de la ficha más antigua
        turia.TipoIdentificador.Should().Be("Nif");

        var a1 = await FichaAsync(c, "/agricultores", agricultor.Id);
        (await SujetoAsync(c, a1.SujetoId!.Value)).Tipo.Should().Be("Fisica");

        var m1 = await FichaAsync(c, "/clientes", mostrador.Id);
        m1.SujetoId.Should().Be(mostrador.Id);
        (await SujetoAsync(c, mostrador.Id)).TipoIdentificador.Should().Be("SinIdentificar");

        var d1 = await FichaAsync(c, "/clientes", aleman.Id);
        (await SujetoAsync(c, d1.SujetoId!.Value)).Should().Match<SujetoDto>(s => s.TipoIdentificador == "NifIva" && s.PaisEmisor == "DE");

        // Los NIF incorrectos de fichas antiguas se vinculan igual y la ficha se sigue pudiendo editar.
        var x1 = await FichaAsync(c, "/clientes", malo.Id);
        (await SujetoAsync(c, x1.SujetoId!.Value)).Identificador.Should().Be("B12345675");
        (await c.PutAsJsonAsync($"/clientes/{malo.Id}", new { Email = "admin@antiguo.es" })).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    private static string SqlDe(Migration migracion) => string.Concat(migracion.UpOperations.OfType<SqlOperation>().Select(o => o.Sql));

    private static async Task EjecutarSqlAsync(string sql)
    {
        await using var conexion = new NpgsqlConnection(FabricaApiPruebas.Conexion);
        await conexion.OpenAsync();
        await using var comando = new NpgsqlCommand(sql, conexion);
        await comando.ExecuteNonQueryAsync();
    }

    private static async Task<long> ContarAsync(string sql)
    {
        await using var conexion = new NpgsqlConnection(FabricaApiPruebas.Conexion);
        await conexion.OpenAsync();
        await using var comando = new NpgsqlCommand(sql, conexion);
        return (long)(await comando.ExecuteScalarAsync())!;
    }
}
