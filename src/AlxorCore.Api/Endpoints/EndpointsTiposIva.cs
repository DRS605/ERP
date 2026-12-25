using System.Text.Json;
using AlxorCore.Api.Comun;
using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using JsonOptions = Microsoft.AspNetCore.Http.Json.JsonOptions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace AlxorCore.Api.Endpoints;

/// <summary>Endpoints REST del catálogo de tipos de IVA configurable por empresa.</summary>
public static class EndpointsTiposIva
{
    public static IEndpointRouteBuilder MapearTiposIva(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);

        var g = rutas.MapGroup("/tipos-iva").WithTags("Tipos de IVA");

        g.MapGet("", ListarAsync)
            .WithSummary("Lista los tipos de IVA de la empresa (siembra el estándar la primera vez).")
            .RequireAuthorization();

        g.MapGet("/claves", () => Results.Ok(new
        {
            ClavesDeclaracion.Regimenes,
            ClavesDeclaracion.RegimenesIgic,
            ClavesDeclaracion.Calificaciones,
            Clases = Enum.GetValues<ClaseIva>().Select(c => new { Clase = c, Bienes = ClavesDeclaracion.DeClase(c), Servicios = ClavesDeclaracion.DeClase(c, servicio: true) }),
        }))
            .WithSummary("Claves de régimen y calificaciones con las que se declara un tipo de IVA en VERI*FACTU y en el SII.")
            .RequireAuthorization();

        g.MapPost("", CrearAsync)
            .WithSummary("Crea un tipo de IVA (con su clase: ordinario, exento, no sujeto, ISP, importación, intracomunitario).")
            .RequierePermiso(Permisos.EmpresaAjustes);

        g.MapPost("/canarias", AnadirCanariasAsync)
            .WithSummary("Añade los tipos del IGIC canario que falten (editables). Devuelve los añadidos.")
            .RequierePermiso(Permisos.EmpresaAjustes);

        g.MapPut("/{id:guid}", ActualizarAsync)
            .Accepts<PeticionTipoIva>("application/json")
            .WithSummary("Actualiza un tipo de IVA (nombre, porcentaje, recargo, clase, mención y estado).")
            .RequierePermiso(Permisos.EmpresaAjustes);

        g.MapGet("/{id:guid}/impositivos", ListarImpositivosAsync)
            .WithSummary("Lista los tipos impositivos (versiones por centro y fecha) de un tipo de IVA.")
            .RequireAuthorization();

        g.MapPost("/{id:guid}/impositivos", CrearImpositivoAsync)
            .WithSummary("Añade un tipo impositivo (porcentaje vigente desde una fecha, por centro, con cuentas, territorio, régimen y libro).")
            .RequierePermiso(Permisos.EmpresaAjustes);

        g.MapGet("/{id:guid}/impositivos/vigente", ResolverImpositivoAsync)
            .WithSummary("Resuelve el tipo impositivo vigente de un tipo de IVA en un centro y a una fecha.")
            .RequireAuthorization();

        g.MapPut("/impositivos/{impId:guid}", ActualizarImpositivoAsync)
            .Accepts<DatosTipoImpositivo>("application/json")
            .WithSummary("Actualiza un tipo impositivo.")
            .RequierePermiso(Permisos.EmpresaAjustes);

        g.MapDelete("/impositivos/{impId:guid}", EliminarImpositivoAsync)
            .WithSummary("Elimina un tipo impositivo.")
            .RequierePermiso(Permisos.EmpresaAjustes);

