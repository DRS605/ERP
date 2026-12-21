using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Listado y detalle de terceros (T7e3a): GET /informes/terceros lista clientes, proveedores o acreedores con su
/// domicilio, teléfonos, email y persona de contacto; filtra, agrupa y ordena. /pdf imprime el listado, /detalle/pdf
/// la ficha completa de cada uno y /csv lo exporta.
/// </summary>
public sealed class ListadoTercerosEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;
    public ListadoTercerosEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record TerceroResp(Guid Id, Guid? SujetoId);
    private sealed record RolResp(string Codigo);
    private sealed record LoginResp(string Token);
    private sealed record SeleccionResp(string Token, Guid EmpresaId);
    private sealed record ProblemaResp(string? Title, string? Codigo);

    private sealed record LineaResp(Guid Id, string? Codigo, string Nombre, string? Nif, string? Calle, string? CodigoPostal, string? Poblacion,
        string? Provincia, string? Pais, string? Telefono, string? Movil, string? Email, string? Web, string? Contacto, Guid? ComercialId,
        string? Comercial, Guid? ZonaId, string? Zona, string? Tipo, bool Activo, DateOnly? FechaBaja, bool Potencial, bool EsAcreedor,
        string? TipoAcreedor, string? Bloqueo, string? MotivoBloqueo, string? Domicilio);
    private sealed record GrupoResp(string Clave, string Nombre, List<LineaResp> Terceros);
    private sealed record ResumenResp(int Total, int ConEmail, int ConTelefono, int ConBloqueo, int DeBaja, int Potenciales);
    private sealed record ListadoResp(string Clase, string Titulo, string Agrupacion, string Orden, List<string> Filtros, List<GrupoResp> Grupos, ResumenResp Resumen);

    private sealed record Escenario(HttpClient Cliente, Guid EmpresaId, Guid Comercial, Guid Zona, Guid Alfa, Guid Beta, Guid Gamma, Guid Delta,
        Guid Proveedor, Guid Acreedor);

    private static async Task<Guid> IdAsync(HttpResponseMessage r)
    {
        r.StatusCode.Should().Be(HttpStatusCode.Created, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<IdResp>())!.Id;
    }

    /// <summary>
    /// Alfa (Ana Vega, Ruta Norte, Hostelería, Valencia 46004): teléfono, email de facturas, persona de contacto principal y aviso de ventas.
    /// Beta (Ana Vega, sin zona, Zaragoza 50011): solo móvil, sin email.
    /// Gamma (sin comercial ni zona, Alcañiz 44600): email en la ficha, cliente potencial.
    /// Delta (Ana Vega): dada de baja.
    /// Hortalizas (proveedor) y Gestoría Martínez (acreedor profesional, Valencia).
    /// </summary>
    private async Task<Escenario> EscenarioAsync()
    {
        var (c, empresaId) = await Ayudas.ConEmpresaAsync(_fabrica);
        var comercial = await IdAsync(await c.PostAsJsonAsync("/comerciales", new { Nombre = "Ana Vega", ComisionPorcentaje = 3m }));
        var zona = await IdAsync(await c.PostAsJsonAsync("/zonas-reparto", new { Nombre = "Ruta Norte", Orden = 1 }));
        await IdAsync(await c.PostAsJsonAsync("/tipos-tercero", new { Nombre = "Hostelería", Ambito = "Cliente" }));

        var alfa = await IdAsync(await c.PostAsJsonAsync("/clientes", new
        {
            Codigo = "10", Nombre = "Alfa Hostelería SL", NifFiscal = Ayudas.GenerarNif(), Tipo = "Hostelería", ComercialId = comercial, ZonaRepartoId = zona,
            Calle = "Calle de Colón 24", CodigoPostal = "46004", Poblacion = "Valencia", Provincia = "Valencia",
        }));
        var beta = await IdAsync(await c.PostAsJsonAsync("/clientes", new
        {
            Codigo = "2", Nombre = "Beta Distribución SL", NifFiscal = Ayudas.GenerarNif(), ComercialId = comercial,
            Calle = "Avenida de Navarra 120", CodigoPostal = "50011", Poblacion = "Zaragoza", Provincia = "Zaragoza",
        }));
        var gamma = await IdAsync(await c.PostAsJsonAsync("/clientes", new
        {
            Codigo = "30", Nombre = "Gamma Talleres SA", NifFiscal = Ayudas.GenerarNif(), Email = "taller@gamma.es", EsPotencial = true,
            Calle = "Calle Mayor 8", CodigoPostal = "44600", Poblacion = "Alcañiz", Provincia = "Teruel",
        }));
        var delta = await IdAsync(await c.PostAsJsonAsync("/clientes", new
        {
            Codigo = "40", Nombre = "Delta Cerrada SL", NifFiscal = Ayudas.GenerarNif(), ComercialId = comercial,
        }));

        var sujetoAlfa = (await c.GetFromJsonAsync<TerceroResp>($"/clientes/{alfa}"))!.SujetoId;
        (await c.PutAsJsonAsync($"/sujetos/{sujetoAlfa}/contactabilidad", new
        {
            Telefono = "963 512 400", Movil = (string?)null, Fax = (string?)null, Web = "www.alfa.es",
            Emails = new[] { new { Email = "facturas@alfa.es", Uso = "Facturas" } },
            Contactos = new[] { new { Nombre = "Elena Navarro", Cargo = "Directora financiera", Principal = true } },
        })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await c.PostAsJsonAsync($"/sujetos/{sujetoAlfa}/bloqueos", new { Proceso = "Ventas", Nivel = "Aviso", Motivo = "Revisar el riesgo" }))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        var sujetoBeta = (await c.GetFromJsonAsync<TerceroResp>($"/clientes/{beta}"))!.SujetoId;
        (await c.PutAsJsonAsync($"/sujetos/{sujetoBeta}/contactabilidad", new { Telefono = (string?)null, Movil = "676 120 450" }))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        (await c.PostAsync(new Uri($"/clientes/{delta}/baja", UriKind.Relative), null)).IsSuccessStatusCode.Should().BeTrue();

        var proveedor = await IdAsync(await c.PostAsJsonAsync("/proveedores", new
        {
            Nombre = "Hortalizas del Ebro SL", NifFiscal = Ayudas.GenerarNif(), CodigoPostal = "50011", Poblacion = "Zaragoza", Provincia = "Zaragoza",
        }));
        var acreedor = await IdAsync(await c.PostAsJsonAsync("/proveedores", new
        {
            Nombre = "Gestoría Martínez", NifFiscal = Ayudas.GenerarNif(), EsAcreedor = true, TipoAcreedor = "Profesional", PorcentajeIrpfDefecto = 15m,
            ClaveRetencion = "G01", Email = "despacho@gestoria.es", CodigoPostal = "46005", Poblacion = "Valencia", Provincia = "Valencia",
        }));

        return new Escenario(c, empresaId, comercial, zona, alfa, beta, gamma, delta, proveedor, acreedor);
    }

    private static async Task<ListadoResp> ListadoAsync(HttpClient c, string consulta = "")
    {
        var r = await c.GetAsync(new Uri("/informes/terceros" + consulta, UriKind.Relative));
        r.StatusCode.Should().Be(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<ListadoResp>())!;
    }

    private static async Task<List<Guid>> IdsAsync(HttpClient c, string consulta) =>
        (await ListadoAsync(c, consulta)).Grupos.SelectMany(g => g.Terceros).Select(l => l.Id).ToList();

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
    public async Task Sin_filtros_lista_los_clientes_de_alta_por_nombre_con_su_contacto()
    {
        var e = await EscenarioAsync();

        var listado = await ListadoAsync(e.Cliente);

        listado.Clase.Should().Be("Clientes");
        listado.Titulo.Should().Be("Listado de clientes");
        listado.Agrupacion.Should().Be("Ninguna");
        listado.Orden.Should().Be("Nombre");
        listado.Filtros.Should().BeEmpty();
        var lineas = listado.Grupos.Should().ContainSingle().Subject.Terceros;
        lineas.Select(l => l.Id).Should().Equal(e.Alfa, e.Beta, e.Gamma);

        var alfa = lineas[0];
        alfa.Codigo.Should().Be("10");
        alfa.Domicilio.Should().Be("Calle de Colón 24, 46004 Valencia", "la provincia no se repite si es la población");
        alfa.Telefono.Should().Be("963 512 400");
        alfa.Web.Should().Be("https://www.alfa.es");
        alfa.Email.Should().Be("facturas@alfa.es", "sin email general ni en la ficha se usa el de facturas");
        alfa.Contacto.Should().Be("Elena Navarro (Directora financiera)");
        alfa.Comercial.Should().Be("Ana Vega");
        alfa.Zona.Should().Be("Ruta Norte");
        alfa.Tipo.Should().Be("Hostelería");
        alfa.Bloqueo.Should().Be("Aviso");
        alfa.MotivoBloqueo.Should().Be("Revisar el riesgo");

        var beta = lineas[1];
        beta.Movil.Should().Be("676 120 450");
        beta.Email.Should().BeNull();
        beta.Zona.Should().BeNull();

        var gamma = lineas[2];
        gamma.Email.Should().Be("taller@gamma.es");
        gamma.Potencial.Should().BeTrue();

        listado.Resumen.Should().Be(new ResumenResp(Total: 3, ConEmail: 2, ConTelefono: 2, ConBloqueo: 1, DeBaja: 0, Potenciales: 1));
    }

    [Fact]
    public async Task Filtra_por_texto_comercial_zona_tipo_provincia_codigo_postal_estado_potenciales_bloqueos_y_email()
    {
        var e = await EscenarioAsync();
        var c = e.Cliente;

        (await IdsAsync(c, "?texto=gamma")).Should().Equal(e.Gamma);
        (await IdsAsync(c, "?texto=Valencia")).Should().Equal(e.Alfa);
        var porComercial = await ListadoAsync(c, $"?comercial={e.Comercial}");
        porComercial.Grupos.Single().Terceros.Select(l => l.Id).Should().Equal(e.Alfa, e.Beta);
        porComercial.Filtros.Should().Contain("Comercial: Ana Vega");
        (await IdsAsync(c, "?comercial=sin")).Should().Equal(e.Gamma);
        (await IdsAsync(c, $"?zona={e.Zona}")).Should().Equal(e.Alfa);
        (await IdsAsync(c, "?zona=sin")).Should().Equal(e.Beta, e.Gamma);
        (await IdsAsync(c, "?tipo=hostelería")).Should().Equal(e.Alfa);
        (await IdsAsync(c, "?provincia=teruel")).Should().Equal(e.Gamma);
        (await IdsAsync(c, "?cpDesde=44000&cpHasta=46999")).Should().Equal(e.Alfa, e.Gamma);
        (await IdsAsync(c, "?potenciales=Solo")).Should().Equal(e.Gamma);
        (await IdsAsync(c, "?potenciales=excluir")).Should().Equal(e.Alfa, e.Beta);
        (await IdsAsync(c, "?soloBloqueados=true")).Should().Equal(e.Alfa);
        (await IdsAsync(c, "?conEmail=false")).Should().Equal(e.Beta);

        var bajas = await ListadoAsync(c, "?estado=Baja");
        var delta = bajas.Grupos.Single().Terceros.Should().ContainSingle().Subject;
        delta.Id.Should().Be(e.Delta);
        delta.Activo.Should().BeFalse();
        delta.FechaBaja.Should().NotBeNull();
        (await IdsAsync(c, "?estado=todos")).Should().Equal(e.Alfa, e.Beta, e.Delta, e.Gamma);
    }

    [Fact]
    public async Task Agrupa_y_ordena_con_los_no_asignados_al_final()
    {
        var e = await EscenarioAsync();

        var porComercial = await ListadoAsync(e.Cliente, "?agrupar=Comercial&orden=Codigo");
        porComercial.Agrupacion.Should().Be("Comercial");
        porComercial.Grupos.Select(g => g.Nombre).Should().Equal("Ana Vega", "Sin comercial");
        porComercial.Grupos[0].Clave.Should().Be(e.Comercial.ToString());
        porComercial.Grupos[0].Terceros.Select(l => l.Id).Should().Equal(new[] { e.Beta, e.Alfa }, "el código se ordena como número: 2 antes que 10");
        porComercial.Grupos[1].Clave.Should().Be("sin");

        var porProvincia = await ListadoAsync(e.Cliente, "?agrupar=provincia&orden=CodigoPostal");
        porProvincia.Grupos.Select(g => g.Nombre).Should().Equal("Teruel", "Valencia/València", "Zaragoza");

        (await IdsAsync(e.Cliente, "?orden=Poblacion")).Should().Equal(e.Gamma, e.Alfa, e.Beta);
    }

    [Fact]
    public async Task Lista_proveedores_y_acreedores_por_separado_o_juntos()
    {
        var e = await EscenarioAsync();
        var c = e.Cliente;

        var proveedores = await ListadoAsync(c, "?clase=Proveedores");
        proveedores.Titulo.Should().Be("Listado de proveedores");
        proveedores.Grupos.Single().Terceros.Select(l => l.Id).Should().Equal(e.Proveedor);

        var acreedores = await ListadoAsync(c, "?clase=acreedores");
        var gestoria = acreedores.Grupos.Single().Terceros.Should().ContainSingle().Subject;
        gestoria.Id.Should().Be(e.Acreedor);
        gestoria.EsAcreedor.Should().BeTrue();
        gestoria.TipoAcreedor.Should().Be("Profesional");
        gestoria.Email.Should().Be("despacho@gestoria.es");

        (await IdsAsync(c, "?clase=ProveedoresYAcreedores")).Should().Equal(e.Acreedor, e.Proveedor);
        (await IdsAsync(c, "?clase=ProveedoresYAcreedores&tipoAcreedor=Profesional")).Should().Equal(e.Acreedor);
    }

    [Theory]
    [InlineData("?clase=Bancos", "informe.clase_invalida")]
    [InlineData("?clase=1", "informe.clase_invalida")]
    [InlineData("?comercial=ana", "informe.comercial_invalido")]
    [InlineData("?zona=norte", "informe.zona_invalida")]
    [InlineData("?estado=vivos", "informe.estado_invalido")]
    [InlineData("?potenciales=quizas", "informe.potenciales_invalido")]
    [InlineData("?clase=Acreedores&tipoAcreedor=Notario", "informe.tipo_acreedor_invalido")]
    [InlineData("?agrupar=Estado", "informe.agrupacion_invalida")]
    [InlineData("?orden=Riesgo", "informe.orden_invalido")]
    [InlineData("?clase=Proveedores&zona=sin", "informe.filtro_solo_clientes")]
    [InlineData("?clase=Proveedores&agrupar=Comercial", "informe.filtro_solo_clientes")]
    [InlineData("?tipoAcreedor=Profesional", "informe.filtro_solo_acreedores")]
    [InlineData("?cpDesde=50000&cpHasta=46000", "informe.rango_invalido")]
    [InlineData("?altaDesde=2026-12-01&altaHasta=2026-01-01", "informe.rango_invalido")]
    public async Task Rechaza_filtros_invalidos(string consulta, string codigo)
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var r = await c.GetAsync(new Uri("/informes/terceros" + consulta, UriKind.Relative));

        r.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await r.Content.ReadFromJsonAsync<ProblemaResp>())!.Codigo.Should().Be(codigo);
        (await c.GetAsync(new Uri("/informes/terceros/pdf" + consulta, UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await c.GetAsync(new Uri("/informes/terceros/detalle/pdf" + consulta, UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await c.GetAsync(new Uri("/informes/terceros/csv" + consulta, UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Imprime_el_listado_y_el_detalle_y_exporta_el_csv_con_los_mismos_filtros()
    {
        var e = await EscenarioAsync();
        var c = e.Cliente;
        var fecha = DateTime.UtcNow.ToString("yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture);

        var pdf = await c.GetAsync(new Uri("/informes/terceros/pdf?agrupar=Zona", UriKind.Relative));
        pdf.StatusCode.Should().Be(HttpStatusCode.OK);
        pdf.Content.Headers.ContentType!.MediaType.Should().Be("application/pdf");
        pdf.Content.Headers.ContentDisposition!.FileName.Should().Contain($"listado-clientes-{fecha}.pdf");
        Encoding.ASCII.GetString((await pdf.Content.ReadAsByteArrayAsync())[..5]).Should().Be("%PDF-");

        var detalle = await c.GetAsync(new Uri("/informes/terceros/detalle/pdf?clase=Acreedores&unaPorPagina=true", UriKind.Relative));
        detalle.StatusCode.Should().Be(HttpStatusCode.OK, await detalle.Content.ReadAsStringAsync());
        detalle.Content.Headers.ContentType!.MediaType.Should().Be("application/pdf");
        detalle.Content.Headers.ContentDisposition!.FileName.Should().Contain($"detalle-acreedores-{fecha}.pdf");
        Encoding.ASCII.GetString((await detalle.Content.ReadAsByteArrayAsync())[..5]).Should().Be("%PDF-");

        var vacio = await c.GetAsync(new Uri("/informes/terceros/detalle/pdf?texto=nadie", UriKind.Relative));
        vacio.StatusCode.Should().Be(HttpStatusCode.OK, "sin terceros imprime la hoja con el aviso");

        var csv = await c.GetAsync(new Uri($"/informes/terceros/csv?comercial={e.Comercial}", UriKind.Relative));
        csv.StatusCode.Should().Be(HttpStatusCode.OK);
        csv.Content.Headers.ContentType!.MediaType.Should().Be("text/csv");
        csv.Content.Headers.ContentDisposition!.FileName.Should().Contain($"listado-clientes-{fecha}.csv");
        var bytes = await csv.Content.ReadAsByteArrayAsync();
        bytes[..3].Should().Equal(Encoding.UTF8.GetPreamble());
        var filas = Encoding.UTF8.GetString(bytes[3..]).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        filas[0].Should().StartWith("Código;Nombre;Nombre comercial;NIF;Domicilio;Código postal;Población;Provincia;País;Teléfono;Móvil;Email;Web;Contacto;Tipo;Comercial;Zona;");
        filas.Should().HaveCount(3);
        filas[1].Should().StartWith("10;Alfa Hostelería SL;").And.Contain(";963 512 400;").And.Contain(";facturas@alfa.es;https://www.alfa.es;Elena Navarro (Directora financiera);");
        filas[2].Should().StartWith("2;Beta Distribución SL;").And.Contain(";676 120 450;");
    }

    [Fact]
    public async Task Pide_informes_y_ver_esos_terceros_y_exportarlo_pide_exportar_datos()
    {
        var (owner, empresaId) = await Ayudas.ConEmpresaAsync(_fabrica);
        var ventas = await ConRolAsync(owner, empresaId, "Informes de ventas", "informe.leer", "cliente.leer");
        var soloInformes = await ConRolAsync(owner, empresaId, "Solo informes", "informe.leer");
        var sinInformes = await ConRolAsync(owner, empresaId, "Solo clientes", "cliente.leer");

        (await ventas.GetAsync(new Uri("/informes/terceros", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.OK);
        (await ventas.GetAsync(new Uri("/informes/terceros/pdf", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.OK);
        (await ventas.GetAsync(new Uri("/informes/terceros/detalle/pdf", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.OK);
        (await ventas.GetAsync(new Uri("/informes/terceros/csv", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var proveedores = await ventas.GetAsync(new Uri("/informes/terceros?clase=Proveedores", UriKind.Relative));
        proveedores.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await proveedores.Content.ReadFromJsonAsync<ProblemaResp>())!.Codigo.Should().Be("informe.terceros_sin_permiso");

        var clientes = await soloInformes.GetAsync(new Uri("/informes/terceros", UriKind.Relative));
        clientes.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await clientes.Content.ReadFromJsonAsync<ProblemaResp>())!.Codigo.Should().Be("informe.terceros_sin_permiso");

        (await sinInformes.GetAsync(new Uri("/informes/terceros", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}
