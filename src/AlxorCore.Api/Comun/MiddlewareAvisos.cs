using System.Text.Json;
using AlxorCore.Nucleo.Aplicacion;

namespace AlxorCore.Api.Comun;

/// <summary>
/// Devuelve los avisos de la operación (<see cref="IAvisosPeticion"/>) en la cabecera <see cref="Cabecera"/>
/// de las respuestas correctas: una lista JSON codificada como URI (las cabeceras solo admiten ASCII). Las
/// interfaces la leen en su cliente HTTP y la muestran, sea cual sea el documento que se ha guardado. Son para la empresa: en el
/// portal de sus clientes no salen.
/// </summary>
public sealed class MiddlewareAvisos
{
    public const string Cabecera = "X-Avisos";

    private readonly RequestDelegate _siguiente;

    public MiddlewareAvisos(RequestDelegate siguiente) => _siguiente = siguiente;

    public Task InvokeAsync(HttpContext contexto)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        if (!contexto.Request.Path.StartsWithSegments("/portal", StringComparison.OrdinalIgnoreCase) && contexto.RequestServices.GetService<IAvisosPeticion>() is { } avisos)
        {
            contexto.Response.OnStarting(() =>
            {
                if (avisos.Avisos.Count > 0 && contexto.Response.StatusCode is >= 200 and < 300)
                {
                    contexto.Response.Headers[Cabecera] = Uri.EscapeDataString(JsonSerializer.Serialize(avisos.Avisos));
                }

                return Task.CompletedTask;
            });
        }

        return _siguiente(contexto);
    }
}
