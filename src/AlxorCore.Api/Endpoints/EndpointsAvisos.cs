using System.Security.Claims;
using AlxorCore.Api.Comun;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Identidad.Aplicacion.Puertos;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Organizacion.Aplicacion.CasosDeUso;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;

namespace AlxorCore.Api.Endpoints;

/// <summary>
/// Endpoints REST de <b>avisos internos</b>: mensajes que un usuario envía a otro dentro de la
/// aplicación (p. ej. «mira este asiento raro»), con una referencia opcional al documento. Disponibles
/// para cualquier miembro autenticado de la empresa activa.
/// </summary>
public static class EndpointsAvisos
{
    public static IEndpointRouteBuilder MapearAvisos(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);

        var g = rutas.MapGroup("/avisos").WithTags("Avisos").RequireAuthorization();

        g.MapGet("", ListarAsync).WithSummary("Bandeja de avisos (recibidos o enviados) del usuario.");
        g.MapGet("/no-leidos", NoLeidosAsync).WithSummary("Número de avisos sin leer (para la campana).");
        g.MapPost("", EnviarAsync).WithSummary("Envía un aviso a otro usuario de la empresa.");
        g.MapGet("/preferencias", PreferenciasAsync).WithSummary("Avisos que recibe el usuario por correo.");
        g.MapPut("/preferencias", CambiarPreferenciasAsync).WithSummary("Cambia los avisos que recibe el usuario por correo.");
        g.MapPost("/{id:guid}/leido", MarcarLeidoAsync).WithSummary("Marca un aviso como leído.");
        g.MapPost("/leidos", MarcarTodosAsync).WithSummary("Marca como leídos todos los avisos recibidos.");
        g.MapPost("/{id:guid}/responder", ResponderAsync).WithSummary("Responde a un aviso en el mismo hilo de conversación.");
        g.MapGet("/hilo/{hiloId:guid}", HiloAsync).WithSummary("Mensajes de un hilo de conversación (marca leídos los recibidos).");

