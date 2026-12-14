using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Pruebas de integración de las <b>vistas de informe</b> guardadas (CRUD + plantilla de empresa).</summary>
public sealed class VistasInformeEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public VistasInformeEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record RegistroPeticion(string Email, string Nombre, string Contrasena);

    private sealed record LoginPeticion(string Email, string Contrasena);

    private sealed record LoginRespuesta(string Token);

    private sealed record CrearEmpresaPeticion(string Nif, string RazonSocial);

    private sealed record EmpresaDto(Guid Id, string Nif, string RazonSocial);

    private sealed record SeleccionRespuesta(string Token, Guid EmpresaId);

    private sealed record VistaDto(Guid Id, string Pantalla, string Nombre, string ConfiguracionJson, bool Compartida, bool Predeterminada, bool Mia);

    private sealed record CrearVistaPeticion(string Pantalla, string Nombre, string Configuracion, bool Compartir, bool Predeterminada);

    private sealed record ActualizarVistaPeticion(string Nombre, string Configuracion, bool Predeterminada);

    private static int _contadorNif = 60_000_000;

    private static string EmailUnico() => $"u{Guid.NewGuid():N}@ejemplo.com";

    private static string GenerarNif()
    {
        const string letras = "TRWAGMYFPDXBNJZSQVHLCKE";
        var numero = System.Threading.Interlocked.Increment(ref _contadorNif) % 100_000_000;
        return $"{numero:D8}{letras[numero % 23]}";
    }

    /// <summary>Registra, crea empresa y la selecciona, devolviendo un cliente con empresa activa.</summary>
    private async Task<HttpClient> ClienteConEmpresaAsync()
    {
        var cliente = _fabrica.CreateClient();
        var email = EmailUnico();
        await cliente.PostAsJsonAsync("/auth/registro", new RegistroPeticion(email, "Ana", "contrasena123"));
        var login = await cliente.PostAsJsonAsync("/auth/login", new LoginPeticion(email, "contrasena123"));
        var token = (await login.Content.ReadFromJsonAsync<LoginRespuesta>())!.Token;
        cliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var crear = await cliente.PostAsJsonAsync("/empresas", new CrearEmpresaPeticion(GenerarNif(), "Mi Empresa SL"));
        var empresa = await crear.Content.ReadFromJsonAsync<EmpresaDto>();
        var seleccion = await cliente.PostAsync(new Uri($"/empresas/{empresa!.Id}/seleccionar", UriKind.Relative), content: null);
        var alcance = await seleccion.Content.ReadFromJsonAsync<SeleccionRespuesta>();
        cliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", alcance!.Token);
        return cliente;
    }

    [Fact]
    public async Task Crear_listar_actualizar_y_eliminar_una_vista_privada()
    {
        var cliente = await ClienteConEmpresaAsync();

        var crear = await cliente.PostAsJsonAsync("/informes/vistas",
            new CrearVistaPeticion("pagos", "Pendientes grandes", "{\"grupo\":\"estado\"}", Compartir: false, Predeterminada: true));
        crear.StatusCode.Should().Be(HttpStatusCode.OK);
        var creada = await crear.Content.ReadFromJsonAsync<VistaDto>();
        creada!.Mia.Should().BeTrue();
        creada.Compartida.Should().BeFalse();
        creada.Predeterminada.Should().BeTrue();

        var lista = await cliente.GetFromJsonAsync<List<VistaDto>>("/informes/vistas?pantalla=pagos");
        lista.Should().ContainSingle(v => v.Id == creada.Id && v.Nombre == "Pendientes grandes");

        var actualizar = await cliente.PutAsJsonAsync($"/informes/vistas/{creada.Id}",
            new ActualizarVistaPeticion("Pendientes XXL", "{\"grupo\":\"proveedor\"}", Predeterminada: false));
        actualizar.StatusCode.Should().Be(HttpStatusCode.OK);
        var tras = await actualizar.Content.ReadFromJsonAsync<VistaDto>();
        tras!.Nombre.Should().Be("Pendientes XXL");
        tras.ConfiguracionJson.Should().Contain("proveedor");

        var borrar = await cliente.DeleteAsync($"/informes/vistas/{creada.Id}");
        borrar.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var vacia = await cliente.GetFromJsonAsync<List<VistaDto>>("/informes/vistas?pantalla=pagos");
        vacia.Should().BeEmpty();
    }

    [Fact]
    public async Task Compartir_crea_una_plantilla_de_empresa()
    {
        var cliente = await ClienteConEmpresaAsync();

        var crear = await cliente.PostAsJsonAsync("/informes/vistas",
            new CrearVistaPeticion("facturas", "Plantilla IVA", "{\"aggs\":{\"total\":\"suma\"}}", Compartir: true, Predeterminada: false));
        crear.StatusCode.Should().Be(HttpStatusCode.OK);
        var creada = await crear.Content.ReadFromJsonAsync<VistaDto>();
        creada!.Compartida.Should().BeTrue();

        var lista = await cliente.GetFromJsonAsync<List<VistaDto>>("/informes/vistas?pantalla=facturas");
        lista.Should().ContainSingle(v => v.Id == creada.Id && v.Compartida);
    }

    [Fact]
    public async Task Crear_vista_con_nombre_vacio_devuelve_400()
    {
        var cliente = await ClienteConEmpresaAsync();

        var crear = await cliente.PostAsJsonAsync("/informes/vistas",
            new CrearVistaPeticion("pagos", "   ", "{}", Compartir: false, Predeterminada: false));

        crear.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
}
