using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Pruebas de integración de los <b>avisos internos</b> (envío entre miembros, bandeja y leído).</summary>
public sealed class AvisosEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public AvisosEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record RegistroPeticion(string Email, string Nombre, string Contrasena);

    private sealed record LoginPeticion(string Email, string Contrasena);

    private sealed record LoginRespuesta(string Token);

    private sealed record CrearEmpresaPeticion(string Nif, string RazonSocial);

    private sealed record EmpresaDto(Guid Id, string Nif, string RazonSocial);

    private sealed record EmpresaResumen(Guid Id, string Nif, string RazonSocial, string RolCodigo);

    private sealed record SeleccionRespuesta(string Token, Guid EmpresaId);

    private sealed record InvitarPeticion(string Email, string? Nombre, string Rol);

    private sealed record MiembroDto(Guid UsuarioId, string Email, string Nombre, bool EmailVerificado, string Rol, string RolNombre, string Estado, bool EsYo);

    private sealed record EnviarAvisoPeticion(Guid ParaUsuarioId, string Asunto, string Mensaje, string? Prioridad, string? RefTipo, string? RefId, string? RefTexto, string? RefRuta);

    private sealed record AvisoVista(Guid Id, Guid DeUsuarioId, string DeNombre, Guid ParaUsuarioId, string ParaNombre, string Asunto, string Mensaje, string Prioridad, string? RefTipo, string? RefId, string? RefTexto, string? RefRuta, Guid? LoteId, string? DestinoEtiqueta, Guid HiloId, bool Leido, DateTimeOffset CreadoEn);

    private sealed record ResponderPeticion(string Mensaje, string? Prioridad = null);

    private sealed record NoLeidos(int Total);

    private sealed record EnviarRolPeticion(string ParaRol, string Asunto, string Mensaje);

    private sealed record EnvioRol(int Enviados, string Destino);

    private static int _contadorNif = 80_000_000;

    private static string EmailUnico() => $"u{Guid.NewGuid():N}@ejemplo.com";

    private static string GenerarNif()
    {
        const string letras = "TRWAGMYFPDXBNJZSQVHLCKE";
        var numero = System.Threading.Interlocked.Increment(ref _contadorNif) % 100_000_000;
        return $"{numero:D8}{letras[numero % 23]}";
    }

    private async Task<(HttpClient cliente, string token)> RegistrarAsync(string email)
    {
        var cliente = _fabrica.CreateClient();
        await cliente.PostAsJsonAsync("/auth/registro", new RegistroPeticion(email, "Usuario", "contrasena123"));
        var login = await cliente.PostAsJsonAsync("/auth/login", new LoginPeticion(email, "contrasena123"));
        var token = (await login.Content.ReadFromJsonAsync<LoginRespuesta>())!.Token;
        cliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return (cliente, token);
    }

    private static async Task SeleccionarAsync(HttpClient cliente, Guid empresaId)
    {
        var seleccion = await cliente.PostAsync(new Uri($"/empresas/{empresaId}/seleccionar", UriKind.Relative), content: null);
        var alcance = await seleccion.Content.ReadFromJsonAsync<SeleccionRespuesta>();
        cliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", alcance!.Token);
    }

    [Fact]
    public async Task Ana_avisa_a_Beto_y_Beto_lo_recibe_y_lo_marca_leido()
    {
        // Beto se registra (para poder iniciar sesión luego)
        var betoEmail = EmailUnico();
        var (beto, _) = await RegistrarAsync(betoEmail);

        // Ana crea empresa, la selecciona e invita a Beto
        var (ana, _) = await RegistrarAsync(EmailUnico());
        var empresa = await (await ana.PostAsJsonAsync("/empresas", new CrearEmpresaPeticion(GenerarNif(), "Avisos SL"))).Content.ReadFromJsonAsync<EmpresaDto>();
        await SeleccionarAsync(ana, empresa!.Id);
        var invitar = await ana.PostAsJsonAsync("/usuarios/invitar", new InvitarPeticion(betoEmail, "Beto", "usuario"));
        invitar.StatusCode.Should().Be(HttpStatusCode.OK);

        var miembros = await ana.GetFromJsonAsync<List<MiembroDto>>("/usuarios");
        var betoId = miembros!.Single(m => m.Email == betoEmail).UsuarioId;

        // Ana envía el aviso con referencia a un asiento
        var envio = await ana.PostAsJsonAsync("/avisos", new EnviarAvisoPeticion(betoId, "Asiento raro", "Mira el #123, no cuadra.", "Alta", "asiento", "123", "Asiento #123", "contabilidad"));
        envio.StatusCode.Should().Be(HttpStatusCode.OK);

        // Enviados de Ana lo incluye; sus no-leídos siguen a 0
        var enviadosAna = await ana.GetFromJsonAsync<List<AvisoVista>>("/avisos?buzon=enviados");
        enviadosAna!.Should().ContainSingle(a => a.Asunto == "Asiento raro" && a.ParaUsuarioId == betoId);
        (await ana.GetFromJsonAsync<NoLeidos>("/avisos/no-leidos"))!.Total.Should().Be(0);

        // Beto entra, selecciona la empresa y ve el aviso sin leer
        await SeleccionarAsync(beto, empresa.Id);
        var recibidos = await beto.GetFromJsonAsync<List<AvisoVista>>("/avisos?buzon=recibidos");
        var aviso = recibidos!.Single(a => a.Asunto == "Asiento raro");
        aviso.Leido.Should().BeFalse();
        aviso.RefRuta.Should().Be("contabilidad");
        aviso.Prioridad.Should().Be("Alta");
        (await beto.GetFromJsonAsync<NoLeidos>("/avisos/no-leidos"))!.Total.Should().Be(1);

        // Beto lo marca como leído
        var leido = await beto.PostAsync(new Uri($"/avisos/{aviso.Id}/leido", UriKind.Relative), content: null);
        leido.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await beto.GetFromJsonAsync<NoLeidos>("/avisos/no-leidos"))!.Total.Should().Be(0);
    }

    [Fact]
    public async Task Responder_crea_un_hilo_de_conversacion_entre_los_dos()
    {
        var betoEmail = EmailUnico();
        var (beto, _) = await RegistrarAsync(betoEmail);
        var (ana, _) = await RegistrarAsync(EmailUnico());
        var empresa = await (await ana.PostAsJsonAsync("/empresas", new CrearEmpresaPeticion(GenerarNif(), "Hilo SL"))).Content.ReadFromJsonAsync<EmpresaDto>();
        await SeleccionarAsync(ana, empresa!.Id);
        await ana.PostAsJsonAsync("/usuarios/invitar", new InvitarPeticion(betoEmail, "Beto", "usuario"));
        var betoId = (await ana.GetFromJsonAsync<List<MiembroDto>>("/usuarios"))!.Single(m => m.Email == betoEmail).UsuarioId;

        // Ana envía; captura el aviso (y su hilo)
        var envio = await ana.PostAsJsonAsync("/avisos", new EnviarAvisoPeticion(betoId, "¿Lo revisas?", "El asiento #9.", "Normal", "asiento", "9", "Asiento #9", "contabilidad"));
        var aviso = await envio.Content.ReadFromJsonAsync<AvisoVista>();

        // Beto entra, abre el hilo y responde
        await SeleccionarAsync(beto, empresa.Id);
        var resp = await beto.PostAsJsonAsync($"/avisos/{aviso!.Id}/responder", new ResponderPeticion("Revisado, todo correcto."));
        resp.StatusCode.Should().Be(HttpStatusCode.OK);

        // A Ana le llega la respuesta como no leída
        (await ana.GetFromJsonAsync<NoLeidos>("/avisos/no-leidos"))!.Total.Should().Be(1);

        // Ana abre el hilo completo (2 mensajes); al abrirlo se marca leído
        var hilo = await ana.GetFromJsonAsync<List<AvisoVista>>($"/avisos/hilo/{aviso.HiloId}");
        hilo!.Should().HaveCount(2);
        hilo.Select(m => m.Mensaje).Should().Contain("Revisado, todo correcto.");
        (await ana.GetFromJsonAsync<NoLeidos>("/avisos/no-leidos"))!.Total.Should().Be(0);
    }

    [Fact]
    public async Task Avisar_a_un_rol_entero_llega_a_todos_sus_miembros()
    {
        // Dos usuarios que se unirán como «usuario»
        var betoEmail = EmailUnico();
        var (beto, _) = await RegistrarAsync(betoEmail);
        var caroEmail = EmailUnico();
        await RegistrarAsync(caroEmail);

        // Ana crea empresa e invita a ambos con el rol «usuario»
        var (ana, _) = await RegistrarAsync(EmailUnico());
        var empresa = await (await ana.PostAsJsonAsync("/empresas", new CrearEmpresaPeticion(GenerarNif(), "Rol SL"))).Content.ReadFromJsonAsync<EmpresaDto>();
        await SeleccionarAsync(ana, empresa!.Id);
        await ana.PostAsJsonAsync("/usuarios/invitar", new InvitarPeticion(betoEmail, "Beto", "usuario"));
        await ana.PostAsJsonAsync("/usuarios/invitar", new InvitarPeticion(caroEmail, "Caro", "usuario"));

        // Envía al rol entero
        var envio = await ana.PostAsJsonAsync("/avisos", new EnviarRolPeticion("usuario", "Cierre de mes", "Revisad vuestras tareas."));
        envio.StatusCode.Should().Be(HttpStatusCode.OK);
        var res = await envio.Content.ReadFromJsonAsync<EnvioRol>();
        res!.Enviados.Should().Be(2);
        res.Destino.Should().NotBeNullOrWhiteSpace();

        // Beto lo recibe, con la etiqueta de destino
        await SeleccionarAsync(beto, empresa.Id);
        var recibidos = await beto.GetFromJsonAsync<List<AvisoVista>>("/avisos?buzon=recibidos");
        recibidos!.Should().ContainSingle(a => a.Asunto == "Cierre de mes" && a.DestinoEtiqueta == res.Destino && a.LoteId != null);
    }

    [Fact]
    public async Task Enviar_a_un_usuario_que_no_es_miembro_devuelve_400()
    {
        var (ana, _) = await RegistrarAsync(EmailUnico());
        var empresa = await (await ana.PostAsJsonAsync("/empresas", new CrearEmpresaPeticion(GenerarNif(), "Avisos 2 SL"))).Content.ReadFromJsonAsync<EmpresaDto>();
        await SeleccionarAsync(ana, empresa!.Id);

        var envio = await ana.PostAsJsonAsync("/avisos", new EnviarAvisoPeticion(Guid.NewGuid(), "Hola", "Mensaje", null, null, null, null, null));

        envio.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
}
