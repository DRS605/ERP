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
    /// no pertenece a la empresa o no está abierto. Devuelve la imputación, para poder quitarla.
    /// </summary>
    Task<Resultado<Guid>> ImputarMaterialAsync(Guid empresaId, Guid proyectoId, Guid productoId, string? nombreArticulo,
        decimal cantidad, decimal costeUnitario, DateOnly fecha, CancellationToken ct = default);

    /// <summary>
    /// Quita del proyecto una imputación hecha desde otro módulo (al anular el consumo). Falla si el proyecto no está
    /// abierto; si alguien ya la quitó en el proyecto, no hay nada que hacer.
    /// </summary>
    Task<Resultado> RetirarAsync(Guid empresaId, Guid proyectoId, Guid imputacionId, CancellationToken ct = default);

    /// <summary>Los proyectos abiertos, a los que se puede imputar, del más reciente al más antiguo.</summary>
    Task<IReadOnlyList<KeyValuePair<Guid, string>>> AbiertosAsync(Guid empresaId, CancellationToken ct = default);

    /// <summary>Número y nombre de los proyectos pedidos, para enseñarlos en otros módulos.</summary>
    Task<IReadOnlyDictionary<Guid, string>> NombresAsync(Guid empresaId, IReadOnlyCollection<Guid> proyectos, CancellationToken ct = default);
}
