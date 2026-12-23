using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Nucleo.Aplicacion;

/// <summary>
/// Ejecuta un caso de uso con sus propios servicios y su propia conexión, aparte de los de la petición. Para los procesos que hacen muchos documentos
/// seguidos: si uno falla se deshace entero, sin dejar nada a medias ni bloqueado para los demás. Lo implementa el host.
/// </summary>
public interface IEjecutorAislado
{
    /// <returns>Lo que devuelva <paramref name="accion"/>. Un error inesperado se registra y se devuelve como fallo.</returns>
    Task<Resultado<T>> EjecutarAsync<TCaso, T>(Guid empresaId, Func<TCaso, Task<Resultado<T>>> accion)
        where TCaso : notnull;
}
