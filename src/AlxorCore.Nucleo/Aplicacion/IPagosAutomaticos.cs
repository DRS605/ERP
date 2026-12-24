using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Nucleo.Aplicacion;

/// <summary>
/// Puerto para registrar el cobro/pago total de un documento en el acto (formas de pago «ya pagada»).
/// Lo implementa Tesorería; lo consumen Facturación (ventas) y Gastos (compras) al emitir/registrar un
/// documento cuya forma de pago marca el registro automático del pago.
/// </summary>
public interface IPagosAutomaticos
{
    /// <summary>Registra el cobro total de una factura/ticket de venta en la fecha indicada, con el método dado (o «Contado»).</summary>
    Task RegistrarCobroTotalAsync(Guid empresaId, Guid facturaId, decimal importe, DateOnly fecha, string? metodo = null, CancellationToken ct = default);

    /// <summary>Registra lo que se ha cobrado al hacer una venta en el mostrador, cada parte con lo que se ha pagado.</summary>
    /// <param name="turnoCajaId">El de la caja en la que se ha vendido (<see cref="CajaAbierta.TurnoId"/>). Null si la empresa no las lleva.</param>
    /// <returns>Por qué no se ha podido apuntar. O se apuntan todas o ninguna.</returns>
    Task<Resultado> RegistrarCobrosAsync(Guid empresaId, Guid facturaId, IReadOnlyList<(string Metodo, decimal Importe)> cobros, DateOnly fecha, Guid? turnoCajaId = null, CancellationToken ct = default);

    /// <summary>Registra el pago total de un gasto/factura recibida en la fecha indicada, con el método dado (o «Contado»).</summary>
    Task RegistrarPagoTotalAsync(Guid empresaId, Guid gastoId, decimal importe, DateOnly fecha, string? metodo = null, CancellationToken ct = default);
}
