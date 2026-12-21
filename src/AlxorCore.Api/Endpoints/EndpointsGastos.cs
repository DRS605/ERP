using System.Text.Json;
using JsonOptions = Microsoft.AspNetCore.Http.Json.JsonOptions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using AlxorCore.Api.Comun;
using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Consultas;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Api.Endpoints;

/// <summary>Endpoints REST del módulo Gastos.</summary>
public static class EndpointsGastos
{
    public static IEndpointRouteBuilder MapearGastos(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);

        var gastos = rutas.MapGroup("/gastos").WithTags("Gastos");

        gastos.MapGet("", ListarAsync)
            .WithSummary("Lista los gastos de la empresa activa.")
            .RequierePermiso(Permisos.GastoLeer);

        gastos.MapGet("/buscar", BuscarAsync)
            .WithSummary("Busca gastos con filtros (texto, estado, fechas, importe, proveedor, recibo REAGP o autofactura y sin firmar) y paginación.")
            .RequierePermiso(Permisos.GastoLeer);

        gastos.MapGet("/{id:guid}", ObtenerAsync)
            .WithSummary("Obtiene un gasto.")
            .RequierePermiso(Permisos.GastoLeer);

        gastos.MapPost("", RegistrarAsync)
            .WithSummary("Registra un gasto.")
            .RequierePermiso(Permisos.GastoGestionar);

        gastos.MapPut("/{id:guid}", ModificarAsync)
            .WithSummary("Modifica los datos no contables de un gasto (concepto, fecha, proveedor, nº y NIF de su factura, clave de retención). Actualización parcial: lo que no se envía se conserva.")
            .Accepts<ModificarGastoComando>("application/json")
            .RequierePermiso(Permisos.GastoGestionar);

        gastos.MapGet("/{id:guid}/pdf", PdfAsync)
            .WithSummary("Imprime el recibo de compensación del REAGP o la autofactura que la empresa expidió por el gasto (original y duplicado).")
            .RequierePermiso(Permisos.GastoLeer);

        gastos.MapPost("/{id:guid}/firma", FirmarAsync)
            .WithSummary("Anota que el titular firmó el recibo de compensación (o el proveedor aceptó la autofactura). Sin fecha, hoy.")
            .RequierePermiso(Permisos.GastoGestionar);

        gastos.MapDelete("/{id:guid}/firma", QuitarFirmaAsync)
            .WithSummary("Quita la constancia de la firma del recibo o de la aceptación de la autofactura.")
            .RequierePermiso(Permisos.GastoGestionar);

        gastos.MapPost("/{id:guid}/anular", AnularAsync)
            .WithSummary("Anula un gasto (revierte su contabilización; no si tiene pagos).")
            .RequierePermiso(Permisos.GastoGestionar);

        gastos.MapDelete("/{id:guid}", EliminarAsync)
            .WithSummary("Elimina un gasto anulado o pendiente de aprobación (sin pagos).")
            .RequierePermiso(Permisos.GastoGestionar);

        return rutas;
    }

    private static async Task<IResult> ModificarAsync(Guid id, [FromBody] JsonElement cuerpo, ObtenerGasto obtener, IOptions<JsonOptions> json, IContextoEmpresa contexto, ModificarGasto caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        // Actualización parcial: una pantalla que no envía el nº de factura o la clave no los borra.
        var fusion = await ActualizacionParcial.FusionarAsync<GastoDto, ModificarGastoComando>(obtener.EjecutarAsync(id, ct), cuerpo, json.Value.SerializerOptions).ConfigureAwait(false);
        if (fusion.EsFallo)
        {
            return ResultadosHttp.AProblema(fusion.Error);
        }

        return (await caso.EjecutarAsync(contexto.EmpresaId.Value, id, fusion.Valor, ct).ConfigureAwait(false)).AOk();
    }

    /// <summary>Cuerpo para anotar la firma: la fecha en que firmó el titular (vacía = hoy).</summary>
    public sealed record PeticionFirma(DateOnly? Fecha = null);

    private static async Task<IResult> PdfAsync(Guid id, IContextoEmpresa contexto, ImpresoDocumentoCompra caso, CancellationToken ct)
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

    private static async Task<IResult> FirmarAsync(Guid id, PeticionFirma? peticion, IContextoEmpresa contexto, FirmaDocumentoGasto caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        return (await caso.FirmarAsync(contexto.EmpresaId.Value, id, peticion?.Fecha, ct).ConfigureAwait(false)).AOk();
    }

    private static async Task<IResult> QuitarFirmaAsync(Guid id, IContextoEmpresa contexto, FirmaDocumentoGasto caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        return (await caso.QuitarAsync(contexto.EmpresaId.Value, id, ct).ConfigureAwait(false)).AOk();
    }

    private static async Task<IResult> AnularAsync(Guid id, IContextoEmpresa contexto, AnularGasto caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        return (await caso.EjecutarAsync(contexto.EmpresaId.Value, id, ct).ConfigureAwait(false)).AOk();
    }

    private static async Task<IResult> EliminarAsync(Guid id, IContextoEmpresa contexto, EliminarGasto caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var r = await caso.EjecutarAsync(contexto.EmpresaId.Value, id, ct).ConfigureAwait(false);
        return r.EsCorrecto ? Results.NoContent() : ResultadosHttp.AProblema(r.Error);
    }

    private static async Task<IResult> ListarAsync(IContextoEmpresa contexto, ListarGastos caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> BuscarAsync(IContextoEmpresa contexto, BuscarGastos caso,
        string? texto, string? estado, DateOnly? desde, DateOnly? hasta, decimal? importeMin, decimal? importeMax, Guid? proveedorId,
        string? documento, bool? sinFirmar, int? pagina, int? tamanoPagina, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var filtro = new FiltroGastos(texto, estado, desde, hasta, importeMin, importeMax, proveedorId, documento, sinFirmar);
        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, filtro, Paginacion.Normalizar(pagina, tamanoPagina), ct).ConfigureAwait(false));
    }

    private static async Task<IResult> ObtenerAsync(Guid id, ObtenerGasto caso, CancellationToken ct) =>
        (await caso.EjecutarAsync(id, ct).ConfigureAwait(false)).AOk();

    private static async Task<IResult> RegistrarAsync(RegistrarGastoComando comando, IContextoEmpresa contexto, System.Security.Claims.ClaimsPrincipal usuario,
        AlxorCore.Organizacion.Aplicacion.CasosDeUso.IConsultaVisibilidad visibilidad, RegistrarGasto caso, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(comando);
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        // Si se elige explícitamente una actividad, el usuario debe tener acceso a ella (área Compras).
        var acceso = await AccesoActividad.ValidarAsync(usuario, visibilidad, AlxorCore.Organizacion.Dominio.AreaVisibilidad.Compras, comando.ActividadNegocioId, ct).ConfigureAwait(false);
        if (acceso is not null)
        {
            return ResultadosHttp.AProblema(acceso);
        }

        // El usuario que registra es el solicitante: si el gasto supera el umbral, quedará pendiente de
        // aprobación y no podrá aprobárselo él mismo (segregación de funciones).
        var solicitante = usuario.ObtenerUsuarioId() ?? Guid.Empty;
        var resultado = await caso.EjecutarAsync(contexto.EmpresaId.Value, comando, solicitante, ct).ConfigureAwait(false);
        return resultado.EsCorrecto ? resultado.ACreado($"/gastos/{resultado.Valor.Id}") : ResultadosHttp.AProblema(resultado.Error);
    }
}
