using AlxorCore.Api.Comun;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Organizacion.Aplicacion.CasosDeUso;

namespace AlxorCore.Api.Endpoints;

/// <summary>
/// Endpoints de <b>módulos activables</b> por empresa. El plan de suscripción fija la base; aquí cada
/// empresa puede encender o apagar módulos concretos (ocultar lo que no usa, habilitar verticales como
/// Agro a clientes concretos). El menú y la navegación de la aplicación lo respetan.
/// </summary>
public static class EndpointsModulos
{
    /// <summary>Cuerpo para fijar el estado de un módulo. <c>activo = null</c> vuelve al plan.</summary>
    public sealed record PeticionModulo(bool? Activo);

    public static IEndpointRouteBuilder MapearModulos(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);

        var grupo = rutas.MapGroup("/modulos").WithTags("Módulos");

        grupo.MapGet("", async (IContextoEmpresa ctx, ListarModulos caso, CancellationToken ct) =>
            {
                if (ctx.EmpresaId is null)
                {
                    return SinEmpresa();
                }

                return (await caso.EjecutarAsync(ctx.EmpresaId.Value, ct).ConfigureAwait(false)).AOk();
            })
            .WithSummary("Lista los módulos con su estado efectivo para la empresa activa.")
            .RequireAuthorization();

        grupo.MapGet("/activos", async (IContextoEmpresa ctx, ModulosActivos caso, CancellationToken ct) =>
            {
                if (ctx.EmpresaId is null)
                {
                    return SinEmpresa();
                }

                return (await caso.EjecutarAsync(ctx.EmpresaId.Value, ct).ConfigureAwait(false)).AOk();
            })
            .WithSummary("Claves de los módulos activos de la empresa (para el menú).")
            .RequireAuthorization();

        grupo.MapPut("/{clave}", async (string clave, PeticionModulo p, IContextoEmpresa ctx, EstablecerModulo caso, CancellationToken ct) =>
            {
                if (ctx.EmpresaId is null)
                {
                    return SinEmpresa();
                }

                var r = await caso.EjecutarAsync(ctx.EmpresaId.Value, clave, new EstablecerModuloComando(p.Activo), ct).ConfigureAwait(false);
                return r.ASinContenido();
            })
            .WithSummary("Activa, desactiva o restaura al plan un módulo para la empresa activa.")
            .RequierePermiso(Permisos.EmpresaAjustes);

        return rutas;
    }

    private static IResult SinEmpresa() =>
        ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
}
