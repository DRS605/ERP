using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Nucleo.Aplicacion;

/// <summary>
/// Puerto para imputar costes a un proyecto desde otros módulos (p. ej. el consumo de material desde
/// Inventario) sin acoplarse al módulo de Proyectos. La implementación vive en Proyectos y, a diferencia
/// de las reservas de stock, <b>no es best-effort</b>: devuelve un <see cref="Resultado"/> para que el
/// origen pueda abortar su operación si el proyecto no existe o está cerrado.
/// </summary>
public interface IImputacionesProyecto
{
    /// <summary>
    /// Imputa material a un proyecto abierto: <paramref name="cantidad"/> de un artículo al
    /// <paramref name="costeUnitario"/> indicado, en la fecha dada. Falla si el proyecto no existe,
    /// no pertenece a la empresa o no está abierto.
    /// </summary>
    Task<Resultado> ImputarMaterialAsync(Guid empresaId, Guid proyectoId, Guid productoId, string? nombreArticulo,
        decimal cantidad, decimal costeUnitario, DateOnly fecha, CancellationToken ct = default);
}