        return rutas;
    }

    /// <summary>Cuerpo para crear o actualizar un tipo de IVA.</summary>
    public sealed record PeticionTipoIva(string? Codigo, string? Nombre, decimal Porcentaje, decimal RecargoEquivalencia, ClaseIva Clase, string? MencionFactura, bool Activo = true)
    {
        /// <summary>Clave de régimen con la que se declara. Null = la de la clase.</summary>
        public string? ClaveRegimen { get; init; }

        /// <summary>Calificación con la que se declara (S1, S2, N1, N2, E1…E6). Null = la de la clase.</summary>
        public string? Calificacion { get; init; }

        internal DatosTipoIva Datos => new(Codigo, Nombre, Porcentaje, RecargoEquivalencia, Clase, MencionFactura) { ClaveRegimen = ClaveRegimen, Calificacion = Calificacion };
    }

    private static async Task<IResult> ListarAsync(IContextoEmpresa contexto, ListarTiposIva caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> CrearAsync(PeticionTipoIva peticion, IContextoEmpresa contexto, CrearTipoIva caso, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(peticion);
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var r = await caso.EjecutarAsync(contexto.EmpresaId.Value, peticion.Datos, ct).ConfigureAwait(false);
        return r.EsCorrecto ? r.ACreado($"/tipos-iva/{r.Valor.Id}") : ResultadosHttp.AProblema(r.Error);
    }

    private static async Task<IResult> AnadirCanariasAsync(IContextoEmpresa contexto, AnadirTiposCanarias caso, CancellationToken ct) =>
        contexto.EmpresaId is { } empresaId
            ? Results.Ok(await caso.EjecutarAsync(empresaId, ct).ConfigureAwait(false))
            : ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));

    private static async Task<IResult> ActualizarAsync(Guid id, [FromBody] JsonElement cuerpo, IRepositorioTiposIva repositorio, IOptions<JsonOptions> json, ActualizarTipoIva caso, CancellationToken ct)
    {
        var fusion = await ActualizacionParcial.FusionarAsync<TipoIvaDto, PeticionTipoIva>(
            ObtenerTipoIvaAsync(repositorio, id, ct), Error.NoEncontrado("tipoiva.no_encontrado", "El tipo de IVA no existe."), cuerpo, json.Value.SerializerOptions).ConfigureAwait(false);
        if (fusion.EsFallo)
        {
            return ResultadosHttp.AProblema(fusion.Error);
        }

        var peticion = fusion.Valor;
        return (await caso.EjecutarAsync(id, peticion.Datos, peticion.Activo, ct).ConfigureAwait(false)).AOk();
    }

    private static async Task<IResult> ListarImpositivosAsync(Guid id, ListarTiposImpositivos caso, CancellationToken ct) =>
        Results.Ok(await caso.EjecutarAsync(id, ct).ConfigureAwait(false));

    private static async Task<IResult> CrearImpositivoAsync(Guid id, DatosTipoImpositivo datos, IContextoEmpresa contexto, CrearTipoImpositivo caso, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(datos);
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var r = await caso.EjecutarAsync(contexto.EmpresaId.Value, id, datos, ct).ConfigureAwait(false);
        return r.EsCorrecto ? r.ACreado($"/tipos-iva/impositivos/{r.Valor.Id}") : ResultadosHttp.AProblema(r.Error);
    }

    private static async Task<IResult> ActualizarImpositivoAsync(Guid impId, [FromBody] JsonElement cuerpo, IRepositorioTiposImpositivos repositorio, IOptions<JsonOptions> json, ActualizarTipoImpositivo caso, CancellationToken ct)
    {
        var fusion = await ActualizacionParcial.FusionarAsync<TipoImpositivoDto, DatosTipoImpositivo>(
            ObtenerImpositivoAsync(repositorio, impId, ct), Error.NoEncontrado("tipoimpositivo.no_encontrado", "El tipo impositivo no existe."), cuerpo, json.Value.SerializerOptions).ConfigureAwait(false);
        return fusion.EsFallo
            ? ResultadosHttp.AProblema(fusion.Error)
            : (await caso.EjecutarAsync(impId, fusion.Valor, ct).ConfigureAwait(false)).AOk();
    }

    private static async Task<TipoIvaDto?> ObtenerTipoIvaAsync(IRepositorioTiposIva repositorio, Guid id, CancellationToken ct)
    {
        var tipo = await repositorio.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        return tipo is null ? null : TipoIvaDto.Desde(tipo);
    }

    private static async Task<TipoImpositivoDto?> ObtenerImpositivoAsync(IRepositorioTiposImpositivos repositorio, Guid id, CancellationToken ct)
    {
        var tipo = await repositorio.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        return tipo is null ? null : TipoImpositivoDto.Desde(tipo);
    }

    private static async Task<IResult> EliminarImpositivoAsync(Guid impId, EliminarTipoImpositivo caso, CancellationToken ct) =>
        (await caso.EjecutarAsync(impId, ct).ConfigureAwait(false)).ASinContenido();

    private static async Task<IResult> ResolverImpositivoAsync(Guid id, ResolverTipoImpositivo caso, DateOnly? fecha, Guid? centroId, LibroIva? libro, IReloj reloj, CancellationToken ct)
    {
        var f = fecha ?? reloj.Hoy;
        var vigente = await caso.EjecutarAsync(id, centroId, f, libro, ct).ConfigureAwait(false);
        return vigente is null
            ? ResultadosHttp.AProblema(Error.NoEncontrado("tipoimpositivo.sin_vigente", "No hay ningún tipo impositivo vigente para esa fecha/centro."))
            : Results.Ok(vigente);
    }
}
