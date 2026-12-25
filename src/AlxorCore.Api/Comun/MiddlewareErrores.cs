using AlxorCore.Documentos.Aplicacion;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace AlxorCore.Api.Comun;

/// <summary>
/// Convierte lo que nadie ha previsto en una respuesta que se entiende: lo que dos personas han guardado a la vez (409), que la base de datos
/// no contesta (503), que el correo no ha salido (502) y lo demás (500), con la referencia con la que se encuentra en el registro.
/// </summary>
public sealed class MiddlewareErrores
{
    private readonly RequestDelegate _siguiente;
    private readonly ILogger<MiddlewareErrores> _log;

    public MiddlewareErrores(RequestDelegate siguiente, ILogger<MiddlewareErrores> log)
    {
        _siguiente = siguiente;
        _log = log;
    }

    public async Task InvokeAsync(HttpContext contexto)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        try
        {
            await _siguiente(contexto).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (contexto.RequestAborted.IsCancellationRequested)
        {
            // Quien lo pidió ya no está: no hay a quién contestar.
        }
#pragma warning disable CA1031 // Es el último sitio en el que se puede contestar algo.
        catch (Exception ex) when (!contexto.Response.HasStarted)
#pragma warning restore CA1031
        {
            var (estado, codigo, mensaje) = Explicar(ex, contexto.TraceIdentifier);
            if (estado >= StatusCodes.Status500InternalServerError)
            {
                _log.LogError(ex, "Fallo en {Metodo} {Ruta}. Referencia {Referencia}.", contexto.Request.Method, contexto.Request.Path, contexto.TraceIdentifier);
            }
            else
            {
                _log.LogWarning(ex, "{Metodo} {Ruta} rechazada: {Mensaje}", contexto.Request.Method, contexto.Request.Path, mensaje);
            }

            contexto.Response.StatusCode = estado;
            await contexto.Response.WriteAsJsonAsync(new ProblemDetails { Status = estado, Title = mensaje, Extensions = { ["codigo"] = codigo, ["referencia"] = contexto.TraceIdentifier } },
                options: null, "application/problem+json", contexto.RequestAborted).ConfigureAwait(false);
        }
    }

    /// <summary>El estado, el código y lo que se dice de un fallo.</summary>
    public static (int Estado, string Codigo, string Mensaje) Explicar(Exception ex, string referencia)
    {
        for (var e = ex; e is not null; e = e.InnerException)
        {
            switch (e)
            {
                case BadHttpRequestException peticion:
                    return (peticion.StatusCode, "peticion.no_valida", "Los datos enviados no son válidos: falta alguno o su formato es incorrecto.");
                case PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } repetido:
                    return (StatusCodes.Status409Conflict, "registro.repetido", Repetido(repetido.ConstraintName ?? ""));
                case PostgresException { SqlState: PostgresErrorCodes.ForeignKeyViolation }:
                    return (StatusCodes.Status409Conflict, "registro.relacionado", "Otro usuario ha modificado o eliminado un registro relacionado. Ábrelo de nuevo e inténtalo otra vez.");
                case PostgresException { SqlState: PostgresErrorCodes.DeadlockDetected or PostgresErrorCodes.SerializationFailure }:
                case DbUpdateConcurrencyException:
                    return (StatusCodes.Status409Conflict, "registro.a_la_vez", "Otra persona lo estaba cambiando a la vez. Vuelve a abrirlo e inténtalo de nuevo.");
                case NpgsqlException and not PostgresException:
                case PostgresException { SqlState: PostgresErrorCodes.TooManyConnections or PostgresErrorCodes.AdminShutdown or PostgresErrorCodes.CannotConnectNow }:
                    return (StatusCodes.Status503ServiceUnavailable, "servidor.ocupado", "La base de datos no contesta. Espera un momento y vuelve a intentarlo.");
                case System.Net.Mail.SmtpException:
                    return (StatusCodes.Status502BadGateway, CompositorCorreo.NoEnviado.Codigo, CompositorCorreo.NoEnviado.Mensaje);
                default:
                    break;
            }
        }

        return (StatusCodes.Status500InternalServerError, "servidor.error", $"No se ha podido completar la operación por un error interno. Si se repite, facilita esta referencia al administrador: {referencia}.");
    }

    // El nombre del índice dice qué se ha repetido.
    private static string Repetido(string indice) =>
        indice.Contains("numero", StringComparison.Ordinal) || indice.Contains("serie", StringComparison.Ordinal) ? "Otra persona acaba de usar ese número. Vuelve a guardar."
        : indice.Contains("codigo", StringComparison.Ordinal) ? "Otro usuario acaba de usar ese código. Indica otro."
        : indice.Contains("nombre", StringComparison.Ordinal) ? "Otro usuario acaba de guardar un registro con ese nombre. Indica otro."
        : "Otra persona acaba de guardar lo mismo. Vuelve a abrirlo antes de repetirlo.";
}
