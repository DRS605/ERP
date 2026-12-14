using System.Security.Claims;
using AlxorCore.Api.Comun;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Seguridad;
using AlxorCore.Organizacion.Aplicacion.CasosDeUso;

namespace AlxorCore.Api.Endpoints;

/// <summary>
/// Endpoints REST de <b>vistas de informe</b> guardadas: disposiciones con nombre de una pantalla
/// analizable (columnas, orden, agrupación, agregados, fórmulas, filtros). Cada usuario guarda sus
/// vistas privadas; con permiso de administración puede publicarlas como <b>plantillas de empresa</b>
/// visibles para todos. Pertenecen al grupo y se acotan a la empresa activa.
/// </summary>
public static class EndpointsVistasInforme
{
    public static IEndpointRouteBuilder MapearVistasInforme(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);

        var g = rutas.MapGroup("/informes/vistas").WithTags("Informes");

        g.MapGet("", ListarAsync)
            .WithSummary("Vistas guardadas visibles para el usuario en una pantalla (propias + plantillas de empresa).")
            .RequierePermiso(Permisos.InformeLeer);

        g.MapPost("", CrearAsync)
            .WithSummary("Guarda una vista (privada del usuario, o plantilla de empresa si se comparte).")
            .RequierePermiso(Permisos.InformeLeer);

        g.MapPut("/{id:guid}", ActualizarAsync)
            .WithSummary("Actualiza el nombre, la disposición o la marca de predeterminada de una vista.")
            .RequierePermiso(Permisos.InformeLeer);

        g.MapDelete("/{id:guid}", EliminarAsync)
            .WithSummary("Elimina una vista (propia, o plantilla de empresa con permiso).")
            .RequierePermiso(Permisos.InformeLeer);

        return rutas;
    }

    /// <summary>Datos para crear una vista.</summary>
    public sealed record CrearVistaPeticion(string Pantalla, string Nombre, string Configuracion, bool Compartir = false, bool Predeterminada = false);

    /// <summary>Datos para actualizar una vista.</summary>
    public sealed record ActualizarVistaPeticion(string Nombre, string Configuracion, bool Predeterminada = false);

    private static bool PuedeCompartir(ClaimsPrincipal usuario) =>
        usuario.HasClaim(ClaimsAlxor.Permiso, Permisos.EmpresaAjustes);

    private static async Task<IResult> ListarAsync(string? pantalla, ClaimsPrincipal usuario, IContextoEmpresa contexto, GestionVistasInforme caso, CancellationToken ct)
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

        var vistas = await caso.ListarAsync(contexto.EmpresaId.Value, usuarioId.Value, pantalla, ct).ConfigureAwait(false);
        return Results.Ok(vistas);
    }

    private static async Task<IResult> CrearAsync(CrearVistaPeticion peticion, ClaimsPrincipal usuario, IContextoEmpresa contexto, GestionVistasInforme caso, CancellationToken ct)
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

        var r = await caso.CrearAsync(
            contexto.GrupoId.Value, contexto.EmpresaId.Value, usuarioId.Value,
            peticion.Pantalla, peticion.Nombre, peticion.Configuracion,
            peticion.Compartir, peticion.Predeterminada, PuedeCompartir(usuario), ct).ConfigureAwait(false);

        return r.EsCorrecto ? Results.Ok(r.Valor) : ResultadosHttp.AProblema(r.Error);
    }

    private static async Task<IResult> ActualizarAsync(Guid id, ActualizarVistaPeticion peticion, ClaimsPrincipal usuario, IContextoEmpresa contexto, GestionVistasInforme caso, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(peticion);
        var usuarioId = usuario.ObtenerUsuarioId();
        if (usuarioId is null)
        {
            return ResultadosHttp.AProblema(Error.NoAutenticado("usuario.no_identificado", "No se ha podido identificar al usuario."));
        }

        var r = await caso.ActualizarAsync(id, usuarioId.Value, PuedeCompartir(usuario), peticion.Nombre, peticion.Configuracion, peticion.Predeterminada, ct).ConfigureAwait(false);
        return r.EsCorrecto ? Results.Ok(r.Valor) : ResultadosHttp.AProblema(r.Error);
    }

    private static async Task<IResult> EliminarAsync(Guid id, ClaimsPrincipal usuario, GestionVistasInforme caso, CancellationToken ct)
    {
        var usuarioId = usuario.ObtenerUsuarioId();
        if (usuarioId is null)
        {
            return ResultadosHttp.AProblema(Error.NoAutenticado("usuario.no_identificado", "No se ha podido identificar al usuario."));
        }

        var r = await caso.EliminarAsync(id, usuarioId.Value, PuedeCompartir(usuario), ct).ConfigureAwait(false);
        return r.EsCorrecto ? Results.NoContent() : ResultadosHttp.AProblema(r.Error);
    }
}
