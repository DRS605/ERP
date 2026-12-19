namespace AlxorCore.Nucleo.Aplicacion;

/// <summary>
/// Puerto transversal para pasar los <b>cobros</b> de una factura a la que la sustituye (rectificativa
/// por sustitución). La factura rectificada deja de contar en la cartera; sin este traspaso, lo ya
/// cobrado desaparecería y la rectificativa figuraría pendiente por entero. Lo implementa Tesorería: los
/// movimientos conservan su fecha, importe y método, y pasan a apuntar a la factura nueva.
/// </summary>
public interface IReasignacionCobros
{
    /// <summary>Reasigna los cobros de <paramref name="facturaOrigenId"/> a <paramref name="facturaDestinoId"/>. Devuelve el importe traspasado.</summary>
    Task<decimal> ReasignarCobrosFacturaAsync(Guid empresaId, Guid facturaOrigenId, Guid facturaDestinoId, CancellationToken ct = default);
}
