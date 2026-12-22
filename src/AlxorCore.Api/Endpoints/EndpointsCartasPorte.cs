using System.Text.Json;
using JsonOptions = Microsoft.AspNetCore.Http.Json.JsonOptions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using AlxorCore.Api.Comun;
using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Api.Endpoints;

/// <summary>Endpoints REST de las cartas de porte (documento de control del transporte de mercancías).</summary>
public static class EndpointsCartasPorte
{
    public static IEndpointRouteBuilder MapearCartasPorte(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);

        var g = rutas.MapGroup("/cartas-porte").WithTags("Cartas de porte");

        g.MapGet("", ListarAsync)
            .WithSummary("Lista las cartas de porte de la empresa activa.")
            .RequierePermiso(Permisos.FacturaLeer);

        g.MapGet("/{id:guid}", ObtenerAsync)
            .WithSummary("Obtiene una carta de porte.")
            .RequierePermiso(Permisos.FacturaLeer);

        g.MapGet("/{id:guid}/pdf", PdfAsync)
            .WithSummary("Genera el PDF de la carta de porte.")
            .RequierePermiso(Permisos.FacturaLeer);

        g.MapGet("/albaranes", AlbaranesAsync)
            .WithSummary("Albaranes de venta desde una fecha (por defecto, los del último mes) con los que no se ha hecho carta de porte.")
            .RequierePermiso(Permisos.FacturaLeer);

        g.MapGet("/propuesta", PropuestaAsync)
            .WithSummary("La carta de porte que sale de un albarán, sin guardarla: destinatario, transporte y mercancía con bultos, peso, volumen, lotes y ADR.")
            .RequierePermiso(Permisos.FacturaLeer);

        g.MapPost("/calcular", CalcularAsync)
            .WithSummary("Bultos, peso, volumen y mercancía peligrosa de unas cantidades de artículos, como líneas de carta de porte.")
            .RequierePermiso(Permisos.FacturaLeer);

        g.MapPost("", CrearAsync)
            .WithSummary("Crea una carta de porte: cargador = empresa; destinatario = cliente o datos escritos; transportista, vehículo, remolque y conductor de su ficha o escritos. Con albaranId, lo que no se indica sale del albarán.")
            .RequierePermiso(Permisos.FacturaCrear);

        g.MapPut("/{id:guid}", ActualizarAsync)
            .WithSummary("Corrige una carta de porte emitida (actualización parcial: lo que no se envía se conserva).")
            .RequierePermiso(Permisos.FacturaCrear);

        g.MapPost("/{id:guid}/anular", AnularAsync)
            .WithSummary("Anula una carta de porte con su motivo (conserva el número).")
            .RequierePermiso(Permisos.FacturaCrear);

        return rutas;
    }

    private static async Task<IResult> ListarAsync(IContextoEmpresa contexto, ListarCartasPorte caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> AlbaranesAsync([FromQuery] DateOnly? desde, IContextoEmpresa contexto, IConsultaCartasPorte consulta, IReloj reloj, CancellationToken ct) =>
        contexto.EmpresaId is { } empresaId
            ? Results.Ok(await consulta.AlbaranesSinCartaAsync(empresaId, desde ?? reloj.Hoy.AddMonths(-1), ct).ConfigureAwait(false))
            : ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));

    private static async Task<IResult> PropuestaAsync([FromQuery] Guid albaranId, IContextoEmpresa contexto, ProponerCartaPorte caso, CancellationToken ct) =>
        contexto.EmpresaId is { } empresaId
            ? (await caso.EjecutarAsync(empresaId, albaranId, ct).ConfigureAwait(false)).AOk()
            : ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));

    /// <summary>Lo que se va a transportar de cada artículo, en su unidad base.</summary>
    private sealed record PeticionCalculo(IReadOnlyList<LineaExpedicion>? Lineas);

    private static async Task<IResult> CalcularAsync(PeticionCalculo peticion, LineasCartaPorte lineas, CancellationToken ct) =>
        peticion.Lineas is { Count: > 500 } || peticion.Lineas?.Any(l => l.Cantidad is < 0 or >= 100_000_000m) == true
            ? ResultadosHttp.AProblema(Error.Validacion("cartaporte.calculo_no_valido", "Las cantidades no son válidas o hay más de 500 líneas."))
            : Results.Ok(await lineas.CalcularAsync(peticion.Lineas ?? [], ct).ConfigureAwait(false));

    private static async Task<IResult> ObtenerAsync(Guid id, ObtenerCartaPorte caso, CancellationToken ct) =>
        (await caso.EjecutarAsync(id, ct).ConfigureAwait(false)).AOk();

    private static async Task<IResult> CrearAsync(CrearCartaPorteComando comando, IContextoEmpresa contexto, CrearCartaPorte caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var r = await caso.EjecutarAsync(contexto.EmpresaId.Value, comando, ct).ConfigureAwait(false);
        return r.EsCorrecto ? r.ACreado($"/cartas-porte/{r.Valor.Id}") : ResultadosHttp.AProblema(r.Error);
    }

    private static async Task<IResult> ActualizarAsync(Guid id, [FromBody] JsonElement cuerpo, ObtenerCartaPorte obtener, IOptions<JsonOptions> json,
        IContextoEmpresa contexto, ActualizarCartaPorte caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        // Actualización parcial: lo que la pantalla no envía (p. ej. las mercancías) no se borra.
        var fusion = await ActualizacionParcial.FusionarAsync<CartaPorteDto, CrearCartaPorteComando>(obtener.EjecutarAsync(id, ct), cuerpo, json.Value.SerializerOptions)
            .ConfigureAwait(false);
        if (fusion.EsFallo)
        {
            return ResultadosHttp.AProblema(fusion.Error);
        }

        return (await caso.EjecutarAsync(contexto.EmpresaId.Value, id, fusion.Valor, ct).ConfigureAwait(false)).AOk();
    }

    private static async Task<IResult> AnularAsync(Guid id, AnularCartaPorteComando comando, IContextoEmpresa contexto, AnularCartaPorte caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        return (await caso.EjecutarAsync(contexto.EmpresaId.Value, id, comando, ct).ConfigureAwait(false)).AOk();
    }

    private static async Task<IResult> PdfAsync(Guid id, IContextoEmpresa contexto, GenerarPdfCartaPorte caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var r = await caso.EjecutarAsync(contexto.EmpresaId.Value, id, ct).ConfigureAwait(false);
        return r.EsCorrecto
            ? Results.File(r.Valor.Contenido, "application/pdf", r.Valor.NombreArchivo)
            : ResultadosHttp.AProblema(r.Error);
    }
}
