using System.Text.Json;
using AlxorCore.Api.Comun;
using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using JsonOptions = Microsoft.AspNetCore.Http.Json.JsonOptions;

namespace AlxorCore.Api.Endpoints;

/// <summary>Endpoints del maestro de unidades de medida (compartido por las empresas del grupo).</summary>
public static class EndpointsUnidadesMedida
{
    public static IEndpointRouteBuilder MapearUnidadesMedida(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);
        var grupo = rutas.MapGroup("/unidades-medida").WithTags("Unidades de medida");

        grupo.MapGet("", async (bool? soloActivas, IContextoEmpresa contexto, MaestroUnidades maestro, CancellationToken ct) =>
                contexto.GrupoId is { } grupoId
                    ? Results.Ok(await maestro.ListarAsync(grupoId, soloActivas ?? false, ct).ConfigureAwait(false))
                    : SinEmpresa())
            .WithSummary("Lista las unidades de medida del grupo con cuántos artículos usan cada una. La primera vez se crean las 43 estándar y las que ya usen los artículos.")
            .RequierePermiso(Permisos.ProductoLeer);

        grupo.MapGet("/{id:guid}", async (Guid id, MaestroUnidades maestro, CancellationToken ct) =>
                (await maestro.ObtenerAsync(id, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Obtiene una unidad de medida.")
            .RequierePermiso(Permisos.ProductoLeer);

        grupo.MapGet("/{id:guid}/uso", async (Guid id, MaestroUnidades maestro, CancellationToken ct) =>
                (await maestro.UsoAsync(id, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Artículos que usan la unidad (como base, de compra, de venta o envase): el total y los 200 primeros.")
            .RequierePermiso(Permisos.ProductoLeer);

        grupo.MapPost("", async (DatosUnidadMedida datos, IContextoEmpresa contexto, MaestroUnidades maestro, CancellationToken ct) =>
            {
                if (contexto.GrupoId is not { } grupoId)
                {
                    return SinEmpresa();
                }

                var r = await maestro.CrearAsync(grupoId, datos, ct).ConfigureAwait(false);
                return r.EsCorrecto ? r.ACreado($"/unidades-medida/{r.Valor.Id}") : ResultadosHttp.AProblema(r.Error);
            })
            .WithSummary("Crea una unidad propia.")
            .RequierePermiso(Permisos.ProductoGestionar);

        grupo.MapPut("/{id:guid}", ActualizarAsync)
            .Accepts<DatosUnidadMedida>("application/json")
            .WithSummary("Actualiza una unidad. Solo cambia los campos enviados; los omitidos conservan su valor (null = vaciar). Cambiar el código lo cambia en los artículos.")
            .RequierePermiso(Permisos.ProductoGestionar);

        grupo.MapPost("/{id:guid}/restablecer", async (Guid id, MaestroUnidades maestro, CancellationToken ct) =>
                (await maestro.RestablecerAsync(id, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Devuelve una unidad estándar a los datos de la lista.")
            .RequierePermiso(Permisos.ProductoGestionar);

        grupo.MapPost("/{id:guid}/baja", async (Guid id, MaestroUnidades maestro, CancellationToken ct) =>
                (await maestro.CambiarEstadoAsync(id, false, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Da de baja la unidad: deja de ofrecerse y los artículos que la usan la conservan.")
            .RequierePermiso(Permisos.ProductoGestionar);

        grupo.MapPost("/{id:guid}/reactivar", async (Guid id, MaestroUnidades maestro, CancellationToken ct) =>
                (await maestro.CambiarEstadoAsync(id, true, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Vuelve a ofrecer una unidad dada de baja.")
            .RequierePermiso(Permisos.ProductoGestionar);

        grupo.MapPost("/{id:guid}/unificar/{destinoId:guid}", async (Guid id, Guid destinoId, MaestroUnidades maestro, CancellationToken ct) =>
                (await maestro.UnificarAsync(id, destinoId, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Junta una unidad propia repetida con otra: los artículos pasan a la segunda y la primera desaparece. 409 si algún artículo usa las dos.")
            .RequierePermiso(Permisos.ProductoGestionar);

        grupo.MapDelete("/{id:guid}", async (Guid id, MaestroUnidades maestro, CancellationToken ct) =>
                (await maestro.EliminarAsync(id, ct).ConfigureAwait(false)).ASinContenido())
            .WithSummary("Elimina una unidad propia que no use ningún artículo. Las estándar no se eliminan: se dan de baja.")
            .RequierePermiso(Permisos.ProductoGestionar);

        return rutas;
    }

    private static async Task<IResult> ActualizarAsync(Guid id, [FromBody] JsonElement cuerpo, IOptions<JsonOptions> json, MaestroUnidades maestro, CancellationToken ct)
    {
        var fusion = await ActualizacionParcial.FusionarAsync<UnidadMedidaDto, DatosUnidadMedida>(maestro.ObtenerAsync(id, ct), cuerpo, json.Value.SerializerOptions).ConfigureAwait(false);
        return fusion.EsFallo
            ? ResultadosHttp.AProblema(fusion.Error)
            : (await maestro.ActualizarAsync(id, fusion.Valor, ct).ConfigureAwait(false)).AOk();
    }

    private static IResult SinEmpresa() => ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
}
