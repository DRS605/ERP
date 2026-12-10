using AlxorCore.Api.Comun;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Organizacion.Aplicacion.CasosDeUso;

namespace AlxorCore.Api.Endpoints;

/// <summary>
/// Endpoints REST de <b>parámetros</b> de la instalación. De momento, la <b>codificación</b> de los
/// maestros (longitud fija del código autonumerado). Los parámetros de codificación pertenecen al grupo.
/// </summary>
public static class EndpointsParametros
{
    public static IEndpointRouteBuilder MapearParametros(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);

        var g = rutas.MapGroup("/parametros").WithTags("Parámetros");

        g.MapGet("/codificacion", ListarCodificacionAsync)
            .WithSummary("Longitud del código de cada maestro (cliente, proveedor, agricultor).")
            .RequierePermiso(Permisos.EmpresaAjustes);

        g.MapPut("/codificacion", GuardarCodificacionAsync)
            .WithSummary("Fija la longitud del código (relleno con ceros) de los maestros.")
            .RequierePermiso(Permisos.EmpresaAjustes);

        return rutas;
    }

    /// <summary>Un parámetro de codificación a guardar.</summary>
    public sealed record ParametroCodificacionPeticion(string Entidad, int Longitud);

    private static async Task<IResult> ListarCodificacionAsync(IContextoEmpresa contexto, GestionParametrosCodificacion caso, CancellationToken ct)
    {
        if (contexto.GrupoId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        return Results.Ok(await caso.ListarAsync(contexto.GrupoId.Value, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> GuardarCodificacionAsync(IReadOnlyList<ParametroCodificacionPeticion> peticion, IContextoEmpresa contexto, GestionParametrosCodificacion caso, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(peticion);
        if (contexto.GrupoId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        foreach (var p in peticion)
        {
            var r = await caso.GuardarAsync(contexto.GrupoId.Value, p.Entidad, p.Longitud, ct).ConfigureAwait(false);
            if (r.EsFallo)
            {
                return ResultadosHttp.AProblema(r.Error);
            }
        }

        return Results.NoContent();
    }
}