        return rutas;
    }

    /// <summary>Avisos por correo del usuario: los suyos (null si sigue los de la empresa), los de la empresa, la dirección y si el servidor de correo está configurado.</summary>
    public sealed record PreferenciasAvisosVista(AvisosPorCorreo? PorCorreo, AvisosPorCorreo DeLaEmpresa, string? Direccion, bool Disponible);

    /// <summary>Avisos que se quieren recibir por correo. Sin valor, los que diga la empresa.</summary>
    public sealed record PreferenciasAvisosPeticion(AvisosPorCorreo? PorCorreo);

    private static Task<IResult> PreferenciasAsync(ClaimsPrincipal usuario, IContextoEmpresa contexto, GestionAvisos caso, IConsultaUsuarios usuarios, IServicioCorreo correo, CancellationToken ct) =>
        ConPreferenciasAsync(usuario, contexto, usuarios, correo, (grupo, empresa, yo) => caso.PreferenciaAsync(grupo, empresa, yo, ct), ct);

    private static Task<IResult> CambiarPreferenciasAsync(PreferenciasAvisosPeticion peticion, ClaimsPrincipal usuario, IContextoEmpresa contexto, GestionAvisos caso, IConsultaUsuarios usuarios, IServicioCorreo correo, CancellationToken ct) =>
        ConPreferenciasAsync(usuario, contexto, usuarios, correo, (grupo, empresa, yo) => caso.CambiarPreferenciaAsync(grupo, empresa, yo, peticion.PorCorreo, ct), ct);

    private static async Task<IResult> ConPreferenciasAsync(ClaimsPrincipal usuario, IContextoEmpresa contexto, IConsultaUsuarios usuarios, IServicioCorreo correo, Func<Guid, Guid, Guid, Task<Resultado<PreferenciaAvisos>>> accion, CancellationToken ct)
    {
        if (contexto.GrupoId is not { } grupo || contexto.EmpresaId is not { } empresa)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        if (usuario.ObtenerUsuarioId() is not { } yo)
        {
            return ResultadosHttp.AProblema(Error.NoAutenticado("usuario.no_identificado", "No se ha podido identificar al usuario."));
        }

        var r = await accion(grupo, empresa, yo).ConfigureAwait(false);
        if (r.EsFallo)
        {
            return ResultadosHttp.AProblema(r.Error);
        }

        var datos = await usuarios.ListarResumenesAsync([yo], ct).ConfigureAwait(false);
        return Results.Ok(new PreferenciasAvisosVista(r.Valor.PorCorreo, r.Valor.DeLaEmpresa, datos.Count == 0 ? null : datos[0].Email, correo.Disponible));
    }

    /// <summary>Datos para responder a un aviso.</summary>
    public sealed record ResponderPeticion(string Mensaje, string? Prioridad = null);

    /// <summary>Datos para enviar un aviso a un usuario (<c>ParaUsuarioId</c>) o a todos los de un rol (<c>ParaRol</c>).</summary>
    public sealed record EnviarAvisoPeticion(
        Guid? ParaUsuarioId, string Asunto, string Mensaje, string? Prioridad = null, string? ParaRol = null,
        string? RefTipo = null, string? RefId = null, string? RefTexto = null, string? RefRuta = null);

    /// <summary>Aviso decorado con los nombres del remitente y el destinatario.</summary>
    public sealed record AvisoVista(
        Guid Id, Guid DeUsuarioId, string DeNombre, Guid ParaUsuarioId, string ParaNombre,
        string Asunto, string Mensaje, string Prioridad,
        string? RefTipo, string? RefId, string? RefTexto, string? RefRuta,
        Guid? LoteId, string? DestinoEtiqueta, Guid HiloId, bool Leido, DateTimeOffset CreadoEn);

    private static async Task<IResult> ListarAsync(string? buzon, bool? soloNoLeidos, ClaimsPrincipal usuario, IContextoEmpresa contexto, GestionAvisos caso, IConsultaUsuarios usuarios, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var usuarioId = usuario.ObtenerUsuarioId();
        if (usuarioId is null)
        {
            return ResultadosHttp.AProblema(Error.NoAutenticado("usuario.no_identificado", "No se ha podido identificar al usuario."));
        }

        var enviados = string.Equals(buzon, "enviados", StringComparison.OrdinalIgnoreCase);
        var avisos = enviados
            ? await caso.EnviadosAsync(contexto.EmpresaId.Value, usuarioId.Value, ct).ConfigureAwait(false)
            : await caso.RecibidosAsync(contexto.EmpresaId.Value, usuarioId.Value, soloNoLeidos ?? false, ct).ConfigureAwait(false);

        var vistas = await DecorarAsync(avisos, usuarios, ct).ConfigureAwait(false);
        return Results.Ok(vistas);
    }

    private static async Task<IResult> NoLeidosAsync(ClaimsPrincipal usuario, IContextoEmpresa contexto, GestionAvisos caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return Results.Ok(new { total = 0 });
        }

        var usuarioId = usuario.ObtenerUsuarioId();
        if (usuarioId is null)
        {
            return ResultadosHttp.AProblema(Error.NoAutenticado("usuario.no_identificado", "No se ha podido identificar al usuario."));
        }

        var total = await caso.ContarNoLeidosAsync(contexto.EmpresaId.Value, usuarioId.Value, ct).ConfigureAwait(false);
        return Results.Ok(new { total });
    }

    private static async Task<IResult> EnviarAsync(EnviarAvisoPeticion peticion, ClaimsPrincipal usuario, IContextoEmpresa contexto, GestionAvisos caso, IRepositorioRolesPersonalizados roles, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(peticion);
        if (contexto.GrupoId is null || contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var usuarioId = usuario.ObtenerUsuarioId();
        if (usuarioId is null)
        {
            return ResultadosHttp.AProblema(Error.NoAutenticado("usuario.no_identificado", "No se ha podido identificar al usuario."));
        }

        var prioridad = string.Equals(peticion.Prioridad, "Alta", StringComparison.OrdinalIgnoreCase)
            ? PrioridadAviso.Alta : PrioridadAviso.Normal;
        var comando = new EnviarAvisoComando(
            peticion.ParaUsuarioId ?? Guid.Empty, peticion.Asunto, peticion.Mensaje, prioridad,
            peticion.RefTipo, peticion.RefId, peticion.RefTexto, peticion.RefRuta);

        // Envío a un rol entero (p. ej. «Contabilidad»): una copia por miembro activo del rol.
        if (!string.IsNullOrWhiteSpace(peticion.ParaRol))
        {
            var nombre = await NombreRolAsync(peticion.ParaRol, contexto.EmpresaId.Value, roles, ct).ConfigureAwait(false);
            var rr = await caso.EnviarARolAsync(contexto.GrupoId.Value, contexto.EmpresaId.Value, usuarioId.Value, peticion.ParaRol, nombre, comando, ct).ConfigureAwait(false);
            return rr.EsCorrecto ? Results.Ok(new { enviados = rr.Valor, destino = nombre }) : ResultadosHttp.AProblema(rr.Error);
        }

        if (peticion.ParaUsuarioId is null || peticion.ParaUsuarioId == Guid.Empty)
        {
            return ResultadosHttp.AProblema(Error.Validacion("aviso.destinatario_requerido", "Selecciona un destinatario o un rol."));
        }

        var r = await caso.EnviarAsync(contexto.GrupoId.Value, contexto.EmpresaId.Value, usuarioId.Value, comando, ct).ConfigureAwait(false);
        return r.EsCorrecto ? Results.Ok(r.Valor) : ResultadosHttp.AProblema(r.Error);
    }

    private static async Task<string> NombreRolAsync(string codigo, Guid empresaId, IRepositorioRolesPersonalizados roles, CancellationToken ct)
    {
        var predefinido = Rol.PorCodigoRol(codigo);
        if (predefinido.EsCorrecto)
        {
            return predefinido.Valor.Nombre;
        }

        var aMedida = await roles.ListarPorEmpresaAsync(empresaId, ct).ConfigureAwait(false);
        return aMedida.FirstOrDefault(r => r.Id.ToString() == codigo)?.Nombre ?? codigo;
    }

    private static async Task<IResult> MarcarLeidoAsync(Guid id, ClaimsPrincipal usuario, GestionAvisos caso, CancellationToken ct)
    {
        var usuarioId = usuario.ObtenerUsuarioId();
        if (usuarioId is null)
        {
            return ResultadosHttp.AProblema(Error.NoAutenticado("usuario.no_identificado", "No se ha podido identificar al usuario."));
        }

        var r = await caso.MarcarLeidoAsync(id, usuarioId.Value, ct).ConfigureAwait(false);
        return r.ASinContenido();
    }

    private static async Task<IResult> MarcarTodosAsync(ClaimsPrincipal usuario, IContextoEmpresa contexto, GestionAvisos caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var usuarioId = usuario.ObtenerUsuarioId();
        if (usuarioId is null)
        {
            return ResultadosHttp.AProblema(Error.NoAutenticado("usuario.no_identificado", "No se ha podido identificar al usuario."));
        }

        var marcados = await caso.MarcarTodosLeidosAsync(contexto.EmpresaId.Value, usuarioId.Value, ct).ConfigureAwait(false);
        return Results.Ok(new { marcados });
    }

    private static async Task<IResult> ResponderAsync(Guid id, ResponderPeticion peticion, ClaimsPrincipal usuario, IContextoEmpresa contexto, GestionAvisos caso, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(peticion);
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var usuarioId = usuario.ObtenerUsuarioId();
        if (usuarioId is null)
        {
            return ResultadosHttp.AProblema(Error.NoAutenticado("usuario.no_identificado", "No se ha podido identificar al usuario."));
        }

        var prioridad = string.Equals(peticion.Prioridad, "Alta", StringComparison.OrdinalIgnoreCase)
            ? PrioridadAviso.Alta : PrioridadAviso.Normal;
        var r = await caso.ResponderAsync(contexto.EmpresaId.Value, usuarioId.Value, id, peticion.Mensaje, prioridad, ct).ConfigureAwait(false);
        return r.EsCorrecto ? Results.Ok(r.Valor) : ResultadosHttp.AProblema(r.Error);
    }

    private static async Task<IResult> HiloAsync(Guid hiloId, ClaimsPrincipal usuario, IContextoEmpresa contexto, GestionAvisos caso, IConsultaUsuarios usuarios, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var usuarioId = usuario.ObtenerUsuarioId();
        if (usuarioId is null)
        {
            return ResultadosHttp.AProblema(Error.NoAutenticado("usuario.no_identificado", "No se ha podido identificar al usuario."));
        }

        var mensajes = await caso.HiloAsync(contexto.EmpresaId.Value, usuarioId.Value, hiloId, ct).ConfigureAwait(false);
        return Results.Ok(await DecorarAsync(mensajes, usuarios, ct).ConfigureAwait(false));
    }

    private static async Task<IReadOnlyList<AvisoVista>> DecorarAsync(IReadOnlyList<AvisoDto> avisos, IConsultaUsuarios usuarios, CancellationToken ct)
    {
        if (avisos.Count == 0)
        {
            return Array.Empty<AvisoVista>();
        }

        var ids = avisos.SelectMany(a => new[] { a.DeUsuarioId, a.ParaUsuarioId }).Distinct().ToList();
        var nombres = (await usuarios.ListarResumenesAsync(ids, ct).ConfigureAwait(false))
            .ToDictionary(u => u.Id, u => string.IsNullOrWhiteSpace(u.Nombre) ? u.Email : u.Nombre);

        string Nombre(Guid id) => nombres.TryGetValue(id, out var n) ? n : "—";

        return avisos.Select(a => new AvisoVista(
            a.Id, a.DeUsuarioId, Nombre(a.DeUsuarioId), a.ParaUsuarioId, Nombre(a.ParaUsuarioId),
            a.Asunto, a.Mensaje, a.Prioridad, a.RefTipo, a.RefId, a.RefTexto, a.RefRuta,
            a.LoteId, a.DestinoEtiqueta, a.HiloId, a.Leido, a.CreadoEn)).ToList();
    }
}
