using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Pruebas de integración de los <b>roles a medida</b> y la <b>segregación de funciones</b>: un usuario
/// con un rol limitado solo puede hacer lo que su rol concede.
/// </summary>
public sealed class RolesEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public RolesEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record RolResp(string Codigo, string Nombre, bool EsSistema, string[] Permisos);
    private sealed record LoginResp(string Token);
    private sealed record SeleccionResp(string Token, Guid EmpresaId);

    [Fact]
    public async Task Lista_los_tres_roles_predefinidos_y_el_catalogo_de_permisos()
    {
        var (owner, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var roles = await owner.GetFromJsonAsync<List<RolResp>>("/roles");
        roles.Should().Contain(r => r.Codigo == "propietario" && r.EsSistema);
        roles.Should().Contain(r => r.Codigo == "usuario" && r.EsSistema);
        roles.Should().Contain(r => r.Codigo == "solo_lectura" && r.EsSistema);

        var permisos = await owner.GetFromJsonAsync<List<Dictionary<string, string>>>("/permisos");
        permisos.Should().Contain(p => p["codigo"] == "factura.emitir");
    }

    [Fact]
    public async Task No_se_puede_crear_un_rol_sin_permisos_ni_duplicar_nombre()
    {
        var (owner, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        (await owner.PostAsJsonAsync("/roles", new { Nombre = "Vacío", Permisos = Array.Empty<string>() }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);

        (await owner.PostAsJsonAsync("/roles", new { Nombre = "Almacén", Permisos = new[] { "inventario.leer" } }))
            .StatusCode.Should().Be(HttpStatusCode.Created);
        (await owner.PostAsJsonAsync("/roles", new { Nombre = "almacén", Permisos = new[] { "inventario.leer" } }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest); // nombre duplicado
    }

    [Fact]
    public async Task Un_rol_a_medida_limita_lo_que_el_usuario_puede_hacer()
    {
        var (owner, empresaId) = await Ayudas.ConEmpresaAsync(_fabrica);

        // Rol a medida que solo deja VER facturas.
        var rol = await (await owner.PostAsJsonAsync("/roles", new { Nombre = "Lectura de facturas", Permisos = new[] { "factura.leer" } }))
            .Content.ReadFromJsonAsync<RolResp>();

        // Segundo usuario registrado (con contraseña).
        var email2 = Ayudas.EmailUnico();
        var cli2 = _fabrica.CreateClient();
        await cli2.PostAsJsonAsync("/auth/registro", new { Email = email2, Nombre = "Dos", Contrasena = "contrasena123" });

        // El propietario lo invita con el rol a medida.
        var invitar = await owner.PostAsJsonAsync("/usuarios/invitar", new { Email = email2, Nombre = "Dos", Rol = rol!.Codigo });
        invitar.IsSuccessStatusCode.Should().BeTrue();

        // El usuario entra y selecciona la empresa: su token lleva solo los permisos del rol.
        var login = await (await cli2.PostAsJsonAsync("/auth/login", new { Email = email2, Contrasena = "contrasena123" })).Content.ReadFromJsonAsync<LoginResp>();
        cli2.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login!.Token);
        var sel = await (await cli2.PostAsync(new Uri($"/empresas/{empresaId}/seleccionar", UriKind.Relative), null)).Content.ReadFromJsonAsync<SeleccionResp>();
        cli2.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", sel!.Token);

        // Puede VER facturas (tiene factura.leer)…
        (await cli2.GetAsync(new Uri("/facturas", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.OK);
        // …pero NO emitir (no tiene factura.emitir)…
        (await cli2.PostAsJsonAsync("/facturas", new { ClienteId = Guid.NewGuid(), Lineas = new[] { new { Cantidad = 1m, Descripcion = "x", PrecioUnitario = 1m, CodigoIva = "IVA21" } } }))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        // …ni gestionar roles/usuarios (no tiene usuario.gestionar).
        (await cli2.GetAsync(new Uri("/roles", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // El propietario sí puede gestionar roles.
        (await owner.GetAsync(new Uri("/roles", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task No_se_puede_borrar_un_rol_en_uso()
    {
        var (owner, empresaId) = await Ayudas.ConEmpresaAsync(_fabrica);
        var rol = await (await owner.PostAsJsonAsync("/roles", new { Nombre = "Comercial", Permisos = new[] { "factura.leer", "factura.crear" } }))
            .Content.ReadFromJsonAsync<RolResp>();

        var email2 = Ayudas.EmailUnico();
        var cli2 = _fabrica.CreateClient();
        await cli2.PostAsJsonAsync("/auth/registro", new { Email = email2, Nombre = "Dos", Contrasena = "contrasena123" });
        await owner.PostAsJsonAsync("/usuarios/invitar", new { Email = email2, Nombre = "Dos", Rol = rol!.Codigo });

        var borrar = await owner.DeleteAsync(new Uri("/roles/" + rol.Codigo, UriKind.Relative));
        borrar.StatusCode.Should().Be(HttpStatusCode.BadRequest); // está en uso
    }

    /// <summary>Crea un rol a medida, invita a un usuario con él y devuelve su cliente autenticado y con empresa.</summary>
    private async Task<HttpClient> ClienteConRolAsync(HttpClient owner, Guid empresaId, string nombre, params string[] permisos)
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
    public async Task Los_endpoints_de_lectura_de_maestros_exigen_su_permiso()
    {
        var (owner, empresaId) = await Ayudas.ConEmpresaAsync(_fabrica);

        // Un rol que solo ve facturas NO puede leer el maestro de artículos ni el de clientes.
        var soloFacturas = await ClienteConRolAsync(owner, empresaId, "Solo facturas", "factura.leer");
        (await soloFacturas.GetAsync(new Uri("/productos", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await soloFacturas.GetAsync(new Uri("/clientes", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Gestionar_un_area_implica_poder_leerla()
    {
        var (owner, empresaId) = await Ayudas.ConEmpresaAsync(_fabrica);

        // Un rol con «gestionar artículos» (sin «ver artículos» explícito) puede leer el maestro:
        // la lectura es implícita al poder gestionar.
        var gestorArticulos = await ClienteConRolAsync(owner, empresaId, "Gestor de artículos", "producto.gestionar");
        (await gestorArticulos.GetAsync(new Uri("/productos", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.OK);
        // …pero no puede leer clientes (no gestiona esa área).
        (await gestorArticulos.GetAsync(new Uri("/clientes", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}
