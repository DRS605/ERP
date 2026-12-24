using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Api.Comun;

/// <summary>Implementa <see cref="IEjecutorAislado"/> con un ámbito de servicios nuevo en cada ejecución.</summary>
public sealed class EjecutorAislado : IEjecutorAislado
{
    private readonly IServiceScopeFactory _ambitos;
    private readonly ILogger<EjecutorAislado> _log;

    public EjecutorAislado(IServiceScopeFactory ambitos, ILogger<EjecutorAislado> log)
    {
        _ambitos = ambitos;
        _log = log;
    }

    public async Task<Resultado<T>> EjecutarAsync<TCaso, T>(Guid empresaId, Func<TCaso, Task<Resultado<T>>> accion)
        where TCaso : notnull
    {
        ArgumentNullException.ThrowIfNull(accion);
        try
        {
            await using var ambito = _ambitos.CreateAsyncScope();
            await ambito.ServiceProvider.FijarEmpresaAsync(empresaId).ConfigureAwait(false);
            return await accion(ambito.ServiceProvider.GetRequiredService<TCaso>()).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // Un fallo en un documento no puede dejar sin hacer los demás.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            _log.LogError(ex, "Fallo inesperado en {Caso} de la empresa {EmpresaId}.", typeof(TCaso).Name, empresaId);
            return Resultado.Fallo<T>(new Error("proceso.error", "Error interno. Antes de repetir la operación, comprueba si el documento se ha creado."));
        }
    }
}
