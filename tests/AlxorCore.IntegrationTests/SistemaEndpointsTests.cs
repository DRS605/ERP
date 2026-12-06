using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Pruebas de integración del módulo <b>Sistema</b>: estado general y copias de seguridad. Como una
/// copia es de toda la base de datos, estos endpoints son sólo para el administrador de la plataforma.
/// </summary>
public sealed class SistemaEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public SistemaEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record RegistroPeticion(string Email, string Nombre, string Contrasena);
    private sealed record LoginPeticion(string Email, string Contrasena);
    private sealed record LoginRespuesta(string Token);
    private sealed record EstadoResp(string Version, bool BaseDatosOk, long TamanoBaseDatosBytes, int Empresas, bool CopiasAutomaticas, string CarpetaCopias);

    [Fact]
    public async Task Un_usuario_normal_no_puede_ver_el_estado_del_sistema()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var respuesta = await cliente.GetAsync(new Uri("/sistema/estado", UriKind.Relative));

        respuesta.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task El_administrador_ve_un_estado_del_sistema_coherente()
    {
        var email = $"admin-{Guid.NewGuid():N}@sistema.test";
        var fabricaAdmin = _fabrica.WithWebHostBuilder(b =>
            b.ConfigureAppConfiguration((_, cfg) => cfg.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Plataforma:Administradores:0"] = email,
            })));

        var cliente = fabricaAdmin.CreateClient();
        await cliente.PostAsJsonAsync("/auth/registro", new RegistroPeticion(email, "Admin", "contrasena123"));
        var login = await cliente.PostAsJsonAsync("/auth/login", new LoginPeticion(email, "contrasena123"));
        var datos = await login.Content.ReadFromJsonAsync<LoginRespuesta>();
        cliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", datos!.Token);

        var estado = await cliente.GetFromJsonAsync<EstadoResp>("/sistema/estado");

        estado.Should().NotBeNull();
        estado!.BaseDatosOk.Should().BeTrue();
        estado.TamanoBaseDatosBytes.Should().BeGreaterThan(0);
        estado.Version.Should().NotBeNullOrWhiteSpace();
        estado.CarpetaCopias.Should().NotBeNullOrWhiteSpace();
    }
}
