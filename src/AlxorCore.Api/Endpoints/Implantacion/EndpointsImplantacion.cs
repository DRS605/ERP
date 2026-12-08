using AlxorCore.Api.Comun;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;

namespace AlxorCore.Api.Endpoints.Implantacion;

/// <summary>
/// Endpoints de <b>implantación</b>: exportar la configuración de una empresa como plantilla e
/// importarla en otra. Es la herramienta base para implantar clientes de forma rápida y repetible
/// (montar una empresa de referencia, exportarla y clonarla en cada alta). Solo mueve configuración
/// (módulos activos, roles a medida, campos personalizados, centros de coste), nunca datos de negocio,
/// y exige permiso de ajustes.
/// </summary>
public static class EndpointsImplantacion
{
    public static IEndpointRouteBuilder MapearImplantacion(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);

        var grupo = rutas.MapGroup("/implantacion").WithTags("Implantación");

        grupo.MapGet("/plantilla", async (IContextoEmpresa ctx, ServicioImplantacion servicio, CancellationToken ct) =>
            {
                if (ctx.EmpresaId is null)
                {
                    return SinEmpresa();
                }

                var plantilla = await servicio.ExportarAsync(ctx.EmpresaId.Value, ct).ConfigureAwait(false);
                return Results.Ok(plantilla);
            })
            .WithSummary("Exporta la configuración de implantación de la empresa (módulos, roles, campos, centros).")
            .RequierePermiso(Permisos.EmpresaAjustes);

        grupo.MapPost("/plantilla", async (PlantillaImplantacion plantilla, IContextoEmpresa ctx, ServicioImplantacion servicio, CancellationToken ct) =>
            {
                if (ctx.EmpresaId is null)
                {
                    return SinEmpresa();
                }

                var resumen = await servicio.ImportarAsync(ctx.EmpresaId.Value, plantilla, ct).ConfigureAwait(false);
                return Results.Ok(resumen);
            })
            .WithSummary("Aplica una plantilla de implantación a la empresa (aditivo, sin duplicar lo existente).")
            .RequierePermiso(Permisos.EmpresaAjustes);

        return rutas;
    }

    private static IResult SinEmpresa() =>
        Results.Problem(title: "Sin empresa seleccionada", detail: "Selecciona una empresa antes de operar.", statusCode: StatusCodes.Status400BadRequest);
}
