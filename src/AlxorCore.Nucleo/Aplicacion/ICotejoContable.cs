namespace AlxorCore.Nucleo.Aplicacion;

/// <summary>
/// Puerto para cotejar los albaranes con la contabilidad: el saldo de su cuenta de facturas pendientes (4009 en compras, 4309 en ventas) y cuáles tienen su asiento.
/// Lo implementa el módulo Contabilidad.
/// </summary>
public interface ICotejoContable
{
    /// <param name="origenTipo">La clase de albarán: <see cref="OrigenesContabilizacion.AlbaranCompra"/> o <see cref="OrigenesContabilizacion.AlbaranVenta"/>.</param>
    /// <param name="documentos">Con qué identificador se ha contabilizado cada uno.</param>
    /// <returns>Null si la empresa no contabiliza los albaranes.</returns>
    Task<SaldoPorFacturar?> ObtenerAsync(Guid empresaId, string origenTipo, IReadOnlyCollection<Guid> documentos, DateOnly hasta, CancellationToken ct = default);
}

/// <param name="Cuenta">La cuenta de facturas pendientes de recibir o de emitir.</param>
/// <param name="Saldo">El que tiene ese día, por lo que se debe o se ha de cobrar.</param>
/// <param name="PorRegularizar">De ese saldo, lo que quitarán las facturas registradas que aún no tienen asiento.</param>
/// <param name="Contabilizados">De los documentos consultados, los que tienen asiento en vigor.</param>
public sealed record SaldoPorFacturar(string Cuenta, decimal Saldo, decimal PorRegularizar, IReadOnlySet<Guid> Contabilizados);
