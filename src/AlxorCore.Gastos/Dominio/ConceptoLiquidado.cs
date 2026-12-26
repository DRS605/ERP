using AlxorCore.Nucleo.Comun;

namespace AlxorCore.Gastos.Dominio;

/// <summary>De qué documento es un concepto con acreedor.</summary>
public enum OrigenConceptoAcreedor
{
    /// <summary>Una factura emitida.</summary>
    Factura = 1,

    /// <summary>Un albarán de venta sin facturar.</summary>
    Albaran = 2,

    /// <summary>Un albarán de compra.</summary>
    Recepcion = 3,

    /// <summary>Una declaración de importación que ha pagado el representante aduanero.</summary>
    Dua = 4,
}

/// <summary>Un concepto adicional de una venta o de una compra que liquida una línea de la factura de su acreedor: el porte de un albarán, el seguro de una recepción…</summary>
/// <param name="Previsto">En euros y sin IVA: lo que quedaba por pagar de él al liquidarlo. La factura puede traer otro importe.</param>
/// <param name="En">Cuándo se liquidó.</param>
public sealed record ConceptoLiquidado(OrigenConceptoAcreedor Origen, Guid DocumentoId, string Documento, DateOnly Fecha, string Concepto, DestinoCargo Destino, decimal Previsto, DateTimeOffset En)
{
    /// <summary>De una factura emitida, los albaranes que factura: si se anula y se hace otra, el concepto sigue liquidado.</summary>
    public IReadOnlyList<Guid> Albaranes { get; init; } = [];
}
