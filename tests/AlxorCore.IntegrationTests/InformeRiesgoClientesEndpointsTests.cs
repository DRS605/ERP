using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Informe de riesgo de clientes (T7e2b): GET /informes/riesgo-clientes filtra por comercial, zona, tipo, estado,
/// vencido, límite, bloqueos y bajas, agrupa con subtotales y ordena; /pdf lo imprime y /csv lo exporta.
/// </summary>
public sealed class InformeRiesgoClientesEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;
    public InformeRiesgoClientesEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record TerceroResp(Guid Id, Guid? SujetoId);
    private sealed record RolResp(string Codigo);
    private sealed record LoginResp(string Token);
    private sealed record SeleccionResp(string Token, Guid EmpresaId);
    private sealed record ProblemaResp(string? Title, string? Codigo);

    private sealed record LineaResp(Guid ClienteId, string? Codigo, string Nombre, Guid? ComercialId, string? Comercial, Guid? ZonaId, string? Zona,
        string? Tipo, bool Activo, decimal? Limite, decimal Vencido, int DiasVencido, decimal PorVencer, decimal Riesgo, decimal? Disponible,
        decimal? PorcentajeConsumido, string Estado, string? Bloqueo, string? MotivoBloqueo);
    private sealed record TotalesResp(int Clientes, decimal Limite, decimal Vencido, decimal PorVencer, decimal Riesgo, int Superados,
        int CercaDelLimite, int ConVencido, int Bloqueados);
    private sealed record GrupoResp(string Clave, string Nombre, List<LineaResp> Clientes, TotalesResp Totales);
    private sealed record InformeResp(DateOnly ALaFecha, string Agrupacion, List<string> Filtros, List<GrupoResp> Grupos, TotalesResp Totales);

    private sealed record Escenario(HttpClient Cliente, Guid EmpresaId, Guid Comercial, Guid Zona, Guid Alfa, Guid Beta, Guid Gamma, Guid Delta);

    private static async Task<Guid> IdAsync(HttpResponseMessage r)
    {
        r.StatusCode.Should().Be(HttpStatusCode.Created, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<IdResp>())!.Id;
    }

    private static Task<HttpResponseMessage> FacturaAsync(HttpClient c, Guid clienteId, decimal precio, DateOnly? fecha = null, int dias = 30) =>
        c.PostAsJsonAsync("/facturas", new
        {
            ClienteId = clienteId,
            FechaEmision = fecha,
            DiasVencimiento = dias,
            Lineas = new[] { new { Cantidad = 1m, Descripcion = "Servicio", PrecioUnitario = precio, CodigoIva = "IVA21" } },
        });

    /// <summary>
    /// Alfa (Ana Vega, Ruta Norte, Hostelería, límite 1.000): 121 vencidos hace 30 días y un aviso de ventas.
    /// Beta (Ana Vega, límite 100): 242 por vencer, límite superado.
    /// Gamma (sin comercial ni zona, sin límite): 60,50 por vencer.
    /// Delta (Ana Vega, límite 500): dada de baja, sin riesgo.
    /// </summary>
    private async Task<Escenario> EscenarioAsync()
    {
        var (c, empresaId) = await Ayudas.ConEmpresaAsync(_fabrica);
        var hoy = DateOnly.FromDateTime(DateTime.UtcNow);
        var comercial = await IdAsync(await c.PostAsJsonAsync("/comerciales", new { Nombre = "Ana Vega", ComisionPorcentaje = 3m }));
        var zona = await IdAsync(await c.PostAsJsonAsync("/zonas-reparto", new { Nombre = "Ruta Norte", Orden = 1 }));
        await IdAsync(await c.PostAsJsonAsync("/tipos-tercero", new { Nombre = "Hostelería", Ambito = "Cliente" }));

        var alfa = await IdAsync(await c.PostAsJsonAsync("/clientes", new
        {
            Nombre = "Alfa Hostelería SL", NifFiscal = Ayudas.GenerarNif(), Tipo = "Hostelería", LimiteRiesgo = 1000m,
            ComercialId = comercial, ZonaRepartoId = zona,
        }));
        var beta = await IdAsync(await c.PostAsJsonAsync("/clientes", new
        {
            Nombre = "Beta Distribución SL", NifFiscal = Ayudas.GenerarNif(), LimiteRiesgo = 100m, ComercialId = comercial,
        }));
        var gamma = await IdAsync(await c.PostAsJsonAsync("/clientes", new { Nombre = "Gamma Talleres SA", NifFiscal = Ayudas.GenerarNif() }));
        var delta = await IdAsync(await c.PostAsJsonAsync("/clientes", new
        {
            Nombre = "Delta Cerrada SL", NifFiscal = Ayudas.GenerarNif(), LimiteRiesgo = 500m, ComercialId = comercial,
        }));

        (await FacturaAsync(c, alfa, 100m, hoy.AddDays(-60))).StatusCode.Should().Be(HttpStatusCode.Created);
        (await FacturaAsync(c, beta, 200m)).StatusCode.Should().Be(HttpStatusCode.Created);
        (await FacturaAsync(c, gamma, 50m)).StatusCode.Should().Be(HttpStatusCode.Created);

        var sujetoAlfa = (await c.GetFromJsonAsync<TerceroResp>($"/clientes/{alfa}"))!.SujetoId;
        (await c.PostAsJsonAsync($"/sujetos/{sujetoAlfa}/bloqueos", new { Proceso = "Ventas", Nivel = "Aviso", Motivo = "Revisar el riesgo" }))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        (await c.PostAsync(new Uri($"/clientes/{delta}/baja", UriKind.Relative), null)).IsSuccessStatusCode.Should().BeTrue();

        return new Escenario(c, empresaId, comercial, zona, alfa, beta, gamma, delta);
    }

    private static async Task<InformeResp> InformeAsync(HttpClient c, string consulta = "")
    {
        var r = await c.GetAsync(new Uri("/informes/riesgo-clientes" + consulta, UriKind.Relative));
        r.StatusCode.Should().Be(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<InformeResp>())!;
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
    public async Task Sin_filtros_reune_los_clientes_activos_con_riesgo_o_limite_y_los_totaliza()
    {
        var e = await EscenarioAsync();

        var informe = await InformeAsync(e.Cliente);

        informe.Agrupacion.Should().Be("Ninguna");
        informe.Filtros.Should().BeEmpty();
        var lineas = informe.Grupos.Should().ContainSingle().Subject.Clientes;
        lineas.Select(l => l.ClienteId).Should().Equal(e.Beta, e.Alfa, e.Gamma);

        var alfa = lineas.Single(l => l.ClienteId == e.Alfa);
        alfa.Comercial.Should().Be("Ana Vega");
        alfa.Zona.Should().Be("Ruta Norte");
        alfa.Tipo.Should().Be("Hostelería");
        alfa.Vencido.Should().Be(121m);
        alfa.DiasVencido.Should().Be(30);
        alfa.Riesgo.Should().Be(121m);
        alfa.Disponible.Should().Be(879m);
        alfa.Estado.Should().Be("Holgado");
        alfa.Bloqueo.Should().Be("Aviso");
        alfa.MotivoBloqueo.Should().Be("Revisar el riesgo");

        var beta = lineas.Single(l => l.ClienteId == e.Beta);
        beta.PorVencer.Should().Be(242m);
        beta.Estado.Should().Be("Superado");
        beta.PorcentajeConsumido.Should().Be(242m);
        beta.Zona.Should().BeNull();

        lineas.Single(l => l.ClienteId == e.Gamma).Estado.Should().Be("SinLimite");

        informe.Totales.Clientes.Should().Be(3);
        informe.Totales.Riesgo.Should().Be(423.5m);
        informe.Totales.Vencido.Should().Be(121m);
        informe.Totales.Limite.Should().Be(1100m);
        informe.Totales.Superados.Should().Be(1);
        informe.Totales.ConVencido.Should().Be(1);
        informe.Totales.Bloqueados.Should().Be(1);
    }

    [Fact]
    public async Task Filtra_por_comercial_zona_tipo_estado_vencido_y_bajas()
    {
        var e = await EscenarioAsync();
        var c = e.Cliente;

        var porComercial = await InformeAsync(c, $"?comercial={e.Comercial}");
        porComercial.Grupos.Single().Clientes.Select(l => l.ClienteId).Should().BeEquivalentTo([e.Alfa, e.Beta]);
        porComercial.Filtros.Should().Contain("Comercial: Ana Vega");

        (await InformeAsync(c, "?comercial=sin")).Grupos.Single().Clientes.Select(l => l.ClienteId).Should().Equal(e.Gamma);
        (await InformeAsync(c, $"?zona={e.Zona}")).Grupos.Single().Clientes.Select(l => l.ClienteId).Should().Equal(e.Alfa);
        (await InformeAsync(c, "?zona=sin")).Grupos.Single().Clientes.Select(l => l.ClienteId).Should().BeEquivalentTo([e.Beta, e.Gamma]);
        (await InformeAsync(c, "?tipo=hostelería")).Grupos.Single().Clientes.Select(l => l.ClienteId).Should().Equal(e.Alfa);
        (await InformeAsync(c, "?estados=Superado,SinLimite")).Grupos.Single().Clientes.Select(l => l.ClienteId).Should().Equal(e.Beta, e.Gamma);
        (await InformeAsync(c, "?soloVencido=true&diasMinimo=30")).Grupos.Single().Clientes.Select(l => l.ClienteId).Should().Equal(e.Alfa);
        (await InformeAsync(c, "?diasMinimo=31")).Grupos.Single().Clientes.Should().BeEmpty();
        (await InformeAsync(c, "?soloBloqueados=true")).Grupos.Single().Clientes.Select(l => l.ClienteId).Should().Equal(e.Alfa);
        (await InformeAsync(c, "?soloLimite=true&riesgoMinimo=200")).Grupos.Single().Clientes.Select(l => l.ClienteId).Should().Equal(e.Beta);

        var conBajas = await InformeAsync(c, "?bajas=true&orden=Nombre");
        conBajas.Grupos.Single().Clientes.Select(l => l.ClienteId).Should().Equal(e.Alfa, e.Beta, e.Delta, e.Gamma);
        conBajas.Grupos.Single().Clientes.Single(l => l.ClienteId == e.Delta).Activo.Should().BeFalse();
        conBajas.Filtros.Should().Contain("Incluye bajas");
    }

    [Fact]
    public async Task Agrupa_por_comercial_con_subtotales_y_sin_comercial_al_final()
    {
        var e = await EscenarioAsync();

        var informe = await InformeAsync(e.Cliente, "?agrupar=Comercial&orden=Riesgo");

        informe.Agrupacion.Should().Be("Comercial");
        informe.Grupos.Select(g => g.Nombre).Should().Equal("Ana Vega", "Sin comercial");
        var ana = informe.Grupos[0];
        ana.Clave.Should().Be(e.Comercial.ToString());
        ana.Clientes.Select(l => l.ClienteId).Should().Equal(e.Beta, e.Alfa);
        ana.Totales.Clientes.Should().Be(2);
        ana.Totales.Riesgo.Should().Be(363m);
        ana.Totales.Limite.Should().Be(1100m);
        informe.Grupos[1].Clave.Should().Be("sin");
        informe.Grupos[1].Totales.Riesgo.Should().Be(60.5m);
        informe.Totales.Riesgo.Should().Be(423.5m);

        var porEstado = await InformeAsync(e.Cliente, "?agrupar=Estado");
        porEstado.Grupos.Select(g => g.Nombre).Should().Equal("Límite superado", "Holgado", "Sin límite");
    }

    [Theory]
    [InlineData("?agrupar=Provincia", "informe.agrupacion_invalida")]
    [InlineData("?orden=Mayor", "informe.orden_invalido")]
    [InlineData("?estados=Superado,Rojo", "informe.estado_invalido")]
    [InlineData("?estados=1", "informe.estado_invalido")]
    [InlineData("?comercial=ana", "informe.comercial_invalido")]
    [InlineData("?zona=norte", "informe.zona_invalida")]
    [InlineData("?riesgoMinimo=-5", "informe.minimo_invalido")]
    public async Task Rechaza_filtros_invalidos(string consulta, string codigo)
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var r = await c.GetAsync(new Uri("/informes/riesgo-clientes" + consulta, UriKind.Relative));

        r.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await r.Content.ReadFromJsonAsync<ProblemaResp>())!.Codigo.Should().Be(codigo);
        (await c.GetAsync(new Uri("/informes/riesgo-clientes/pdf" + consulta, UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Imprime_el_pdf_y_exporta_el_csv_con_los_mismos_filtros()
    {
        var e = await EscenarioAsync();
        var c = e.Cliente;
        var fecha = DateTime.UtcNow.ToString("yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture);

        var pdf = await c.GetAsync(new Uri("/informes/riesgo-clientes/pdf?agrupar=Comercial", UriKind.Relative));
        pdf.StatusCode.Should().Be(HttpStatusCode.OK);
        pdf.Content.Headers.ContentType!.MediaType.Should().Be("application/pdf");
        pdf.Content.Headers.ContentDisposition!.FileName.Should().Contain($"riesgo-clientes-{fecha}.pdf");
        Encoding.ASCII.GetString((await pdf.Content.ReadAsByteArrayAsync())[..5]).Should().Be("%PDF-");

        var csv = await c.GetAsync(new Uri($"/informes/riesgo-clientes/csv?comercial={e.Comercial}", UriKind.Relative));
        csv.StatusCode.Should().Be(HttpStatusCode.OK);
        csv.Content.Headers.ContentType!.MediaType.Should().Be("text/csv");
        csv.Content.Headers.ContentDisposition!.FileName.Should().Contain($"riesgo-clientes-{fecha}.csv");
        var bytes = await csv.Content.ReadAsByteArrayAsync();
        bytes[..3].Should().Equal(Encoding.UTF8.GetPreamble());
        var filas = Encoding.UTF8.GetString(bytes[3..]).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        filas[0].Should().StartWith("Grupo;Código;Cliente;Población;Comercial;Zona;Tipo;Activo;Límite;");
        filas.Should().HaveCount(3);
        filas.Should().Contain(f => f.Contains(";Alfa Hostelería SL;") && f.Contains(";121,00;30;") && f.Contains(";Aviso;Revisar el riesgo"));
        filas.Should().Contain(f => f.Contains(";Beta Distribución SL;") && f.Contains(";Límite superado;"));
    }

    [Fact]
    public async Task Leer_el_informe_pide_informes_y_exportarlo_pide_exportar_datos()
    {
        var (owner, empresaId) = await Ayudas.ConEmpresaAsync(_fabrica);
        var lector = await ConRolAsync(owner, empresaId, "Lector de informes", "informe.leer");
        var sinInformes = await ConRolAsync(owner, empresaId, "Solo clientes", "cliente.leer");

        (await lector.GetAsync(new Uri("/informes/riesgo-clientes", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.OK);
        (await lector.GetAsync(new Uri("/informes/riesgo-clientes/pdf", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.OK);
        (await lector.GetAsync(new Uri("/informes/riesgo-clientes/csv", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await sinInformes.GetAsync(new Uri("/informes/riesgo-clientes", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}
