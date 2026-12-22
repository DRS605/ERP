using System.Text.Json;
using JsonOptions = Microsoft.AspNetCore.Http.Json.JsonOptions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using AlxorCore.Api.Comun;
using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Api.Endpoints;

/// <summary>Endpoints REST de las características de los artículos: el maestro, sus valores en cada artículo y las variantes que distinguen.</summary>
public static class EndpointsCaracteristicas
{
    public static IEndpointRouteBuilder MapearCaracteristicas(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);

        var caracteristicas = rutas.MapGroup("/caracteristicas").WithTags("Características");

        caracteristicas.MapGet("", async (IContextoEmpresa contexto, ListarCaracteristicas caso, CancellationToken ct) =>
                contexto.GrupoId is { } grupoId ? Results.Ok(await caso.EjecutarAsync(grupoId, ct).ConfigureAwait(false)) : SinEmpresa())
            .WithSummary("Lista las características de los artículos (Color, Calibre, Certificado…), también las de baja, con los artículos y familias que las llevan.")
            .Produces<IReadOnlyList<CaracteristicaDto>>()
            .RequierePermiso(Permisos.ProductoLeer);

        caracteristicas.MapGet("/{id:guid}", async (Guid id, ListarCaracteristicas caso, CancellationToken ct) =>
                (await caso.UnaAsync(id, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Una característica.")
            .Produces<CaracteristicaDto>()
            .RequierePermiso(Permisos.ProductoLeer);

        caracteristicas.MapGet("/{id:guid}/uso", async (Guid id, ListarCaracteristicas caso, CancellationToken ct) =>
                (await caso.UsoAsync(id, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Dónde se usa: las familias que la llevan y cuántos artículos tienen o han tenido cada valor.")
            .Produces<UsoCaracteristicaDto>()
            .RequierePermiso(Permisos.ProductoLeer);

        caracteristicas.MapGet("/{id:guid}/articulos", async (Guid id, ListarCaracteristicas caso, CancellationToken ct) =>
                (await caso.ArticulosAsync(id, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Los artículos que tienen hoy un valor, y cuál.")
            .Produces<IReadOnlyList<ArticuloConCaracteristicaDto>>()
            .RequierePermiso(Permisos.ProductoLeer);

        caracteristicas.MapPost("", async (DatosCaracteristica datos, IContextoEmpresa contexto, CrearCaracteristica caso, CancellationToken ct) =>
                contexto.GrupoId is { } grupoId ? (await caso.EjecutarAsync(grupoId, datos, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Crea una característica: de lista (con sus valores), texto, número (con su unidad, decimales y límites), sí o no, o fecha.")
            .Produces<CaracteristicaDto>()
            .RequierePermiso(Permisos.ProductoGestionar);

        caracteristicas.MapPut("/{id:guid}", ActualizarAsync)
            .Accepts<DatosCaracteristica>("application/json")
            .WithSummary("Actualiza una característica. Solo cambia los campos enviados. Con valores en los artículos no cambia de tipo (409 caracteristica.tipo_en_uso) ni pierde los que tengan (409 caracteristica.valor_en_uso).")
            .Produces<CaracteristicaDto>()
            .RequierePermiso(Permisos.ProductoGestionar);

        caracteristicas.MapPost("/{id:guid}/valores/cambiar", async (Guid id, DatosCambioValor datos, ActualizarCaracteristica caso, CancellationToken ct) =>
                (await caso.CambiarValorAsync(id, datos, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Cambia un valor de la lista por otro y lo lleva a los artículos, a su histórico y a las variantes. Si el nuevo ya está, los dos quedan en uno.")
            .Produces<CambioValorDto>()
            .RequierePermiso(Permisos.ProductoGestionar);

        caracteristicas.MapPost("/{id:guid}/baja", async (Guid id, BajasCaracteristicas caso, CancellationToken ct) =>
                (await caso.CambiarEstadoAsync(id, false, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Da de baja la característica: no se ofrece ni se exige, y los artículos que tienen valor lo conservan.")
            .Produces<CaracteristicaDto>()
            .RequierePermiso(Permisos.ProductoGestionar);

        caracteristicas.MapPost("/{id:guid}/reactivar", async (Guid id, BajasCaracteristicas caso, CancellationToken ct) =>
                (await caso.CambiarEstadoAsync(id, true, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Reactiva una característica de baja.")
            .Produces<CaracteristicaDto>()
            .RequierePermiso(Permisos.ProductoGestionar);

        caracteristicas.MapDelete("/{id:guid}", async (Guid id, BajasCaracteristicas caso, CancellationToken ct) =>
                (await caso.EliminarAsync(id, ct).ConfigureAwait(false)).ASinContenido())
            .WithSummary("Elimina una característica que no se usa. Si la llevan familias, artículos o variantes responde 409 caracteristica.en_uso: se da de baja.")
            .RequierePermiso(Permisos.ProductoGestionar);

        var productos = rutas.MapGroup("/productos").WithTags("Productos");

        productos.MapGet("/{id:guid}/caracteristicas", async (Guid id, CaracteristicasDeArticulo caso, CancellationToken ct) =>
                (await caso.ObtenerAsync(id, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Las características del artículo, con su valor de hoy y los anteriores: las de su familia en su orden, las que tiene además y las que distinguen a sus variantes.")
            .Produces<IReadOnlyList<CaracteristicaArticuloDto>>()
            .RequierePermiso(Permisos.ProductoLeer);

        productos.MapPut("/{id:guid}/caracteristicas", async (Guid id, DatosCaracteristicasArticulo datos, CaracteristicasDeArticulo caso, CancellationToken ct) =>
                (await caso.GuardarAsync(id, datos, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Pone los valores enviados desde un día (hoy, si no se dice); los anteriores quedan en el histórico. Un valor vacío lo quita. Lo que no se envía no cambia.")
            .Produces<IReadOnlyList<CaracteristicaArticuloDto>>()
            .RequierePermiso(Permisos.ProductoGestionar);

        productos.MapPut("/{id:guid}/caracteristicas/{caracteristicaId:guid}", async (Guid id, Guid caracteristicaId, DatosHistoricoCaracteristica datos, CaracteristicasDeArticulo caso, CancellationToken ct) =>
                (await caso.GuardarHistoricoAsync(id, caracteristicaId, datos, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Corrige el histórico de una característica en el artículo: los valores enviados, cada uno con su fecha, sustituyen a los que tiene.")
            .Produces<IReadOnlyList<CaracteristicaArticuloDto>>()
            .RequierePermiso(Permisos.ProductoGestionar);

        productos.MapPost("/{id:guid}/variantes/combinar", async (Guid id, DatosVariantes datos, CrearVariante caso, CancellationToken ct) =>
                (await caso.CombinarAsync(id, datos, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Crea de una vez las variantes que faltan de todas las combinaciones de los valores dados (tallas × colores). Las que ya existen se dejan como están.")
            .Produces<VariantesCreadasDto>()
            .RequierePermiso(Permisos.ProductoGestionar);

        return rutas;
    }

    private static async Task<IResult> ActualizarAsync(Guid id, [FromBody] JsonElement cuerpo, IOptions<JsonOptions> json, ListarCaracteristicas consulta, ActualizarCaracteristica caso, CancellationToken ct)
    {
        var actual = await consulta.UnaAsync(id, ct).ConfigureAwait(false);
        if (actual.EsFallo)
        {
            return ResultadosHttp.AProblema(actual.Error);
        }

        var fusion = ActualizacionParcial.Fusionar<CaracteristicaDto, DatosCaracteristica>(actual.Valor, cuerpo, json.Value.SerializerOptions);
        return fusion.EsFallo ? ResultadosHttp.AProblema(fusion.Error) : (await caso.EjecutarAsync(id, fusion.Valor, ct).ConfigureAwait(false)).AOk();
    }

    private static IResult SinEmpresa() => ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
}
