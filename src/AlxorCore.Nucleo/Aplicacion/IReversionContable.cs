namespace AlxorCore.Nucleo.Aplicacion;

/// <summary>
/// Puerto transversal para <b>revertir la contabilización</b> de un documento de origen (gasto,
/// factura…) cuando se anula. Lo implementa el módulo Contabilidad. Si el documento aún no se ha
/// contabilizado (modo Simple, o pendiente en la bandeja del contable) se cancela su pendiente; si ya
/// tiene asiento, se genera un <b>contrasiento</b> (apuntes con debe/haber invertidos). Es idempotente.
/// </summary>
public interface IReversionContable
{
    Task RevertirAsync(Guid empresaId, string origenTipo, Guid origenId, CancellationToken ct = default);

    /// <summary>Igual, pero el contrasiento lleva la fecha del asiento que deshace: para corregir un documento dentro de su periodo, que ha de estar abierto.</summary>
    Task RevertirEnSuFechaAsync(Guid empresaId, string origenTipo, Guid origenId, CancellationToken ct = default);

    /// <summary>Igual, con el contrasiento en el día en que dejó de valer. Si su ejercicio está cerrado, hoy.</summary>
    Task RevertirElDiaAsync(Guid empresaId, string origenTipo, Guid origenId, DateOnly dia, CancellationToken ct = default);

    /// <summary>¿Tiene ya su asiento, y sigue en vigor? Falso si está pendiente, si se anuló o si no se contabiliza.</summary>
    Task<bool> TieneAsientoAsync(Guid empresaId, string origenTipo, Guid origenId, CancellationToken ct = default);
}
