using AlxorCore.Api.Comun;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Organizacion.Aplicacion.CasosDeUso;

namespace AlxorCore.Api.Endpoints;

/// <summary>
/// Endpoints de <b>roles y permisos</b>: el catálogo de permisos, los roles disponibles (los tres
/// predefinidos más los roles a medida de la empresa) y el alta/edición/baja de roles a medida para
/// la segregación de funciones. Gestionar roles exige el permiso de gestión de usuarios.
/// </summary>
public static class EndpointsRoles
{
    /// <summary>Cuerpo para crear o editar un rol a medida.</summary>
    public sealed record PeticionRol(string Nombre, List<string> Permisos);

    public static IEndpointRouteBuilder MapearRoles(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);

        rutas.MapGet("/permisos", () => Results.Ok(CatalogoPermisos.Todos))
            .WithTags("Roles y permisos")
            .WithSummary("Catálogo de permisos con su nombre y grupo.")
            .RequierePermiso(Permisos.UsuarioGestionar);

        var grupo = rutas.MapGroup("/roles").WithTags("Roles y permisos");

        grupo.MapGet("", async (IContextoEmpresa ctx, ListarRoles caso, CancellationToken ct) =>
                ctx.EmpresaId is null ? SinEmpresa() : Results.Ok(await caso.EjecutarAsync(ctx.EmpresaId.Value, ct).ConfigureAwait(false)))
            .WithSummary("Lista los roles asignables (predefinidos y a medida).")
            .RequierePermiso(Permisos.UsuarioGestionar);

        grupo.MapPost("", async (PeticionRol p, IContextoEmpresa ctx, CrearRol caso, CancellationToken ct) =>
            {
                if (ctx.EmpresaId is null)
                {
                    return SinEmpresa();
                }

                var r = await caso.EjecutarAsync(ctx.EmpresaId.Value, new DatosRol(p.Nombre, p.Permisos ?? []), ct).ConfigureAwait(false);
                return r.EsCorrecto ? r.ACreado("/roles") : ResultadosHttp.AProblema(r.Error);
            })
            .WithSummary("Crea un rol a medida.")
            .RequierePermiso(Permisos.UsuarioGestionar);

        grupo.MapPut("/{id:guid}", async (Guid id, PeticionRol p, IContextoEmpresa ctx, ActualizarRol caso, CancellationToken ct) =>
            {
                if (ctx.EmpresaId is null)
                {
                    return SinEmpresa();
                }

                var r = await caso.EjecutarAsync(ctx.EmpresaId.Value, id, new DatosRol(p.Nombre, p.Permisos ?? []), ct).ConfigureAwait(false);
                return r.AOk();
            })
            .WithSummary("Edita un rol a medida.")
            .RequierePermiso(Permisos.UsuarioGestionar);

        grupo.MapDelete("/{id:guid}", async (Guid id, IContextoEmpresa ctx, EliminarRol caso, CancellationToken ct) =>
            {
                if (ctx.EmpresaId is null)
                {
                    return SinEmpresa();
                }

                var r = await caso.EjecutarAsync(ctx.EmpresaId.Value, id, ct).ConfigureAwait(false);
                return r.ASinContenido();
            })
            .WithSummary("Elimina un rol a medida (si no está en uso).")
            .RequierePermiso(Permisos.UsuarioGestionar);

        return rutas;
    }

    private static IResult SinEmpresa() =>
        ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
}
