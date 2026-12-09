using AlxorCore.Api.Comun;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Personalizacion.Aplicacion;
using AlxorCore.Personalizacion.Dominio;

namespace AlxorCore.Api.Endpoints;

/// <summary>
/// Endpoints del módulo <b>Personalización</b>: campos personalizados que cada empresa define sobre
/// sus entidades (clientes, artículos, facturas…) sin que haya que programar nada. Resuelve la mayoría
/// de las peticiones de «desarrollo a medida» con una simple configuración.
/// </summary>
public static class EndpointsPersonalizacion
{
    /// <summary>Cuerpo para crear o editar un campo personalizado.</summary>
    public sealed record PeticionCampo(string Entidad, string? Clave, string Etiqueta, TipoCampo Tipo, bool Obligatorio, int Orden, string? Opciones);

    /// <summary>Cuerpo para activar o desactivar un campo.</summary>
    public sealed record PeticionEstadoCampo(bool Activo);

    /// <summary>Cuerpo para guardar los valores de los campos de una instancia (clave → valor).</summary>
    public sealed record PeticionValores(Dictionary<string, string?> Valores);

    /// <summary>Cuerpo para marcar obligatorio (o no) un campo de serie de una entidad.</summary>
    public sealed record PeticionEstandar(string Entidad, string Clave, bool Obligatorio);

    public static IEndpointRouteBuilder MapearPersonalizacion(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);

        var grupo = rutas.MapGroup("/personalizacion").WithTags("Personalización");

        grupo.MapGet("/entidades", () => Results.Ok(ListarEntidadesPersonalizables.Ejecutar()))
            .WithSummary("Entidades que admiten campos personalizados.")
            .RequireAuthorization();

        grupo.MapGet("/campos", async (string? entidad, bool? soloActivos, IContextoEmpresa ctx, ListarCampos caso, CancellationToken ct) =>
            {
                if (ctx.EmpresaId is null)
                {
                    return SinEmpresa();
                }

                return Results.Ok(await caso.EjecutarAsync(ctx.EmpresaId.Value, entidad, soloActivos ?? false, ct).ConfigureAwait(false));
            })
            .WithSummary("Lista las definiciones de campos personalizados (opcionalmente de una entidad).")
            .RequireAuthorization();

        grupo.MapPost("/campos", async (PeticionCampo p, IContextoEmpresa ctx, CrearCampo caso, CancellationToken ct) =>
            {
                if (ctx.EmpresaId is null)
                {
                    return SinEmpresa();
                }

                var r = await caso.EjecutarAsync(ctx.EmpresaId.Value, new DatosCampo(p.Entidad, p.Clave, p.Etiqueta, p.Tipo, p.Obligatorio, p.Orden, p.Opciones), ct).ConfigureAwait(false);
                return r.EsCorrecto ? r.ACreado("/personalizacion/campos") : ResultadosHttp.AProblema(r.Error);
            })
            .WithSummary("Crea un campo personalizado.")
            .RequierePermiso(Permisos.EmpresaAjustes);

        grupo.MapPut("/campos/{id:guid}", async (Guid id, PeticionCampo p, IContextoEmpresa ctx, ActualizarCampo caso, CancellationToken ct) =>
            {
                if (ctx.EmpresaId is null)
                {
                    return SinEmpresa();
                }

                var r = await caso.EjecutarAsync(ctx.EmpresaId.Value, id, new DatosCampo(p.Entidad, p.Clave, p.Etiqueta, p.Tipo, p.Obligatorio, p.Orden, p.Opciones), ct).ConfigureAwait(false);
                return r.AOk();
            })
            .WithSummary("Edita un campo personalizado.")
            .RequierePermiso(Permisos.EmpresaAjustes);

        grupo.MapPost("/campos/{id:guid}/estado", async (Guid id, PeticionEstadoCampo p, IContextoEmpresa ctx, CambiarEstadoCampo caso, CancellationToken ct) =>
            {
                if (ctx.EmpresaId is null)
                {
                    return SinEmpresa();
                }

                var r = await caso.EjecutarAsync(ctx.EmpresaId.Value, id, p.Activo, ct).ConfigureAwait(false);
                return r.AOk();
            })
            .WithSummary("Activa o desactiva un campo personalizado.")
            .RequierePermiso(Permisos.EmpresaAjustes);

        grupo.MapDelete("/campos/{id:guid}", async (Guid id, IContextoEmpresa ctx, EliminarCampo caso, CancellationToken ct) =>
            {
                if (ctx.EmpresaId is null)
                {
                    return SinEmpresa();
                }

                var r = await caso.EjecutarAsync(ctx.EmpresaId.Value, id, ct).ConfigureAwait(false);
                return r.ASinContenido();
            })
            .WithSummary("Elimina un campo personalizado y sus valores.")
            .RequierePermiso(Permisos.EmpresaAjustes);

        grupo.MapGet("/estandar", async (string? entidad, IContextoEmpresa ctx, ListarCamposEstandar caso, CancellationToken ct) =>
            {
                if (ctx.EmpresaId is null)
                {
                    return SinEmpresa();
                }

                return Results.Ok(await caso.EjecutarAsync(ctx.EmpresaId.Value, entidad, ct).ConfigureAwait(false));
            })
            .WithSummary("Campos de serie de una entidad con su obligatoriedad en la empresa.")
            .RequireAuthorization();

        grupo.MapPut("/estandar", async (PeticionEstandar p, IContextoEmpresa ctx, EstablecerObligatorioEstandar caso, CancellationToken ct) =>
            {
                if (ctx.EmpresaId is null)
                {
                    return SinEmpresa();
                }

                var r = await caso.EjecutarAsync(ctx.EmpresaId.Value, p.Entidad, p.Clave, p.Obligatorio, ct).ConfigureAwait(false);
                return r.ASinContenido();
            })
            .WithSummary("Marca obligatorio (o no) un campo de serie para la empresa.")
            .RequierePermiso(Permisos.EmpresaAjustes);

        grupo.MapGet("/valores/{entidad}/{entidadId:guid}", async (string entidad, Guid entidadId, IContextoEmpresa ctx, ObtenerValores caso, CancellationToken ct) =>
            {
                if (ctx.EmpresaId is null)
                {
                    return SinEmpresa();
                }

                return Results.Ok(await caso.EjecutarAsync(ctx.EmpresaId.Value, entidad, entidadId, ct).ConfigureAwait(false));
            })
            .WithSummary("Campos personalizados de una instancia con sus valores actuales.")
            .RequireAuthorization();

        grupo.MapPut("/valores/{entidad}/{entidadId:guid}", async (string entidad, Guid entidadId, PeticionValores p, IContextoEmpresa ctx, GuardarValores caso, CancellationToken ct) =>
            {
                if (ctx.EmpresaId is null)
                {
                    return SinEmpresa();
                }

                var valores = (IReadOnlyDictionary<string, string?>)(p.Valores ?? new Dictionary<string, string?>());
                var r = await caso.EjecutarAsync(ctx.EmpresaId.Value, entidad, entidadId, valores, ct).ConfigureAwait(false);
                return r.ASinContenido();
            })
            .WithSummary("Guarda los valores de los campos personalizados de una instancia.")
            .RequireAuthorization();

        return rutas;
    }

    private static IResult SinEmpresa() =>
        ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
}
