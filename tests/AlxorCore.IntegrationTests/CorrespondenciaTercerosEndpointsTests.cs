using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.RegularExpressions;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Correspondencia con los terceros (T7e3b): el consentimiento de comunicaciones comerciales en el contacto del
/// sujeto (PUT/GET /sujetos/{id}/contactabilidad), el filtro del listado por él, las etiquetas en hojas A4
/// (/informes/terceros/etiquetas, /pdf y /formatos) y los destinatarios del mailing (/informes/terceros/mailing y /csv).
/// </summary>
public sealed partial class CorrespondenciaTercerosEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;
    public CorrespondenciaTercerosEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record TerceroResp(Guid Id, Guid? SujetoId);
    private sealed record RolResp(string Codigo);
    private sealed record LoginResp(string Token);
    private sealed record SeleccionResp(string Token, Guid EmpresaId);
    private sealed record ProblemaResp(string? Title, string? Codigo);

    private sealed record ConsentimientoResp(string Estado, DateOnly? Fecha, string? Origen);
    private sealed record ContactabilidadResp(Guid SujetoId, string? Telefono, ConsentimientoResp Comunicaciones);

    private sealed record LineaResp(Guid Id, string Nombre, string Comunicaciones, DateOnly? FechaComunicaciones);
    private sealed record GrupoResp(List<LineaResp> Terceros);
    private sealed record ListadoResp(List<string> Filtros, List<GrupoResp> Grupos);

    private sealed record FormatoResp(string Codigo, string Nombre, int Columnas, int Filas, float Ancho, float Alto, int PorHoja);
    private sealed record EtiquetaResp(Guid Id, string? Codigo, string Nombre, List<string> Lineas, bool DeEnvio);
    private sealed record EtiquetasResp(string Titulo, FormatoResp Formato, string Direccion, int Posicion, int Copias, List<EtiquetaResp> Etiquetas,
        List<string> SinDireccion, int TotalEtiquetas, int Hojas);

    private sealed record DestinatarioResp(Guid Id, string? Codigo, string Nombre, string Email, string? Contacto, string Comunicaciones);
    private sealed record ExcluidosResp(int Rechazan, int SinConsentimiento, int SinEmail, int Repetidos, int Total);
    private sealed record MailingResp(string Titulo, bool IncluyeSinIndicar, int Total, List<DestinatarioResp> Destinatarios, ExcluidosResp Excluidos);

    private sealed record Escenario(HttpClient Cliente, Guid EmpresaId, Guid Alfa, Guid SujetoAlfa, Guid Beta, Guid Gamma, Guid Delta, Guid Eta,
        Guid Hortalizas, Guid Frutales);

    private static async Task<Guid> IdAsync(HttpResponseMessage r)
    {
        r.StatusCode.Should().Be(HttpStatusCode.Created, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<IdResp>())!.Id;
    }

    private static async Task<Guid> SujetoAsync(HttpClient c, string ruta) => (await c.GetFromJsonAsync<TerceroResp>(ruta))!.SujetoId!.Value;

    private static async Task ConsentirAsync(HttpClient c, Guid sujeto, string estado, string? email = null)
    {
        var r = await c.PutAsJsonAsync($"/sujetos/{sujeto}/contactabilidad", new
        {
            Telefono = (string?)null, Movil = (string?)null, Fax = (string?)null, Web = (string?)null,
            Emails = email is null ? null : new[] { new { Email = email, Uso = "General" } },
            Comunicaciones = new { Estado = estado, Fecha = "2025-03-12", Origen = "Formulario web" },
        });
        r.StatusCode.Should().Be(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());
    }

    /// <summary>
    /// Clientes: Alfa (10, Valencia) acepta, con email, persona principal y dirección de envío predeterminada en Paterna;
    /// Beta (2, Zaragoza) no acepta; Gamma (30, Alcañiz) sin indicar; Delta (40) potencial sin indicar y sin dirección;
    /// Eta (50, Teruel) acepta pero no tiene email. Proveedores: Hortalizas acepta; Frutales sin indicar.
    /// </summary>
    private async Task<Escenario> EscenarioAsync()
    {
        var (c, empresaId) = await Ayudas.ConEmpresaAsync(_fabrica);
        var alfa = await IdAsync(await c.PostAsJsonAsync("/clientes", new
        {
            Codigo = "10", Nombre = "Alfa Hostelería SL", NifFiscal = Ayudas.GenerarNif(),
            Calle = "Calle de Colón 24", CodigoPostal = "46004", Poblacion = "Valencia", Provincia = "Valencia",
        }));
        var beta = await IdAsync(await c.PostAsJsonAsync("/clientes", new
        {
            Codigo = "2", Nombre = "Beta Distribución SL", NifFiscal = Ayudas.GenerarNif(), Email = "beta@beta.es",
            Calle = "Avenida de Navarra 120", CodigoPostal = "50011", Poblacion = "Zaragoza", Provincia = "Zaragoza",
        }));
        var gamma = await IdAsync(await c.PostAsJsonAsync("/clientes", new
        {
            Codigo = "30", Nombre = "Gamma Talleres SA", NifFiscal = Ayudas.GenerarNif(), Email = "taller@gamma.es",
            Calle = "Calle Mayor 8", CodigoPostal = "44600", Poblacion = "Alcañiz", Provincia = "Teruel",
        }));
        var delta = await IdAsync(await c.PostAsJsonAsync("/clientes", new
        {
            Codigo = "40", Nombre = "Delta Nueva SL", NifFiscal = Ayudas.GenerarNif(), Email = "hola@delta.es", EsPotencial = true,
        }));
        var eta = await IdAsync(await c.PostAsJsonAsync("/clientes", new
        {
            Codigo = "50", Nombre = "Eta Cooperativa", NifFiscal = Ayudas.GenerarNif(),
            Calle = "Plaza del Torico 1", CodigoPostal = "44001", Poblacion = "Teruel", Provincia = "Teruel",
        }));

        var sujetoAlfa = await SujetoAsync(c, $"/clientes/{alfa}");
        var r = await c.PutAsJsonAsync($"/sujetos/{sujetoAlfa}/contactabilidad", new
        {
            Telefono = "963 512 400", Movil = (string?)null, Fax = (string?)null, Web = (string?)null,
            Emails = new[] { new { Email = "hola@alfa.es", Uso = "General" } },
            Contactos = new[] { new { Nombre = "Elena Navarro", Cargo = "Gerente", Principal = true } },
            Direcciones = new[]
            {
                new
                {
                    Uso = "Envio", Nombre = "Almacén Paterna", Calle = "Avenida Tres Cruces 8", CodigoPostal = "46980", Poblacion = "Paterna",
                    Provincia = "Valencia", Pais = "ES", Predeterminada = true, Contacto = "Jefe de muelle",
                },
            },
            Comunicaciones = new { Estado = "Acepta", Fecha = "2025-03-12", Origen = "Formulario web" },
        });
        r.StatusCode.Should().Be(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());

        await ConsentirAsync(c, await SujetoAsync(c, $"/clientes/{beta}"), "Rechaza");
        await ConsentirAsync(c, await SujetoAsync(c, $"/clientes/{eta}"), "Acepta");

        var hortalizas = await IdAsync(await c.PostAsJsonAsync("/proveedores", new
        {
            Nombre = "Hortalizas del Ebro SL", NifFiscal = Ayudas.GenerarNif(), Email = "compras@hortalizas.es",
            Calle = "Camino de la Ribera 3", CodigoPostal = "50011", Poblacion = "Zaragoza", Provincia = "Zaragoza",
        }));
        await ConsentirAsync(c, await SujetoAsync(c, $"/proveedores/{hortalizas}"), "Acepta");
        var frutales = await IdAsync(await c.PostAsJsonAsync("/proveedores", new
        {
            Nombre = "Frutales del Jiloca", NifFiscal = Ayudas.GenerarNif(), Email = "info@frutales.es", CodigoPostal = "44200", Poblacion = "Calamocha",
        }));

        return new Escenario(c, empresaId, alfa, sujetoAlfa, beta, gamma, delta, eta, hortalizas, frutales);
    }

    private static async Task<T> GetOkAsync<T>(HttpClient c, string ruta)
    {
        var r = await c.GetAsync(new Uri(ruta, UriKind.Relative));
        r.StatusCode.Should().Be(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task<string?> CodigoAsync(HttpResponseMessage r)
    {
        r.StatusCode.Should().Be(HttpStatusCode.BadRequest, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<ProblemaResp>())!.Codigo;
    }

    private async Task<HttpClient> ConRolAsync(HttpClient owner, Guid empresaId, string nombre, params string[] permisos)
    {
        var rol = await (await owner.PostAsJsonAsync("/roles", new { Nombre = nombre, Permisos = permisos })).Content.ReadFromJsonAsync<RolResp>();
        var email = Ayudas.EmailUnico();
        var cli = _fabrica.CreateClient();
        await cli.PostAsJsonAsync("/auth/registro", new { Email = email, Nombre = "U", Contrasena = "contrasena123" });
        await owner.PostAsJsonAsync("/usuarios/invitar", new { Email = email, Nombre = "U", Rol = rol!.Codigo });
        var login = await (await cli.PostAsJsonAsync("/auth/login", new { Email = email, Contrasena = "contrasena123" })).Content.ReadFromJsonAsync<LoginResp>();
        cli.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login!.Token);
        var sel = await (await cli.PostAsync(new Uri($"/empresas/{empresaId}/seleccionar", UriKind.Relative), null)).Content.ReadFromJsonAsync<SeleccionResp>();
        cli.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", sel!.Token);
        return cli;
    }

    [Fact]
    public async Task El_consentimiento_se_guarda_en_el_contacto_del_sujeto_y_nulo_lo_deja_como_esta()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await IdAsync(await c.PostAsJsonAsync("/clientes", new { Nombre = "Consentimiento SL", NifFiscal = Ayudas.GenerarNif() }));
        var sujeto = await SujetoAsync(c, $"/clientes/{cliente}");
        var ruta = $"/sujetos/{sujeto}/contactabilidad";
        var hoy = DateOnly.FromDateTime(DateTime.UtcNow);

        (await GetOkAsync<ContactabilidadResp>(c, ruta)).Comunicaciones.Should().Be(new ConsentimientoResp("SinIndicar", null, null));

        var acepta = await c.PutAsJsonAsync(ruta, new
        {
            Telefono = "963 000 111", Comunicaciones = new { Estado = "Acepta", Fecha = "2025-03-12", Origen = " Formulario web " },
        });
        acepta.StatusCode.Should().Be(HttpStatusCode.OK, await acepta.Content.ReadAsStringAsync());
        (await acepta.Content.ReadFromJsonAsync<ContactabilidadResp>())!.Comunicaciones
            .Should().Be(new ConsentimientoResp("Acepta", new DateOnly(2025, 3, 12), "Formulario web"));

        // Sin el bloque de comunicaciones, no se toca.
        (await c.PutAsJsonAsync(ruta, new { Telefono = "963 000 222" })).StatusCode.Should().Be(HttpStatusCode.OK);
        var sigue = await GetOkAsync<ContactabilidadResp>(c, ruta);
        sigue.Telefono.Should().Be("963 000 222");
        sigue.Comunicaciones.Estado.Should().Be("Acepta");

        // Una fecha futura no guarda nada (tampoco el teléfono).
        var futura = await c.PutAsJsonAsync(ruta, new
        {
            Telefono = "963 000 333", Comunicaciones = new { Estado = "Rechaza", Fecha = hoy.AddDays(2).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) },
        });
        (await CodigoAsync(futura)).Should().Be("sujeto.comunicaciones_fecha_futura");
        (await GetOkAsync<ContactabilidadResp>(c, ruta)).Telefono.Should().Be("963 000 222");

        // Se opone sin fecha: la de hoy.
        (await c.PutAsJsonAsync(ruta, new { Telefono = "963 000 222", Comunicaciones = new { Estado = "Rechaza", Origen = "Email del cliente" } }))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        (await GetOkAsync<ContactabilidadResp>(c, ruta)).Comunicaciones.Should().Be(new ConsentimientoResp("Rechaza", hoy, "Email del cliente"));

        (await c.PutAsJsonAsync(ruta, new { Telefono = "963 000 222", Comunicaciones = new { Estado = "SinIndicar", Fecha = "2025-01-01", Origen = "x" } }))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        (await GetOkAsync<ContactabilidadResp>(c, ruta)).Comunicaciones.Should().Be(new ConsentimientoResp("SinIndicar", null, null));
    }

    [Fact]
    public async Task El_listado_filtra_por_el_consentimiento_y_lo_exporta()
    {
        var e = await EscenarioAsync();
        var c = e.Cliente;

        var todos = (await GetOkAsync<ListadoResp>(c, "/informes/terceros?estado=todos")).Grupos.SelectMany(g => g.Terceros).ToList();
        todos.Single(l => l.Id == e.Alfa).Should().Be(new LineaResp(e.Alfa, "Alfa Hostelería SL", "Acepta", new DateOnly(2025, 3, 12)));
        todos.Single(l => l.Id == e.Gamma).Comunicaciones.Should().Be("SinIndicar");

        async Task<IEnumerable<Guid>> Ids(string filtro) =>
            (await GetOkAsync<ListadoResp>(c, "/informes/terceros?comunicaciones=" + filtro)).Grupos.SelectMany(g => g.Terceros).Select(l => l.Id);

        (await Ids("acepta")).Should().BeEquivalentTo([e.Alfa, e.Eta]);
        (await Ids("Rechaza")).Should().Equal(e.Beta);
        (await Ids("sinIndicar")).Should().BeEquivalentTo([e.Gamma, e.Delta]);
        (await Ids("noRechaza")).Should().HaveCount(4).And.NotContain(e.Beta);
        (await GetOkAsync<ListadoResp>(c, "/informes/terceros?comunicaciones=acepta")).Filtros.Should().Contain("Aceptan comunicaciones comerciales");

        (await CodigoAsync(await c.GetAsync(new Uri("/informes/terceros?comunicaciones=si", UriKind.Relative)))).Should().Be("informe.comunicaciones_invalido");

        var csv = Encoding.UTF8.GetString(await (await c.GetAsync(new Uri("/informes/terceros/csv?comunicaciones=acepta", UriKind.Relative))).Content.ReadAsByteArrayAsync());
        var filas = csv.TrimStart('\uFEFF').Split('\n', StringSplitOptions.RemoveEmptyEntries);
        filas[0].Should().EndWith(";Comunicaciones comerciales;Fecha comunicaciones");
        filas[1].Should().StartWith("10;Alfa Hostelería SL;").And.EndWith(";Acepta;12/03/2025");
    }

    [Fact]
    public async Task Las_etiquetas_salen_de_la_direccion_elegida_y_cuentan_hojas_y_terceros_sin_direccion()
    {
        var e = await EscenarioAsync();
        var c = e.Cliente;

        var formatos = await GetOkAsync<List<FormatoResp>>(c, "/informes/terceros/etiquetas/formatos");
        formatos.Select(f => f.Codigo).Should().Contain(["70x37", "70x42", "99x38"]);
        formatos.Single(f => f.Codigo == "70x37").PorHoja.Should().Be(24);

        var fiscal = await GetOkAsync<EtiquetasResp>(c, "/informes/terceros/etiquetas?orden=codigo");
        fiscal.Titulo.Should().Be("Etiquetas de clientes");
        fiscal.Formato.Codigo.Should().Be("70x37");
        fiscal.Direccion.Should().Be("Fiscal");
        fiscal.Etiquetas.Select(x => x.Codigo).Should().Equal("2", "10", "30", "50");
        fiscal.SinDireccion.Should().Equal("40 · Delta Nueva SL");
        fiscal.Etiquetas.Single(x => x.Id == e.Alfa).Lineas.Should().Equal("Alfa Hostelería SL", "A/A Elena Navarro", "Calle de Colón 24", "46004 Valencia");
        fiscal.TotalEtiquetas.Should().Be(4);
        fiscal.Hojas.Should().Be(1);

        var envio = await GetOkAsync<EtiquetasResp>(c, "/informes/terceros/etiquetas?texto=alfa&direccion=envio&posicion=21&copias=3&formato=70x42");
        var alfa = envio.Etiquetas.Should().ContainSingle().Subject;
        alfa.DeEnvio.Should().BeTrue();
        alfa.Lineas.Should().Equal("Alfa Hostelería SL", "Almacén Paterna", "A/A Jefe de muelle", "Avenida Tres Cruces 8", "46980 Paterna", "Valencia");
        envio.Formato.PorHoja.Should().Be(21);
        envio.Posicion.Should().Be(21);
        envio.TotalEtiquetas.Should().Be(3);
        envio.Hojas.Should().Be(2); // la última de la primera hoja y dos en la siguiente

        var sinContacto = await GetOkAsync<EtiquetasResp>(c, "/informes/terceros/etiquetas?texto=alfa&conContacto=false");
        sinContacto.Etiquetas.Single().Lineas.Should().NotContain(l => l.StartsWith("A/A", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("?formato=A5", "etiquetas.formato_invalido")]
    [InlineData("?posicion=25", "etiquetas.posicion_invalida")]
    [InlineData("?formato=99x67&posicion=9", "etiquetas.posicion_invalida")]
    [InlineData("?posicion=0", "etiquetas.posicion_invalida")]
    [InlineData("?copias=11", "etiquetas.copias_invalidas")]
    [InlineData("?direccion=postal", "etiquetas.direccion_invalida")]
    [InlineData("?direccion=1", "etiquetas.direccion_invalida")]
    [InlineData("?clase=Bancos", "informe.clase_invalida")]
    public async Task Rechaza_opciones_de_etiquetas_invalidas(string consulta, string codigo)
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        (await CodigoAsync(await c.GetAsync(new Uri("/informes/terceros/etiquetas" + consulta, UriKind.Relative)))).Should().Be(codigo);
        (await CodigoAsync(await c.GetAsync(new Uri("/informes/terceros/etiquetas/pdf" + consulta, UriKind.Relative)))).Should().Be(codigo);
    }

    [GeneratedRegex(@"/Type\s*/Page\b")]
    private static partial Regex Pagina();

    [Fact]
    public async Task Imprime_las_etiquetas_en_hojas_A4()
    {
        var e = await EscenarioAsync();
        var c = e.Cliente;
        var fecha = DateTime.UtcNow.ToString("yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture);

        // 4 etiquetas × 10 copias = 40, desde la posición 10 de 24: 9 + 40 = 49 huecos → 3 hojas.
        var pdf = await c.GetAsync(new Uri("/informes/terceros/etiquetas/pdf?copias=10&posicion=10", UriKind.Relative));
        pdf.StatusCode.Should().Be(HttpStatusCode.OK, await pdf.Content.ReadAsStringAsync());
        pdf.Content.Headers.ContentType!.MediaType.Should().Be("application/pdf");
        pdf.Content.Headers.ContentDisposition!.FileName.Should().Contain($"etiquetas-clientes-{fecha}.pdf");
        var bytes = await pdf.Content.ReadAsByteArrayAsync();
        Encoding.ASCII.GetString(bytes[..5]).Should().Be("%PDF-");
        Pagina().Matches(Encoding.Latin1.GetString(bytes)).Count.Should().Be(3);

        (await CodigoAsync(await c.GetAsync(new Uri("/informes/terceros/etiquetas/pdf?texto=delta", UriKind.Relative)))).Should().Be("etiquetas.sin_terceros");

        var proveedores = await c.GetAsync(new Uri("/informes/terceros/etiquetas/pdf?clase=Proveedores&formato=99x67", UriKind.Relative));
        proveedores.StatusCode.Should().Be(HttpStatusCode.OK);
        proveedores.Content.Headers.ContentDisposition!.FileName.Should().Contain($"etiquetas-proveedores-{fecha}.pdf");
    }

    [Fact]
    public async Task El_mailing_solo_lleva_a_quien_acepta_y_a_clientes_sin_indicar_si_se_pide()
    {
        var e = await EscenarioAsync();
        var c = e.Cliente;

        var mailing = await GetOkAsync<MailingResp>(c, "/informes/terceros/mailing");
        mailing.Titulo.Should().Be("Mailing a clientes");
        mailing.Total.Should().Be(5);
        mailing.IncluyeSinIndicar.Should().BeFalse();
        mailing.Destinatarios.Should().ContainSingle().Which.Should().Be(
            new DestinatarioResp(e.Alfa, "10", "Alfa Hostelería SL", "hola@alfa.es", "Elena Navarro", "Acepta"));
        mailing.Excluidos.Should().Be(new ExcluidosResp(Rechazan: 1, SinConsentimiento: 2, SinEmail: 1, Repetidos: 0, Total: 4));

        // Los clientes con relación previa que no se han opuesto (art. 21.2 LSSI); el potencial, no.
        var conSinIndicar = await GetOkAsync<MailingResp>(c, "/informes/terceros/mailing?incluirSinIndicar=true");
        conSinIndicar.IncluyeSinIndicar.Should().BeTrue();
        conSinIndicar.Destinatarios.Select(d => d.Id).Should().Equal(e.Alfa, e.Gamma);
        conSinIndicar.Excluidos.SinConsentimiento.Should().Be(1);

        var proveedores = await GetOkAsync<MailingResp>(c, "/informes/terceros/mailing?clase=Proveedores");
        proveedores.Destinatarios.Select(d => d.Id).Should().Equal(e.Hortalizas);
        proveedores.Excluidos.SinConsentimiento.Should().Be(1);

        (await CodigoAsync(await c.GetAsync(new Uri("/informes/terceros/mailing?clase=Proveedores&incluirSinIndicar=true", UriKind.Relative))))
            .Should().Be("informe.mailing_sin_indicar_solo_clientes");
        (await CodigoAsync(await c.GetAsync(new Uri("/informes/terceros/mailing/csv?clase=Acreedores&incluirSinIndicar=true", UriKind.Relative))))
            .Should().Be("informe.mailing_sin_indicar_solo_clientes");
    }

    [Fact]
    public async Task El_csv_del_mailing_sirve_para_combinar_correspondencia()
    {
        var e = await EscenarioAsync();
        var fecha = DateTime.UtcNow.ToString("yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture);

        var csv = await e.Cliente.GetAsync(new Uri("/informes/terceros/mailing/csv?incluirSinIndicar=true", UriKind.Relative));
        csv.StatusCode.Should().Be(HttpStatusCode.OK);
        csv.Content.Headers.ContentType!.MediaType.Should().Be("text/csv");
        csv.Content.Headers.ContentDisposition!.FileName.Should().Contain($"mailing-clientes-{fecha}.csv");
        var bytes = await csv.Content.ReadAsByteArrayAsync();
        bytes[..3].Should().Equal(Encoding.UTF8.GetPreamble());
        Encoding.UTF8.GetString(bytes[3..]).Split('\n', StringSplitOptions.RemoveEmptyEntries).Should().Equal(
            "Email;Nombre;Contacto;Código;Población;Provincia;Comunicaciones comerciales;Fecha comunicaciones",
            "hola@alfa.es;Alfa Hostelería SL;Elena Navarro;10;Valencia;Valencia;Acepta;12/03/2025",
            "taller@gamma.es;Gamma Talleres SA;;30;Alcañiz;Teruel;Sin indicar;");
    }

    [Fact]
    public async Task Pide_ver_esos_terceros_y_el_csv_del_mailing_pide_exportar_datos()
    {
        var (owner, empresaId) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await owner.PostAsJsonAsync("/clientes", new
        {
            Nombre = "Cliente con domicilio", NifFiscal = Ayudas.GenerarNif(), Calle = "Calle Mayor 1", CodigoPostal = "46001", Poblacion = "Valencia",
        })).StatusCode.Should().Be(HttpStatusCode.Created);
        var ventas = await ConRolAsync(owner, empresaId, "Informes de ventas", "informe.leer", "cliente.leer");
        var soloInformes = await ConRolAsync(owner, empresaId, "Solo informes", "informe.leer");

        (await ventas.GetAsync(new Uri("/informes/terceros/etiquetas/formatos", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.OK);
        (await ventas.GetAsync(new Uri("/informes/terceros/etiquetas", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.OK);
        (await ventas.GetAsync(new Uri("/informes/terceros/etiquetas/pdf", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.OK);
        (await ventas.GetAsync(new Uri("/informes/terceros/mailing", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.OK);
        (await ventas.GetAsync(new Uri("/informes/terceros/mailing/csv", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ventas.GetAsync(new Uri("/informes/terceros/mailing?clase=Proveedores", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var sinVer = await soloInformes.GetAsync(new Uri("/informes/terceros/mailing", UriKind.Relative));
        sinVer.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await sinVer.Content.ReadFromJsonAsync<ProblemaResp>())!.Codigo.Should().Be("informe.terceros_sin_permiso");
        (await soloInformes.GetAsync(new Uri("/informes/terceros/etiquetas/pdf", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}
