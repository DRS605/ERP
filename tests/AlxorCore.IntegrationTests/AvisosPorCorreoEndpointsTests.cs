using System.Net.Http.Headers;
using System.Net.Http.Json;
using AlxorCore.Api.Comun;
using AlxorCore.Documentos.Aplicacion;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Los avisos internos que se reciben también por correo: cuáles, a quién, con qué texto y qué pasa si el servidor de correo no responde.</summary>
public sealed class AvisosPorCorreoEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public AvisosPorCorreoEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record InvitarResp(Guid UsuarioId, string? EnlaceContrasena);
    private sealed record TokenResp(string Token);
    private sealed record PreferenciasDto(string? PorCorreo, string DeLaEmpresa, string Direccion, bool Disponible);
    private sealed record AvisoDto(Guid Id, string Asunto);
    private sealed record AjusteDto(string Clave, string? Valor, List<OpcionDto>? Opciones);
    private sealed record OpcionDto(string Valor, string Nombre);

    private sealed class CorreoCapturado : IServicioCorreo
    {
        public List<MensajeCorreo> Mensajes { get; } = [];

        public bool Falla { get; set; }

        public Task EnviarAsync(MensajeCorreo mensaje, CancellationToken ct = default)
        {
            if (Falla)
            {
                throw new InvalidOperationException("El servidor no responde.");
            }

            Mensajes.Add(mensaje);
            return Task.CompletedTask;
        }
    }

    private static async Task<T> LeerAsync<T>(HttpResponseMessage r)
    {
        r.IsSuccessStatusCode.Should().BeTrue("{0}", await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<T>())!;
    }

    private WebApplicationFactory<Program> Con(CorreoCapturado correo) => _fabrica.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddScoped<IServicioCorreo>(_ => correo)));

    private static async Task<(HttpClient Cliente, Guid UsuarioId, string Email)> SegundoAsync(WebApplicationFactory<Program> fabrica, HttpClient cli, Guid empresaId)
    {
        var email = Ayudas.EmailUnico();
        var invitado = await LeerAsync<InvitarResp>(await cli.PostAsJsonAsync("/usuarios/invitar", new { Email = email, Nombre = "Jefa", Rol = "propietario" }));
        var suyo = fabrica.CreateClient();
        (await suyo.PostAsJsonAsync("/auth/restablecer", new { Token = invitado.EnlaceContrasena, NuevaContrasena = "contrasena123" })).IsSuccessStatusCode.Should().BeTrue();
        var token = await LeerAsync<TokenResp>(await suyo.PostAsJsonAsync("/auth/login", new { Email = email, Contrasena = "contrasena123" }));
        suyo.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.Token);
        token = await LeerAsync<TokenResp>(await suyo.PostAsync(new Uri($"/empresas/{empresaId}/seleccionar", UriKind.Relative), null));
        suyo.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.Token);
        return (suyo, invitado.UsuarioId, email);
    }

    /// <summary>Lo que hace el proceso en segundo plano con una empresa.</summary>
    private static async Task<int> PasadaAsync(WebApplicationFactory<Program> fabrica, Guid empresaId)
    {
        using var ambito = fabrica.Services.CreateScope();
        await ambito.ServiceProvider.FijarEmpresaAsync(empresaId, default);
        return await ambito.ServiceProvider.GetRequiredService<EnviarAvisosPorCorreo>().EjecutarAsync(empresaId);
    }

    private static async Task<object?> SqlAsync(string sql, Guid empresaId)
    {
        await using var conexion = new NpgsqlConnection(FabricaApiPruebas.Conexion);
        await conexion.OpenAsync();
        await using var orden = new NpgsqlCommand($"SELECT set_config('app.lectura_global', 'on', false); {sql}", conexion);
        orden.Parameters.AddWithValue("empresa", empresaId);
        await using var lector = await orden.ExecuteReaderAsync();
        return await lector.NextResultAsync() && await lector.ReadAsync() ? lector.GetValue(0) : null;
    }

    private static Task<HttpResponseMessage> AvisarAsync(HttpClient c, Guid para, string asunto, string prioridad) =>
        c.PostAsJsonAsync("/avisos", new { ParaUsuarioId = para, Asunto = asunto, Mensaje = "Revísalo antes del viernes.", Prioridad = prioridad, RefTexto = "Pedido PC2026/00001", RefRuta = "/pedidos-compra/1" });

    [Fact]
    public async Task Las_aprobaciones_y_los_urgentes_llegan_por_correo()
    {
        var correo = new CorreoCapturado();
        await using var fabrica = Con(correo);
        var (cli, empresaId) = await Ayudas.ConEmpresaAsync(fabrica);
        var (jefa, jefaId, suCorreo) = await SegundoAsync(fabrica, cli, empresaId);

        // De entrada: las aprobaciones y los de prioridad alta.
        (await cli.PutAsJsonAsync("/aprobaciones/reglas", new { TipoDocumento = "Pedido", UmbralImporte = 1000m, Activa = true })).IsSuccessStatusCode.Should().BeTrue();
        (await cli.PostAsJsonAsync("/compras/pedidos", new { ProveedorTexto = "Maquinaria SA", Confirmar = true, Lineas = new[] { new { Descripcion = "Bomba", Cantidad = 1m, PrecioUnitario = 5000m } } }))
            .IsSuccessStatusCode.Should().BeTrue();
        (await AvisarAsync(cli, jefaId, "Sin prisa", "Normal")).IsSuccessStatusCode.Should().BeTrue();
        (await AvisarAsync(cli, jefaId, "Urgente", "Alta")).IsSuccessStatusCode.Should().BeTrue();

        (await PasadaAsync(fabrica, empresaId)).Should().Be(2);
        correo.Mensajes.Select(m => m.Para).Should().OnlyContain(p => p == suCorreo);
        var urgente = correo.Mensajes.Single(m => m.Asunto == "Urgente");
        urgente.Cuerpo.Should().StartWith("Revísalo antes del viernes.").And.Contain("Pedido PC2026/00001").And.Contain("Ana").And.Contain("Empresa de Pruebas SL");
        urgente.NombreRemitente.Should().Be("Empresa de Pruebas SL");
        correo.Mensajes.Single(m => m != urgente).Asunto.Should().Contain("aprob");

        // Una sola vez.
        (await PasadaAsync(fabrica, empresaId)).Should().Be(0);
        correo.Mensajes.Should().HaveCount(2);

        // El que ya se ha leído en el programa no se manda.
        (await AvisarAsync(cli, jefaId, "Ya visto", "Alta")).IsSuccessStatusCode.Should().BeTrue();
        (await jefa.PostAsync(new Uri("/avisos/leidos", UriKind.Relative), null)).IsSuccessStatusCode.Should().BeTrue();
        (await PasadaAsync(fabrica, empresaId)).Should().Be(0);
        (await SqlAsync("SELECT correo FROM organizacion.aviso WHERE empresa_id = @empresa AND asunto = 'Ya visto'", empresaId)).Should().Be("Descartado");
    }

    [Fact]
    public async Task Cada_uno_decide_los_suyos_y_la_empresa_los_de_todos()
    {
        var correo = new CorreoCapturado();
        await using var fabrica = Con(correo);
        var (cli, empresaId) = await Ayudas.ConEmpresaAsync(fabrica);
        var (jefa, jefaId, suCorreo) = await SegundoAsync(fabrica, cli, empresaId);

        (await jefa.GetFromJsonAsync<PreferenciasDto>("/avisos/preferencias")).Should().Be(new PreferenciasDto(null, "Importantes", suCorreo, true));
        (await LeerAsync<PreferenciasDto>(await jefa.PutAsJsonAsync("/avisos/preferencias", new { PorCorreo = "Todos" }))).PorCorreo.Should().Be("Todos");
        (await AvisarAsync(cli, jefaId, "Normal uno", "Normal")).IsSuccessStatusCode.Should().BeTrue();
        (await PasadaAsync(fabrica, empresaId)).Should().Be(1);

        await LeerAsync<PreferenciasDto>(await jefa.PutAsJsonAsync("/avisos/preferencias", new { PorCorreo = "Ninguno" }));
        (await AvisarAsync(cli, jefaId, "Urgente uno", "Alta")).IsSuccessStatusCode.Should().BeTrue();
        (await PasadaAsync(fabrica, empresaId)).Should().Be(0);

        // Sin preferencia propia, los que diga la empresa.
        var ajuste = (await cli.GetFromJsonAsync<List<AjusteDto>>("/parametros/ajustes"))!.Single(a => a.Clave == "correo.avisos");
        ajuste.Opciones!.Select(o => o.Valor).Should().Equal("Ninguno", "Importantes", "Todos");
        (await cli.PutAsJsonAsync("/parametros/ajustes", new[] { new { Clave = "correo.avisos", Ambito = "empresa", Valor = "Todos" } })).IsSuccessStatusCode.Should().BeTrue();
        (await cli.PutAsJsonAsync("/parametros/ajustes", new[] { new { Clave = "correo.avisos", Ambito = "empresa", Valor = "Algunos" } })).IsSuccessStatusCode.Should().BeFalse();
        (await LeerAsync<PreferenciasDto>(await jefa.PutAsJsonAsync("/avisos/preferencias", new { PorCorreo = (string?)null }))).Should().Be(new PreferenciasDto(null, "Todos", suCorreo, true));
        (await AvisarAsync(cli, jefaId, "Normal dos", "Normal")).IsSuccessStatusCode.Should().BeTrue();
        (await PasadaAsync(fabrica, empresaId)).Should().Be(1);
        correo.Mensajes.Select(m => m.Asunto).Should().Equal("Normal uno", "Normal dos");
    }

    [Fact]
    public async Task Si_el_servidor_no_responde_se_vuelve_a_intentar_y_al_final_se_da_por_fallido()
    {
        var correo = new CorreoCapturado { Falla = true };
        await using var fabrica = Con(correo);
        var (cli, empresaId) = await Ayudas.ConEmpresaAsync(fabrica);
        var (_, jefaId, _) = await SegundoAsync(fabrica, cli, empresaId);
        (await AvisarAsync(cli, jefaId, "Urgente", "Alta")).IsSuccessStatusCode.Should().BeTrue();

        (await PasadaAsync(fabrica, empresaId)).Should().Be(0);
        const string estado = "SELECT correo || ' ' || correo_intentos FROM organizacion.aviso WHERE empresa_id = @empresa";
        (await SqlAsync(estado, empresaId)).Should().Be("Pendiente 1");

        // Hasta que pase el tiempo de espera no se vuelve a intentar.
        correo.Falla = false;
        (await PasadaAsync(fabrica, empresaId)).Should().Be(0);
        await SqlAsync("UPDATE organizacion.aviso SET correo_desde = now() - interval '1 minute' WHERE empresa_id = @empresa RETURNING 1", empresaId);
        (await PasadaAsync(fabrica, empresaId)).Should().Be(1);
        (await SqlAsync(estado, empresaId)).Should().Be("Enviado 1");

        correo.Falla = true;
        (await AvisarAsync(cli, jefaId, "Otro", "Alta")).IsSuccessStatusCode.Should().BeTrue();
        for (var i = 0; i < 5; i++)
        {
            await SqlAsync("UPDATE organizacion.aviso SET correo_desde = now() - interval '1 minute' WHERE empresa_id = @empresa AND asunto = 'Otro' RETURNING 1", empresaId);
            await PasadaAsync(fabrica, empresaId);
        }

        (await SqlAsync($"{estado} AND asunto = 'Otro'", empresaId)).Should().Be("Fallido 5");
    }
}
