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

/// <summary>Endpoints de los códigos de mercancía (nomenclatura combinada y TARIC), que comparten las empresas del grupo.</summary>
public static class EndpointsMercancias
{
    /// <summary>Un fichero con la nomenclatura.</summary>
    /// <param name="AnadirNuevos">Da de alta los códigos que no están; si no, solo pone al día los que hay.</param>
    /// <param name="Anio">Es la nomenclatura completa de ese año: los códigos que no vienen dejaron de valer al acabar el anterior.</param>
    public sealed record PeticionMercancias(string? ContenidoBase64, bool AnadirNuevos = true, int? Anio = null, bool Previsualizar = true);

    public static IEndpointRouteBuilder MapearMercancias(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);
        var codigos = rutas.MapGroup("/codigos-mercancia").WithTags("Códigos de mercancía");

        codigos.MapGet("", async (string? texto, bool? soloEnUso, int? limite, MaestroMercancias maestro, CancellationToken ct) =>
                Results.Ok(await maestro.ListarAsync(texto, soloEnUso ?? false, limite, ct).ConfigureAwait(false)))
            .WithSummary("Busca códigos por sus primeras cifras o por palabras de su descripción, con cuántos artículos y familias los llevan. Devuelve el total y los 500 primeros como mucho.")
            .Produces<ListaMercanciasDto>()
            .RequierePermiso(Permisos.ProductoLeer);
        codigos.MapGet("/unidades", () => Results.Ok(MaestroMercancias.Unidades))
            .WithSummary("Las unidades suplementarias de la nomenclatura combinada.")
            .Produces<IReadOnlyList<UnidadSuplementariaDto>>()
            .RequierePermiso(Permisos.ProductoLeer);
        codigos.MapGet("/comprobar", async (string? codigo, string? unidad, decimal? pesoNeto, MaestroMercancias maestro, CancellationToken ct) =>
                Results.Ok(await maestro.ComprobarAsync(codigo, unidad, pesoNeto, ct).ConfigureAwait(false)))
            .WithSummary("Qué es un código y cuántas unidades suplementarias lleva un artículo que se cuenta en esa unidad y pesa eso, si se puede calcular.")
            .Produces<MercanciaDeArticuloDto>()
            .RequierePermiso(Permisos.ProductoLeer);
        codigos.MapGet("/incompletos", async (MaestroMercancias maestro, CancellationToken ct) => Results.Ok(await maestro.IncompletosAsync(ct).ConfigureAwait(false)))
            .WithSummary("Mercancías de alta a las que les falta algo para declararlas: el código o uno vigente, el peso neto, el país de origen o las unidades suplementarias.")
            .Produces<ArticulosMercanciaDto>()
            .RequierePermiso(Permisos.ProductoLeer);
        codigos.MapGet("/{id:guid}", async (Guid id, MaestroMercancias maestro, CancellationToken ct) => (await maestro.ObtenerAsync(id, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Obtiene un código de mercancía.")
            .RequierePermiso(Permisos.ProductoLeer);
        codigos.MapGet("/{id:guid}/uso", async (Guid id, MaestroMercancias maestro, CancellationToken ct) => (await maestro.UsoAsync(id, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Artículos (los 200 primeros, con lo que les falta) y familias que llevan el código.")
            .RequierePermiso(Permisos.ProductoLeer);
        codigos.MapPost("", async (DatosCodigoMercancia datos, IContextoEmpresa contexto, MaestroMercancias maestro, CancellationToken ct) =>
            {
                if (contexto.GrupoId is not { } grupoId)
                {
                    return SinEmpresa();
                }

                var r = await maestro.CrearAsync(grupoId, datos, ct).ConfigureAwait(false);
                return r.EsCorrecto ? r.ACreado($"/codigos-mercancia/{r.Valor.Id}") : ResultadosHttp.AProblema(r.Error);
            })
            .WithSummary("Da de alta un código: 8 cifras (nomenclatura combinada) o 10 (TARIC), con o sin espacios. 409 si ya está.")
            .RequierePermiso(Permisos.ProductoGestionar);
        codigos.MapPut("/{id:guid}", ActualizarAsync)
            .Accepts<DatosCodigoMercancia>("application/json")
            .WithSummary("Actualiza un código. Solo cambia los campos enviados (null = vaciar). Cambiar sus cifras las cambia en los artículos y las familias que lo llevan.")
            .RequierePermiso(Permisos.ProductoGestionar);
        codigos.MapPost("/{id:guid}/sustituir/{destinoId:guid}", async (Guid id, Guid destinoId, MaestroMercancias maestro, CancellationToken ct) =>
                (await maestro.SustituirAsync(id, destinoId, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Pasa los artículos y las familias de un código a otro vigente. El primero deja de valer desde hoy.")
            .RequierePermiso(Permisos.ProductoGestionar);
        codigos.MapPost("/importar", ImportarAsync)
            .WithSummary("Pone al día los códigos con la nomenclatura del año (Excel o CSV, en Base64). Con previsualizar=true (lo normal) solo dice qué cambia y qué códigos en uso han dejado de valer.")
            .Produces<ImportacionMercanciasDto>()
            .RequierePermiso(Permisos.ProductoGestionar);
        codigos.MapDelete("/{id:guid}", async (Guid id, MaestroMercancias maestro, CancellationToken ct) => (await maestro.EliminarAsync(id, ct).ConfigureAwait(false)).ASinContenido())
            .WithSummary("Elimina un código que no lleve ningún artículo ni ninguna familia.")
            .RequierePermiso(Permisos.ProductoGestionar);

        return rutas;
    }

    private static async Task<IResult> ActualizarAsync(Guid id, [FromBody] JsonElement cuerpo, IOptions<JsonOptions> json, MaestroMercancias maestro, CancellationToken ct)
    {
        var fusion = await ActualizacionParcial.FusionarAsync<CodigoMercanciaDto, DatosCodigoMercancia>(maestro.ObtenerAsync(id, ct), cuerpo, json.Value.SerializerOptions).ConfigureAwait(false);
        return fusion.EsFallo ? ResultadosHttp.AProblema(fusion.Error) : (await maestro.ActualizarAsync(id, fusion.Valor, ct).ConfigureAwait(false)).AOk();
    }

    private static async Task<IResult> ImportarAsync(PeticionMercancias p, IContextoEmpresa contexto, ImportarMercancias caso, CancellationToken ct)
    {
        if (contexto.GrupoId is not { } grupoId)
        {
            return SinEmpresa();
        }

        FicheroMercancias fichero;
        try
        {
            fichero = LectorMercancias.Leer(Convert.FromBase64String(p.ContenidoBase64 ?? string.Empty));
        }
        catch (Exception ex) when (ex is FormatException or InvalidDataException or InvalidOperationException)
        {
            return ResultadosHttp.AProblema(Error.Validacion("importar.archivo_invalido", "No se pudo leer el archivo. " + (ex is FormatException ? "No es un base64 válido." : ex.Message)));
        }

        return (await caso.EjecutarAsync(grupoId, fichero, new OpcionesImportarMercancias(p.AnadirNuevos, p.Anio, p.Previsualizar), ct).ConfigureAwait(false)).AOk();
    }

    private static IResult SinEmpresa() => ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
}
