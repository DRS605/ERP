using AlxorCore.Nucleo.Comun;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>Un vencimiento con su importe y lo que queda pendiente tras repartir lo cobrado.</summary>
public sealed record VencimientoPendiente(int Numero, DateOnly Fecha, decimal Importe, decimal Pendiente);

/// <summary>
/// Reparto de lo cobrado entre los vencimientos de una factura, para saber cuánto queda pendiente en cada plazo y poder envejecer la cartera por la
/// fecha de cada vencimiento. Lo que se cobró de un vencimiento concreto salda ese; el resto, <b>FIFO</b> (cubre antes los más antiguos).
/// </summary>
public static class CarteraMultiplazo
{
    public static IReadOnlyList<VencimientoPendiente> PendientePorVencimiento(
        Guid facturaId, decimal total, DateOnly fechaVencimientoFactura, decimal cobrado,
        IReadOnlyDictionary<Guid, IReadOnlyList<VencimientoFacturaDto>> vencimientos, bool enDivisa = false, PagadoPorPlazo? asignado = null)
    {
        var lista = vencimientos.TryGetValue(facturaId, out var vs) && vs.Count > 0
            ? vs
            : new[] { new VencimientoFacturaDto(1, fechaVencimientoFactura, total) };

        if (enDivisa)
        {
            lista = lista.Select(v => v with { Importe = v.ImporteDivisa ?? total }).ToList();
        }

        // Lo que se ha cobrado de más, o un abono que aún no se ha descontado ni devuelto, queda en negativo en el último: el cliente lo tiene a favor.
        var importes = lista.ToDictionary(v => v.Numero, v => v.Importe);
        return RepartoPlazos.Pendiente(lista.Select(v => new PlazoPendiente(v.Numero, v.Fecha, v.Importe)), cobrado, enDivisa ? asignado?.EnDivisa : asignado?.Euros)
            .Select(p => new VencimientoPendiente(p.Numero, p.Fecha, importes[p.Numero], p.Importe)).ToList();
    }
}
