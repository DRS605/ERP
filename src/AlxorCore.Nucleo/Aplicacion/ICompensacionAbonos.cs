namespace AlxorCore.Nucleo.Aplicacion;

/// <summary>
/// Puerto con el que una rectificativa por diferencias descuenta lo que le quita al cliente de lo que aún debe de las facturas que corrige: ninguna de las dos
/// se queda pendiente por eso. Lo implementa Tesorería. Lo que ya estaba pagado, o va en una remesa, se queda a favor del cliente.
/// </summary>
public interface ICompensacionAbonos
{
    /// <param name="corregidas">Las facturas con lo que se le quita a cada una. Si alguna ya estaba pagada, su parte se descuenta de lo que falte de las otras.</param>
    /// <returns>Lo descontado, en la moneda de las facturas.</returns>
    Task<decimal> DescontarAbonoAsync(Guid empresaId, Guid abonoId, IReadOnlyList<ParteDeAbono> corregidas, CancellationToken ct = default);

    /// <summary>
    /// Deja las cuentas de una rectificativa por impago como dice la ley: el IVA que se recupera deja de deberse en las facturas y la base se sigue debiendo en
    /// ellas, así que en la rectificativa no queda nada a favor del cliente. Si vuelve a repercutirlo, lo que queda por cobrar en ella es solo el IVA.
    /// </summary>
    /// <param name="cuotas">El impuesto que recupera de cada factura: en negativo si lo vuelve a repercutir.</param>
    Task ApuntarImpagoAsync(Guid empresaId, Guid rectificativaId, IReadOnlyList<ParteDeAbono> cuotas, CancellationToken ct = default);
}

/// <summary>Lo que un abono le quita a una de las facturas que corrige, en positivo y en su moneda.</summary>
public sealed record ParteDeAbono(Guid FacturaId, decimal Importe);
