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

/// <summary>Endpoints de las mercancías peligrosas (lista del ADR), que comparten las empresas del grupo.</summary>
public static class EndpointsPeligrosas
{
    /// <summary>Un fichero con la lista del ADR.</summary>
    /// <param name="AnadirNuevas">Da de alta las que no están; si no, solo pone al día las que hay.</param>
    /// <param name="ListaCompleta">Es la lista entera: las que no vienen se dan de baja.</param>
    public sealed record PeticionPeligrosas(string? ContenidoBase64, bool AnadirNuevas = true, bool ListaCompleta = false, bool Previsualizar = true);

    public static IEndpointRouteBuilder MapearPeligrosas(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);
        var peligrosas = rutas.MapGroup("/mercancias-peligrosas").WithTags("Mercancías peligrosas");

        peligrosas.MapGet("", async (string? texto, bool? soloEnUso, bool? soloActivas, int? limite, MaestroPeligrosas maestro, CancellationToken ct) =>
                Results.Ok(await maestro.ListarAsync(texto, soloEnUso ?? false, soloActivas ?? false, limite, ct).ConfigureAwait(false)))
            .WithSummary("Busca mercancías peligrosas por su número ONU o por palabras de su designación, con cuántos artículos las llevan. Devuelve el total y las 500 primeras como mucho.")
            .Produces<ListaPeligrosasDto>()
            .RequierePermiso(Permisos.ProductoLeer);
        peligrosas.MapGet("/articulos", async (Guid? mercanciaId, MaestroPeligrosas maestro, CancellationToken ct) => Results.Ok(await maestro.ArticulosAsync(mercanciaId, ct).ConfigureAwait(false)))
            .WithSummary("Artículos que son mercancía peligrosa, con lo que sale de cada uno en la carta de porte y lo que le falta. Con mercanciaId, los de esa entrada, también los de baja.")
            .Produces<ArticulosPeligrososDto>()
            .RequierePermiso(Permisos.ProductoLeer);
        peligrosas.MapGet("/{id:guid}", async (Guid id, MaestroPeligrosas maestro, CancellationToken ct) => (await maestro.ObtenerAsync(id, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Obtiene una mercancía peligrosa.")
            .RequierePermiso(Permisos.ProductoLeer);
        peligrosas.MapGet("/{id:guid}/comprobar", async (Guid id, string? unidad, decimal? pesoNeto, string? nombreTecnico, RegimenAdr? regimen, decimal? cantidad, bool? contaminante, MaestroPeligrosas maestro, CancellationToken ct) =>
                (await maestro.ComprobarAsync(new DatosAdrArticulo(id, nombreTecnico, regimen ?? RegimenAdr.Completo, cantidad, contaminante ?? false), unidad, pesoNeto, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Cómo queda en la carta de porte un artículo con esa mercancía: su descripción, los litros o kilos por unidad si se pueden calcular y lo que falta.")
            .RequierePermiso(Permisos.ProductoLeer);
        peligrosas.MapPost("", async (DatosMercanciaPeligrosa datos, IContextoEmpresa contexto, MaestroPeligrosas maestro, CancellationToken ct) =>
            {
                if (contexto.GrupoId is not { } grupoId)
                {
                    return SinEmpresa();
                }

                var r = await maestro.CrearAsync(grupoId, datos, ct).ConfigureAwait(false);
                return r.EsCorrecto ? r.ACreado($"/mercancias-peligrosas/{r.Valor.Id}") : ResultadosHttp.AProblema(r.Error);
            })
            .WithSummary("Da de alta una mercancía peligrosa. Obligatorios, el número ONU, la designación y la clase. 409 si ya está con el mismo grupo de embalaje y la misma designación.")
            .RequierePermiso(Permisos.ProductoGestionar);
        peligrosas.MapPut("/{id:guid}", ActualizarAsync)
            .Accepts<DatosMercanciaPeligrosa>("application/json")
            .WithSummary("Actualiza una mercancía peligrosa. Solo cambia los campos enviados (null = vaciar); con activa=false deja de poderse elegir.")
            .RequierePermiso(Permisos.ProductoGestionar);
        peligrosas.MapPost("/importar", ImportarAsync)
            .WithSummary("Pone al día la lista con la Tabla A del ADR (Excel o CSV, en Base64). Con previsualizar=true (lo normal) solo dice qué cambia y qué entradas en uso ya no vienen.")
            .Produces<ImportacionPeligrosasDto>()
            .RequierePermiso(Permisos.ProductoGestionar);
        peligrosas.MapDelete("/{id:guid}", async (Guid id, MaestroPeligrosas maestro, CancellationToken ct) => (await maestro.EliminarAsync(id, ct).ConfigureAwait(false)).ASinContenido())
            .WithSummary("Elimina una mercancía peligrosa que no lleve ningún artículo.")
            .RequierePermiso(Permisos.ProductoGestionar);

        return rutas;
    }

    private static async Task<IResult> ActualizarAsync(Guid id, [FromBody] JsonElement cuerpo, IOptions<JsonOptions> json, MaestroPeligrosas maestro, CancellationToken ct)
    {
        var fusion = await ActualizacionParcial.FusionarAsync<MercanciaPeligrosaDto, DatosMercanciaPeligrosa>(maestro.ObtenerAsync(id, ct), cuerpo, json.Value.SerializerOptions).ConfigureAwait(false);
        return fusion.EsFallo ? ResultadosHttp.AProblema(fusion.Error) : (await maestro.ActualizarAsync(id, fusion.Valor, ct).ConfigureAwait(false)).AOk();
    }

    private static async Task<IResult> ImportarAsync(PeticionPeligrosas p, IContextoEmpresa contexto, ImportarPeligrosas caso, CancellationToken ct)
    {
        if (contexto.GrupoId is not { } grupoId)
        {
            return SinEmpresa();
        }

        FicheroPeligrosas fichero;
        try
        {
            fichero = LectorPeligrosas.Leer(Convert.FromBase64String(p.ContenidoBase64 ?? string.Empty));
        }
        catch (Exception ex) when (ex is FormatException or InvalidDataException or InvalidOperationException)
        {
            return ResultadosHttp.AProblema(Error.Validacion("importar.archivo_invalido", "No se pudo leer el archivo. " + (ex is FormatException ? "No es un base64 válido." : ex.Message)));
        }

        return (await caso.EjecutarAsync(grupoId, fichero, new OpcionesImportarPeligrosas(p.AnadirNuevas, p.ListaCompleta, p.Previsualizar), ct).ConfigureAwait(false)).AOk();
    }

    private static IResult SinEmpresa() => ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
}
