using AlxorCore.Nucleo.Comun;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>Un vencimiento con su importe y lo que queda pendiente tras repartir lo cobrado.</summary>
public sealed record VencimientoPendiente(int Numero, DateOnly Fecha, decimal Importe, decimal Pendiente);

/// <summary>
/// Reparto de lo cobrado entre los vencimientos de una factura. El cobro se registra contra la factura
/// entera (Tesorería); aquí se imputa <b>FIFO</b> (cubre antes los vencimientos más antiguos) para saber
/// cuánto queda pendiente en cada plazo y poder envejecer la cartera por la fecha de cada vencimiento.
/// </summary>
public static class CarteraMultiplazo
{
    public static IReadOnlyList<VencimientoPendiente> PendientePorVencimiento(
        Guid facturaId, decimal total, DateOnly fechaVencimientoFactura, decimal cobrado,
        IReadOnlyDictionary<Guid, IReadOnlyList<VencimientoFacturaDto>> vencimientos)
    {
        var lista = vencimientos.TryGetValue(facturaId, out var vs) && vs.Count > 0
            ? vs
            : new[] { new VencimientoFacturaDto(1, fechaVencimientoFactura, total) };

        var resultado = new List<VencimientoPendiente>(lista.Count);
        var restante = cobrado;
        foreach (var v in lista.OrderBy(v => v.Fecha).ThenBy(v => v.Numero))
        {
            var aplicado = Math.Max(0m, Math.Min(restante, v.Importe));
            restante -= aplicado;
            resultado.Add(new VencimientoPendiente(v.Numero, v.Fecha, v.Importe, Redondeo.Dos(v.Importe - aplicado)));
        }

        return resultado;
    }
}
