using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;

namespace AlxorCore.Organizacion.Aplicacion.Modelos;

/// <summary>
/// Plazos con los que vence un documento (factura emitida o gasto): si genera vencimiento, los días hasta
/// el primero, cuántos plazos y cada cuántos días, y los días de pago del mes a los que se lleva cada uno.
/// Se resuelven igual en ventas y en compras con <see cref="Resolver"/>, para que la forma de pago y las
/// condiciones del tercero en la empresa signifiquen lo mismo a los dos lados.
/// </summary>
/// <param name="GeneraVencimiento">Si es aplazado; si no, vence al contado en la fecha del documento.</param>
/// <param name="DiasPrimerPlazo">Días desde la fecha del documento hasta el primer vencimiento.</param>
/// <param name="NumeroPlazos">Número de plazos (1 o más).</param>
/// <param name="DiasEntrePlazos">Días entre un plazo y el siguiente.</param>
/// <param name="DiasPago">Días de pago del mes (hasta tres) a los que se lleva cada vencimiento, o null.</param>
/// <param name="FinDeMes">Cada vencimiento pasa al último día de su mes antes de llevarlo a los días de pago.</param>
/// <param name="Tramos">Plazos con días y porcentaje propios de la forma de pago, o null (plazos iguales).</param>
public sealed record PlazosPago(bool GeneraVencimiento, int DiasPrimerPlazo, int NumeroPlazos, int DiasEntrePlazos, IReadOnlyCollection<int>? DiasPago,
    bool FinDeMes = false, IReadOnlyList<TramoVencimiento>? Tramos = null)
{
    /// <summary>Al contado: un único vencimiento en la fecha del documento.</summary>
    public static PlazosPago Contado { get; } = new(false, 0, 1, 0, null);

    /// <summary>
    /// Resuelve los plazos a partir de la forma de pago ya elegida y de las condiciones del tercero en la empresa:
    /// <list type="bullet">
    /// <item>Con forma de pago, sus días, plazos y separación mandan; una forma al contado no se aplaza ni se mueve.</item>
    /// <item>Sin forma de pago, los días de las condiciones (o <paramref name="diasSinForma"/>); tener días de pago ya es aplazar.</item>
    /// <item>Los días de pago del mes de las condiciones mandan sobre el día fijo de la forma de pago.</item>
    /// </list>
    /// </summary>
    /// <param name="forma">Forma de pago del documento (la indicada, la de las condiciones o la habitual), o null.</param>
    /// <param name="condiciones">Condiciones del tercero en la empresa, o null si no tiene.</param>
    /// <param name="diasSinForma">Días hasta el vencimiento cuando no hay forma de pago ni días en las condiciones.</param>
    public static PlazosPago Resolver(FormaPagoDto? forma, CondicionesTerceroEnEmpresa? condiciones, int diasSinForma = 0)
    {
        var dias = forma is not null
            ? (forma.GeneraVencimiento ? Math.Max(0, forma.DiasVencimiento) : 0)
            : (condiciones is { DiasVencimiento: > 0 } ? condiciones.DiasVencimiento : Math.Max(0, diasSinForma));
        IReadOnlyCollection<int>? diasPago = forma is { GeneraVencimiento: false } ? null
            : condiciones is { DiasPago.Count: > 0 } ? condiciones.DiasPago
            : forma?.DiaPagoFijo is { } diaForma ? [diaForma]
            : null;
        var genera = forma?.GeneraVencimiento ?? (dias > 0 || diasPago is { Count: > 0 });
        var tramos = forma is { GeneraVencimiento: true, Tramos.Count: > 0 } ? forma.Tramos : null;
        return new PlazosPago(genera, dias, Math.Max(1, forma?.NumeroPlazos ?? 1), Math.Max(0, forma?.DiasEntrePlazos ?? 0), diasPago,
            forma is { GeneraVencimiento: true, FinDeMes: true }, tramos);
    }

    /// <summary>Fecha del primer vencimiento (la del documento si es al contado).</summary>
    public DateOnly PrimerVencimiento(DateOnly fechaDocumento) =>
        CalendarioVencimientos.FechasConDiasPago(fechaDocumento, GeneraVencimiento, DiasPrimerPlazo, NumeroPlazos, DiasEntrePlazos, DiasPago, FinDeMes, Tramos)[0];

    /// <summary>Fecha del último vencimiento (la del documento si es al contado).</summary>
    public DateOnly UltimoVencimiento(DateOnly fechaDocumento) =>
        CalendarioVencimientos.FechasConDiasPago(fechaDocumento, GeneraVencimiento, DiasPrimerPlazo, NumeroPlazos, DiasEntrePlazos, DiasPago, FinDeMes, Tramos)[^1];

    /// <summary>Reparte <paramref name="total"/> en los vencimientos de estos plazos.</summary>
    public IReadOnlyList<Vencimiento> Calcular(decimal total, DateOnly fechaDocumento) =>
        CalendarioVencimientos.CalcularConDiasPago(total, fechaDocumento, GeneraVencimiento, DiasPrimerPlazo, NumeroPlazos, DiasEntrePlazos, DiasPago, FinDeMes, Tramos);
}
