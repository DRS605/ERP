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

/// <summary>Endpoints de marcas y fabricantes de los artículos (compartidos por las empresas del grupo).</summary>
public static class EndpointsMarcas
{
    public static IEndpointRouteBuilder MapearMarcas(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);
        var marcas = rutas.MapGroup("/marcas").WithTags("Marcas y fabricantes");

        marcas.MapGet("", async (bool? soloActivas, MaestroMarcas maestro, CancellationToken ct) => Results.Ok(await maestro.ListarMarcasAsync(soloActivas ?? false, ct).ConfigureAwait(false)))
            .WithSummary("Lista las marcas con su fabricante y cuántos artículos lleva cada una.")
            .RequierePermiso(Permisos.ProductoLeer);
        marcas.MapGet("/{id:guid}", async (Guid id, MaestroMarcas maestro, CancellationToken ct) => (await maestro.MarcaAsync(id, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Obtiene una marca.")
            .RequierePermiso(Permisos.ProductoLeer);
        marcas.MapGet("/{id:guid}/articulos", async (Guid id, MaestroMarcas maestro, CancellationToken ct) => (await maestro.UsoMarcaAsync(id, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Artículos de la marca: el total y los 200 primeros.")
            .RequierePermiso(Permisos.ProductoLeer);
        marcas.MapPost("", async (DatosMarca datos, IContextoEmpresa contexto, MaestroMarcas maestro, CancellationToken ct) =>
            {
                if (contexto.GrupoId is not { } grupoId)
                {
                    return SinEmpresa();
                }

                var r = await maestro.CrearMarcaAsync(grupoId, datos, ct).ConfigureAwait(false);
                return r.EsCorrecto ? r.ACreado($"/marcas/{r.Valor.Id}") : ResultadosHttp.AProblema(r.Error);
            })
            .WithSummary("Crea una marca. 409 si ya hay otra con ese nombre, sin mirar mayúsculas ni tildes.")
            .RequierePermiso(Permisos.ProductoGestionar);
        marcas.MapPut("/{id:guid}", ActualizarMarcaAsync)
            .Accepts<DatosMarca>("application/json")
            .WithSummary("Actualiza una marca. Solo cambia los campos enviados (null = vaciar). Cambiar el nombre lo cambia en sus artículos.")
            .RequierePermiso(Permisos.ProductoGestionar);
        marcas.MapPost("/{id:guid}/baja", async (Guid id, MaestroMarcas maestro, CancellationToken ct) => (await maestro.CambiarEstadoMarcaAsync(id, false, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Da de baja la marca: deja de ofrecerse y los artículos que la llevan la conservan.")
            .RequierePermiso(Permisos.ProductoGestionar);
        marcas.MapPost("/{id:guid}/reactivar", async (Guid id, MaestroMarcas maestro, CancellationToken ct) => (await maestro.CambiarEstadoMarcaAsync(id, true, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Vuelve a ofrecer una marca dada de baja.")
            .RequierePermiso(Permisos.ProductoGestionar);
        marcas.MapPost("/{id:guid}/unificar/{destinoId:guid}", async (Guid id, Guid destinoId, MaestroMarcas maestro, CancellationToken ct) =>
                (await maestro.UnificarMarcaAsync(id, destinoId, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Junta una marca repetida con otra: sus artículos pasan a la segunda, que se reconoce también por el nombre de la primera.")
            .RequierePermiso(Permisos.ProductoGestionar);
        marcas.MapDelete("/{id:guid}", async (Guid id, MaestroMarcas maestro, CancellationToken ct) => (await maestro.EliminarMarcaAsync(id, ct).ConfigureAwait(false)).ASinContenido())
            .WithSummary("Elimina una marca que no lleve ningún artículo.")
            .RequierePermiso(Permisos.ProductoGestionar);

        var fabricantes = rutas.MapGroup("/fabricantes").WithTags("Marcas y fabricantes");

        fabricantes.MapGet("", async (bool? soloActivos, MaestroMarcas maestro, CancellationToken ct) => Results.Ok(await maestro.ListarFabricantesAsync(soloActivos ?? false, ct).ConfigureAwait(false)))
            .WithSummary("Lista los fabricantes con sus marcas, cuántos artículos lleva cada uno y los datos que le faltan para la venta a distancia.")
            .RequierePermiso(Permisos.ProductoLeer);
        fabricantes.MapGet("/{id:guid}", async (Guid id, MaestroMarcas maestro, CancellationToken ct) => (await maestro.FabricanteAsync(id, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Obtiene un fabricante.")
            .RequierePermiso(Permisos.ProductoLeer);
        fabricantes.MapGet("/{id:guid}/articulos", async (Guid id, MaestroMarcas maestro, CancellationToken ct) => (await maestro.UsoFabricanteAsync(id, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Artículos del fabricante: el total y los 200 primeros.")
            .RequierePermiso(Permisos.ProductoLeer);
        fabricantes.MapPost("", async (DatosFabricante datos, IContextoEmpresa contexto, MaestroMarcas maestro, CancellationToken ct) =>
            {
                if (contexto.GrupoId is not { } grupoId)
                {
                    return SinEmpresa();
                }

                var r = await maestro.CrearFabricanteAsync(grupoId, datos, ct).ConfigureAwait(false);
                return r.EsCorrecto ? r.ACreado($"/fabricantes/{r.Valor.Id}") : ResultadosHttp.AProblema(r.Error);
            })
            .WithSummary("Crea un fabricante. 409 si ya hay otro con ese nombre, sin mirar mayúsculas ni tildes.")
            .RequierePermiso(Permisos.ProductoGestionar);
        fabricantes.MapPut("/{id:guid}", ActualizarFabricanteAsync)
            .Accepts<DatosFabricante>("application/json")
            .WithSummary("Actualiza un fabricante. Solo cambia los campos enviados (null = vaciar). Cambiar el nombre lo cambia en sus artículos.")
            .RequierePermiso(Permisos.ProductoGestionar);
        fabricantes.MapPost("/{id:guid}/baja", async (Guid id, MaestroMarcas maestro, CancellationToken ct) => (await maestro.CambiarEstadoFabricanteAsync(id, false, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Da de baja el fabricante: deja de ofrecerse y los artículos que lo llevan lo conservan.")
            .RequierePermiso(Permisos.ProductoGestionar);
        fabricantes.MapPost("/{id:guid}/reactivar", async (Guid id, MaestroMarcas maestro, CancellationToken ct) => (await maestro.CambiarEstadoFabricanteAsync(id, true, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Vuelve a ofrecer un fabricante dado de baja.")
            .RequierePermiso(Permisos.ProductoGestionar);
        fabricantes.MapPost("/{id:guid}/unificar/{destinoId:guid}", async (Guid id, Guid destinoId, MaestroMarcas maestro, CancellationToken ct) =>
                (await maestro.UnificarFabricanteAsync(id, destinoId, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Junta un fabricante repetido con otro: sus artículos y sus marcas pasan al segundo, que se reconoce también por el nombre del primero.")
            .RequierePermiso(Permisos.ProductoGestionar);
        fabricantes.MapDelete("/{id:guid}", async (Guid id, MaestroMarcas maestro, CancellationToken ct) => (await maestro.EliminarFabricanteAsync(id, ct).ConfigureAwait(false)).ASinContenido())
            .WithSummary("Elimina un fabricante que no lleve ningún artículo ni sea el de ninguna marca.")
            .RequierePermiso(Permisos.ProductoGestionar);

        return rutas;
    }

    private static async Task<IResult> ActualizarMarcaAsync(Guid id, [FromBody] JsonElement cuerpo, IOptions<JsonOptions> json, MaestroMarcas maestro, CancellationToken ct)
    {
        var fusion = await ActualizacionParcial.FusionarAsync<MarcaDto, DatosMarca>(maestro.MarcaAsync(id, ct), cuerpo, json.Value.SerializerOptions).ConfigureAwait(false);
        return fusion.EsFallo ? ResultadosHttp.AProblema(fusion.Error) : (await maestro.ActualizarMarcaAsync(id, fusion.Valor, ct).ConfigureAwait(false)).AOk();
    }

    private static async Task<IResult> ActualizarFabricanteAsync(Guid id, [FromBody] JsonElement cuerpo, IOptions<JsonOptions> json, MaestroMarcas maestro, CancellationToken ct)
    {
        var fusion = await ActualizacionParcial.FusionarAsync<FabricanteDto, DatosFabricante>(maestro.FabricanteAsync(id, ct), cuerpo, json.Value.SerializerOptions).ConfigureAwait(false);
        return fusion.EsFallo ? ResultadosHttp.AProblema(fusion.Error) : (await maestro.ActualizarFabricanteAsync(id, fusion.Valor, ct).ConfigureAwait(false)).AOk();
    }

    private static IResult SinEmpresa() => ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
}
