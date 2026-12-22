using System.Security.Claims;
using AlxorCore.Analitica.Aplicacion;
using AlxorCore.Api.Comun;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Tesoreria.Aplicacion;

namespace AlxorCore.Api.Endpoints;

/// <summary>
/// Endpoints de <b>consolidación de grupo</b> (holding): cuadro de mando que suma ventas, gastos,
/// resultado y tesorería de todas las sociedades del grupo, con desglose por sociedad. Solo
/// consolida las sociedades a las que el usuario tiene acceso (membresía activa).
/// </summary>
public static class EndpointsConsolidacion
{
    public static IEndpointRouteBuilder MapearConsolidacion(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);

        rutas.MapGet("/grupo/consolidado", ConsolidadoAsync)
            .WithTags("Grupo")
            .WithSummary("Cuadro de mando consolidado del grupo: ventas, gastos, resultado y tesorería por sociedad.")
            .RequierePermiso(Permisos.InformeLeer);

        return rutas;
    }

    private static async Task<IResult> ConsolidadoAsync(
        int? ejercicio,
        ClaimsPrincipal usuario,
        IContextoEmpresaMutable ctx, IReloj reloj,
        IConsultasOrganizacion organizacion,
        IConsultaFacturas facturas,
        IConsultaGastos gastos,
        ObtenerPosicionTesoreria posicion,
        CancellationToken ct)
    {
        if (ctx.GrupoId is null)
        {
            return SinEmpresa();
        }

        var usuarioId = usuario.ObtenerUsuarioId();
        if (usuarioId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("usuario.no_identificado", "No se pudo identificar al usuario."));
        }

        var anio = ejercicio ?? reloj.Hoy.Year;
        var desde = new DateOnly(anio, 1, 1);
        var hasta = new DateOnly(anio, 12, 31);

        var sociedadesGrupo = await organizacion.ListarEmpresasDeGrupoAsync(ctx.GrupoId.Value, ct).ConfigureAwait(false);
        var accesibles = (await organizacion.ListarEmpresasDeUsuarioAsync(usuarioId.Value, ct).ConfigureAwait(false))
            .Select(e => e.Id).ToHashSet();
        var visibles = sociedadesGrupo.Where(e => accesibles.Contains(e.Id)).ToList();

        var original = ctx.EmpresaId;
        var filas = new List<FilaSociedadConsolidada>();
        try
        {
            foreach (var soc in visibles)
            {
                // Fijamos el contexto en cada sociedad: el filtro multiempresa (EF) y la RLS de
                // PostgreSQL quedan alineados con la empresa que estamos consultando.
                ctx.Fijar(soc.Id);

                var ventas = (await facturas.TotalesPorCentroAsync(soc.Id, desde, hasta, ct).ConfigureAwait(false)).Sum(x => x.Base);
                var gasto = (await gastos.TotalesPorCentroAsync(soc.Id, desde, hasta, ct).ConfigureAwait(false)).Sum(x => x.Base);
                var tesoreria = (await posicion.EjecutarAsync(soc.Id, ct).ConfigureAwait(false)).Total;

                filas.Add(new FilaSociedadConsolidada(soc.Id, soc.RazonSocial, ventas, gasto, ventas - gasto, tesoreria));
            }
        }
        finally
        {
            // Restauramos la empresa activa original para el resto de la petición (auditoría, etc.).
            if (original.HasValue)
            {
                ctx.Fijar(original.Value);
            }
        }

        return Results.Ok(ConsolidadorGrupo.Construir(anio, sociedadesGrupo.Count, filas));
    }

    private static IResult SinEmpresa() =>
        ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
}
