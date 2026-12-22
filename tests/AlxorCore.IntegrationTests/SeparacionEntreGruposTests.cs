using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Lo que la aplicación hace sin empresa elegida o para todas a la vez (alta de empresas, claves de API, procesos en
/// segundo plano) sigue funcionando con la base de datos separando los datos, y no abre la puerta a otro grupo.
/// </summary>
public sealed class SeparacionEntreGruposTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public SeparacionEntreGruposTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record ProblemaResp(string? Codigo);
    private sealed record EmpresaResp(Guid Id, string Nif, string RazonSocial);
    private sealed record SeleccionResp(string Token);
    private sealed record ClaveCreada(Guid Id, string Secreto);
    private sealed record ClaveResp(Guid Id, DateTimeOffset? UltimoUsoEn);
    private sealed record ClienteResp(Guid Id, string Nombre);
    private sealed record EntregaResp(string Evento, string Estado);
    private sealed record FacturaResp(Guid Id, decimal Total);

    private static async Task<Guid> GrupoAsync(HttpClient c) => (await c.GetFromJsonAsync<IdResp>("/grupos/actual"))!.Id;

    private static async Task<Guid> CrearClienteAsync(HttpClient c, string nombre)
    {
        var r = await c.PostAsJsonAsync("/clientes", new { Nombre = nombre, NifFiscal = "12345678Z" });
        r.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await r.Content.ReadFromJsonAsync<IdResp>())!.Id;
    }

    [Fact]
    public async Task No_se_puede_crear_una_empresa_en_el_grupo_de_otros()
    {
        var (a, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var grupo = await GrupoAsync(a);
        var intruso = await Ayudas.AutenticadoAsync(_fabrica);

        var r = await intruso.PostAsJsonAsync("/empresas", new { Nif = Ayudas.GenerarNif(), RazonSocial = "Intrusa SL", GrupoId = grupo });
        r.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await r.Content.ReadFromJsonAsync<ProblemaResp>())!.Codigo.Should().Be("grupo.sin_acceso");

        // Tampoco con una empresa propia elegida, que es de otro grupo.
        var (b, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await b.PostAsJsonAsync("/empresas", new { Nif = Ayudas.GenerarNif(), RazonSocial = "Intrusa SL", GrupoId = grupo }))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Para_anadir_una_empresa_al_grupo_hace_falta_poder_cambiar_sus_ajustes()
    {
        var (admin, empresa) = await Ayudas.ConEmpresaAsync(_fabrica);
        var grupo = await GrupoAsync(admin);
        var email = Ayudas.EmailUnico();
        var usuario = _fabrica.CreateClient();
        await usuario.PostAsJsonAsync("/auth/registro", new { Email = email, Nombre = "Consulta", Contrasena = "contrasena123" });
        (await admin.PostAsJsonAsync("/usuarios/invitar", new { Email = email, Nombre = "Consulta", Rol = "usuario" })).IsSuccessStatusCode.Should().BeTrue();
        var login = await (await usuario.PostAsJsonAsync("/auth/login", new { Email = email, Contrasena = "contrasena123" }))
            .Content.ReadFromJsonAsync<SeleccionResp>();
        usuario.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login!.Token);
        var seleccion = await (await usuario.PostAsync(new Uri($"/empresas/{empresa}/seleccionar", UriKind.Relative), null))
            .Content.ReadFromJsonAsync<SeleccionResp>();
        usuario.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", seleccion!.Token);

        (await usuario.PostAsJsonAsync("/empresas", new { Nif = Ayudas.GenerarNif(), RazonSocial = "Otra SL", GrupoId = grupo }))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await admin.PostAsJsonAsync("/empresas", new { Nif = Ayudas.GenerarNif(), RazonSocial = "Filial SL", GrupoId = grupo }))
            .StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Un_nif_no_se_repite_aunque_la_otra_empresa_sea_de_otro_grupo()
    {
        var a = await Ayudas.AutenticadoAsync(_fabrica);
        var nif = Ayudas.GenerarNif();
        (await a.PostAsJsonAsync("/empresas", new { Nif = nif, RazonSocial = "Primera SL" })).StatusCode.Should().Be(HttpStatusCode.Created);

        var b = await Ayudas.AutenticadoAsync(_fabrica);
        var r = await b.PostAsJsonAsync("/empresas", new { Nif = nif, RazonSocial = "Segunda SL" });

        r.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await r.Content.ReadFromJsonAsync<ProblemaResp>())!.Codigo.Should().Be("empresa.nif_en_uso");
        (await b.GetFromJsonAsync<List<EmpresaResp>>("/empresas")).Should().BeEmpty();
        (await a.GetFromJsonAsync<List<EmpresaResp>>("/empresas")).Should().ContainSingle(e => e.Nif == nif);
    }

    [Fact]
    public async Task La_clave_de_api_da_los_datos_de_su_empresa_y_apunta_su_uso()
    {
        var (a, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await CrearClienteAsync(a, "Cliente de A");
        var (b, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await CrearClienteAsync(b, "Cliente de B");
        var clave = (await (await a.PostAsJsonAsync("/integraciones/claves", new { Nombre = "Tienda" })).Content.ReadFromJsonAsync<ClaveCreada>())!;

        var publico = _fabrica.CreateClient();
        publico.DefaultRequestHeaders.Add("X-Api-Key", clave.Secreto);
        var clientes = await publico.GetFromJsonAsync<List<ClienteResp>>("/api/v1/clientes");

        clientes.Should().ContainSingle().Which.Nombre.Should().Be("Cliente de A");
        (await a.GetFromJsonAsync<List<ClaveResp>>("/integraciones/claves")).Should().ContainSingle(c => c.UltimoUsoEn != null);
    }

    [Fact]
    public async Task Los_procesos_en_segundo_plano_atienden_a_todas_las_empresas()
    {
        var empresas = new List<HttpClient>();
        for (var i = 0; i < 2; i++)
        {
            var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
            (await c.PostAsJsonAsync("/integraciones/webhooks", new { Url = "https://ejemplo.test/hook", Eventos = new[] { "factura.emitida" } }))
                .StatusCode.Should().Be(HttpStatusCode.Created);
            (await c.PostAsJsonAsync("/facturas-recurrentes", new
            {
                Nombre = "Cuota",
                ClienteId = await CrearClienteAsync(c, "Abonado"),
                Periodicidad = "Anual",
                PrimeraEmision = DateTime.UtcNow.AddDays(-1).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                Lineas = new[] { new { Cantidad = 1m, Descripcion = "Cuota", PrecioUnitario = 100m, CodigoIva = "IVA21" } },
            })).StatusCode.Should().Be(HttpStatusCode.Created);
            empresas.Add(c);
        }

        // Otra instancia de la API con los procesos encendidos; no migra al arrancar, como en producción.
        await using var conProcesos = _fabrica.WithWebHostBuilder(b => b.ConfigureAppConfiguration((_, c) =>
            c.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["FacturacionRecurrente:Activo"] = "true",
                ["FacturacionRecurrente:RetardoInicial"] = "00:00:00",
                ["Webhooks:Activo"] = "true",
                ["Webhooks:RetardoInicial"] = "00:00:00",
                ["Webhooks:Intervalo"] = "00:00:00.500",
            })));
        _ = conProcesos.CreateClient();

        foreach (var c in empresas)
        {
            var entregas = new List<EntregaResp>();
            for (var intento = 0; intento < 60 && !entregas.Any(e => e.Estado == "Entregada"); intento++)
            {
                await Task.Delay(250);
                entregas = (await c.GetFromJsonAsync<List<EntregaResp>>("/integraciones/webhooks/entregas"))!;
            }

            (await c.GetFromJsonAsync<List<FacturaResp>>("/facturas")).Should().ContainSingle().Which.Total.Should().Be(121m);
            entregas.Should().ContainSingle(e => e.Evento == "factura.emitida" && e.Estado == "Entregada");
        }
    }
}
