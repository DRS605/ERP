namespace AlxorCore.Nucleo.Aplicacion;

/// <summary>
/// Puerto transversal que aplica la resolución de una aprobación al documento de origen. Lo
/// implementa cada módulo dueño de un tipo de documento (p. ej. Gastos para «Gasto»): al aprobar
/// o rechazar una solicitud, el módulo de Aprobaciones invoca a todos los aplicadores registrados;
/// cada uno actúa solo sobre su <paramref name="tipoDocumento"/> e ignora el resto.
/// </summary>
public interface IAplicadorResolucionAprobacion
{
    /// <summary>
    /// Aplica la decisión (<paramref name="aprobada"/>) al documento indicado. Debe ser idempotente:
    /// si el documento ya no está pendiente, no hace nada.
    /// </summary>
    Task AplicarAsync(Guid empresaId, string tipoDocumento, Guid documentoId, bool aprobada, CancellationToken ct = default);
}
