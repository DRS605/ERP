namespace AlxorCore.Nucleo.Aplicacion;

/// <summary>
/// Unidad de trabajo: confirma de forma atómica todos los cambios acumulados en el contexto
/// de persistencia y publica los eventos de dominio dentro de la misma transacción, de modo
/// que negocio y auditoría queden siempre consistentes.
/// </summary>
public interface IUnidadDeTrabajo
{
    /// <summary>Persiste los cambios pendientes y devuelve el número de filas afectadas.</summary>
    Task<int> GuardarCambiosAsync(CancellationToken ct = default);

    /// <summary>
    /// Espera a que nadie más tenga esa clave (<see cref="Turnos"/>) y se la queda hasta que se guarde o termine la petición. Se pide antes
    /// de leer aquello de lo que depende lo que se va a guardar —el último número, si el código ya existe—: así dos peticiones a la vez no
    /// deciden lo mismo.
    /// </summary>
    Task BloquearAsync(string clave, CancellationToken ct = default);
}
