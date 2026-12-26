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
    /// La remesa de adeudos sin cobrar o el efecto en cartera con algún vencimiento de la factura: «la remesa de adeudos nº 3»,
    /// «el pagaré nº 8200123». Null si no tiene: mientras se puede cobrar así, la factura no se debe anular.
    /// </summary>
    Task<string?> CobroEnCursoAsync(Guid empresaId, Guid facturaId, CancellationToken ct = default);

    /// <summary>
    /// La remesa de pagos sin pagar o el efecto emitido con algún vencimiento de la factura de compra, o con ella misma si es un abono. Null si no
    /// tiene: mientras se puede pagar así, no se debe anular ni cambiar su importe.
    /// </summary>
    Task<string?> PagoEnCursoAsync(Guid empresaId, Guid gastoId, CancellationToken ct = default) => Task.FromResult<string?>(null);

    /// <summary>
    /// Qué vencimientos de la factura, por su número, van en una remesa o en un efecto: los que se pueden cargar y los que ya se cargaron y no se
    /// han devuelto. Su fecha y su importe son los del recibo o los del efecto, así que no pueden cambiar.
    /// </summary>
    Task<IReadOnlyCollection<int>> PlazosEnRemesaAsync(Guid empresaId, Guid facturaId, CancellationToken ct = default);
}
