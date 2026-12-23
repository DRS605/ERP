namespace AlxorCore.Nucleo.Aplicacion;

/// <summary>Lo que hay de un artículo para entregarlo a un cliente: sin lo caducado, lo bloqueado ni lo que está en un almacén que no sirve ventas.</summary>
/// <param name="Libre">En cada almacén, lo que nadie tiene reservado.</param>
/// <param name="Reservado">Lo que tiene reservado cada documento en cada almacén y está de verdad en él.</param>
public sealed record StockDeArticulo(IReadOnlyDictionary<Guid, decimal> Libre, IReadOnlyDictionary<(Guid OrigenId, Guid AlmacenId), decimal> Reservado);

/// <param name="Articulos">Los que salen del almacén. Los demás (servicios, lo que no lleva control de stock ni ha entrado nunca) se entregan sin límite.</param>
/// <param name="Almacenes">Cómo se llaman los almacenes que salen en <paramref name="Articulos"/>.</param>
/// <param name="PorDefecto">El almacén de la empresa del que sale lo que no dice de cuál.</param>
public sealed record StockParaEntregar(IReadOnlyDictionary<Guid, StockDeArticulo> Articulos, IReadOnlyDictionary<Guid, string> Almacenes, Guid? PorDefecto)
{
    /// <summary>Lo que se le puede dar a unos documentos de un artículo: lo que tienen reservado y lo que nadie ha reservado.</summary>
    /// <param name="almacenId">Solo de ese almacén. Null = de todos.</param>
    /// <returns>Null si el artículo no tiene límite.</returns>
    public decimal? HayPara(IReadOnlyCollection<Guid> origenes, Guid productoId, Guid? almacenId)
    {
        ArgumentNullException.ThrowIfNull(origenes);
        return Articulos.TryGetValue(productoId, out var s)
            ? s.Libre.Where(l => almacenId is null || l.Key == almacenId).Sum(l => l.Value)
                + s.Reservado.Where(r => (almacenId is null || r.Key.AlmacenId == almacenId) && origenes.Contains(r.Key.OrigenId)).Sum(r => r.Value)
            : null;
    }
}

/// <summary>Puerto: lo que hay para entregar de muchos artículos a la vez. Lo implementa Inventario y lo usa Facturación para repartirlo entre los pedidos.</summary>
public interface IStockParaEntregar
{
    /// <param name="origenTipo">De qué documentos se quiere saber lo que tienen reservado.</param>
    Task<StockParaEntregar> ObtenerAsync(Guid empresaId, IReadOnlyCollection<Guid> productoIds, string origenTipo, CancellationToken ct = default);
}
