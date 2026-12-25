using AlxorCore.Compras.Dominio;
using AlxorCore.Nucleo.Comun;

namespace AlxorCore.Compras.Aplicacion;

/// <summary>Lo que un albarán de compra le deja a pagar a otro proveedor por un concepto adicional, suyo o de su pedido: el flete a un transitario, el seguro…</summary>
/// <param name="PedidoId">Null si el concepto es del albarán.</param>
/// <param name="Recepcion">El número del albarán.</param>
/// <param name="Importe">En euros y sin IVA. Negativo si es un descuento.</param>
public sealed record ConceptoDeTercero(AcreedorCargo Acreedor, string Concepto, Guid? PedidoId, Guid AlbaranId, string Recepcion, DateOnly Fecha, Guid? ProveedorId, string Proveedor, decimal Importe);

/// <summary>Los conceptos de los pedidos y los albaranes de compra que factura otro.</summary>
public interface IConsultaConceptosDeTerceros
{
    /// <summary>Los de la mercancía recibida entre esos días.</summary>
    /// <param name="acreedorId">Solo los de ese proveedor. Null = los de todos.</param>
    Task<IReadOnlyList<ConceptoDeTercero>> ListarAsync(Guid empresaId, DateOnly desde, DateOnly hasta, Guid? acreedorId, CancellationToken ct = default);
}

/// <summary>Cuánto le toca a cada recepción de lo que factura otro.</summary>
public static class ConceptosDeTerceros
{
    /// <param name="recepciones">Todas las del pedido: entre ellas se reparte el importe al céntimo.</param>
    public static IEnumerable<ConceptoDeTercero> De(PedidoCompra pedido, IEnumerable<AlbaranCompra> recepciones)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        ArgumentNullException.ThrowIfNull(recepciones);
        var lineas = pedido.Lineas.ToDictionary(l => l.Id);
        var enOrden = recepciones.Where(a => a.Estado != EstadoAlbaranCompra.Anulado).OrderBy(a => a.Fecha).ThenBy(a => a.CreadoEn).ThenBy(a => a.Numero).ToList();
        foreach (var concepto in pedido.Conceptos.Where(c => c is { Destino: DestinoCargo.SoloCoste, AcreedorId: not null }))
        {
            var (exacto, repartido) = (0m, 0m);
            foreach (var recepcion in enOrden)
            {
                exacto += recepcion.Lineas.Sum(l => l.LineaPedidoId is { } id && lineas.TryGetValue(id, out var suya) ? l.Cantidad * suya.DeUnConcepto(concepto) : 0m);
                var importe = pedido.Moneda.AEuros(Redondeo.Dos(exacto)) - repartido;
                repartido += importe;
                if (importe != 0m)
                {
                    yield return new ConceptoDeTercero(new AcreedorCargo(concepto.AcreedorId!.Value, concepto.AcreedorNombre ?? string.Empty), concepto.Concepto, pedido.Id, recepcion.Id, recepcion.NumeroCompleto, recepcion.Fecha,
                        pedido.ProveedorId, pedido.ProveedorTexto, importe);
                }
            }
        }
    }

    /// <summary>Los que son solo del albarán, no de sus pedidos.</summary>
    public static IEnumerable<ConceptoDeTercero> De(AlbaranCompra albaran)
    {
        ArgumentNullException.ThrowIfNull(albaran);
        return albaran.Estado == EstadoAlbaranCompra.Anulado ? []
            : albaran.Conceptos.Where(c => c is { Destino: DestinoCargo.SoloCoste, AcreedorId: not null })
                .Select(c => new ConceptoDeTercero(new AcreedorCargo(c.AcreedorId!.Value, c.AcreedorNombre ?? string.Empty), c.Concepto, null, albaran.Id, albaran.NumeroCompleto, albaran.Fecha, albaran.ProveedorId,
                    albaran.ProveedorTexto, albaran.Moneda.AEuros(Redondeo.Dos(albaran.Lineas.Sum(l => l.Cantidad * l.DeUnConcepto(c))))))
                .Where(c => c.Importe != 0m);
    }
}
