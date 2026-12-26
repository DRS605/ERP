namespace AlxorCore.Nucleo.Aplicacion;

/// <summary>
/// Puerto transversal de solo lectura para saber cuánto se ha <b>pagado/cobrado</b> de un documento
/// (gasto o factura) en Tesorería, sin que los módulos de Gastos/Facturación dependan de Tesorería. Lo
/// implementa el módulo Tesorería sobre sus movimientos. Se usa, por ejemplo, para impedir anular o
/// eliminar un gasto que ya tiene pagos registrados.
/// </summary>
public interface IConsultaPagosDocumento
{
    /// <summary>Importe total pagado de un gasto (0 si no tiene pagos).</summary>
    Task<decimal> TotalPagadoGastoAsync(Guid empresaId, Guid gastoId, CancellationToken ct = default);

    /// <summary>Importe total cobrado de una factura o ticket de venta (0 si no tiene cobros).</summary>
    Task<decimal> TotalCobradoFacturaAsync(Guid empresaId, Guid facturaId, CancellationToken ct = default);

    /// <summary>
    /// Número de la remesa de adeudos aún sin cobrar en la que va algún vencimiento de la factura (null si
    /// no va en ninguna): mientras el banco puede cargarla, la factura no se debe anular.
    /// </summary>
    Task<int?> RemesaPendienteFacturaAsync(Guid empresaId, Guid facturaId, CancellationToken ct = default);

    /// <summary>
    /// Número de la remesa de pagos sin pagar en la que va algún vencimiento de la factura de compra, o ella misma si es un abono. Null si no va en
    /// ninguna: mientras el banco puede pagarla, no se debe anular ni cambiar su importe.
    /// </summary>
    Task<int?> RemesaPendienteGastoAsync(Guid empresaId, Guid gastoId, CancellationToken ct = default) => Task.FromResult<int?>(null);

    /// <summary>
    /// Qué vencimientos de la factura, por su número, van en una remesa: los que el banco puede cargar y los que ya cargó y no se han
    /// devuelto. Su fecha y su importe son los del recibo, así que no pueden cambiar.
    /// </summary>
    Task<IReadOnlyCollection<int>> PlazosEnRemesaAsync(Guid empresaId, Guid facturaId, CancellationToken ct = default);
}
