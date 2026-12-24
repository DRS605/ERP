namespace AlxorCore.Nucleo.Aplicacion;

/// <summary>Algo que conviene terminar antes de cerrar un periodo.</summary>
/// <param name="Que">En plural: «Albaranes de venta por facturar».</param>
/// <param name="Ruta">La pantalla en la que se ven, dentro de la aplicación.</param>
public sealed record PendienteDePeriodo(string Que, int Cuantos, string Ruta);

/// <summary>Lo que cada módulo tiene a medias en un periodo. Lo pregunta la pantalla de cierre: no lo impide, lo recuerda.</summary>
public interface IPendientesDePeriodo
{
    /// <summary>Lo que hay a medias con fecha de ese día o anterior. Lo que no hay no se devuelve o va a cero.</summary>
    Task<IReadOnlyList<PendienteDePeriodo>> HastaAsync(Guid empresaId, DateOnly hasta, CancellationToken ct = default);
}
