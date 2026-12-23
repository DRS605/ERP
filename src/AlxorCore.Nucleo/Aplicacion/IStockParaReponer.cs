namespace AlxorCore.Nucleo.Aplicacion;

/// <summary>Lo que hay de un artículo en un almacén, en su unidad base.</summary>
/// <param name="NoServible">Lo que hay en lotes caducados o a los que les queda menos vida de la que se exige al servir.</param>
/// <param name="Reservado">Lo reservado a mano. Lo de los pedidos de venta no: ya sale en <see cref="IDemandaVentas"/>.</param>
/// <param name="Consumo">Lo que ha salido en el periodo por ventas, consumos y otras salidas, menos lo devuelto.</param>
/// <param name="Traspasado">Lo que en el periodo se ha llevado a otros almacenes, menos lo que se ha traído de ellos (cero como poco).</param>
public sealed record StockAlmacen(Guid ProductoId, Guid AlmacenId, decimal Fisico, decimal NoServible, decimal Reservado, decimal Consumo, decimal Traspasado);

/// <summary>Lo que va a llegar a un almacén con un traspaso, en su unidad base.</summary>
/// <param name="AlmacenTransitoId">Dónde está mientras viaja: ahí sigue contando como existencias. Null = aún no ha salido, es un borrador.</param>
public sealed record StockEnTraspaso(Guid ProductoId, Guid AlmacenDestinoId, Guid? AlmacenTransitoId, decimal Cantidad);

/// <summary>Los niveles de un artículo que mandan hoy en un almacén o, sin él, en toda la empresa.</summary>
/// <param name="PuntoPedido">Null = se calcula con el consumo.</param>
/// <param name="PlazoEntregaDias">Null = el de la ficha del artículo.</param>
/// <param name="AlmacenOrigenId">Se repone con un traspaso desde ese almacén. Null = comprando.</param>
/// <param name="ProveedorId">A quién se compra. Null = al habitual.</param>
public sealed record NivelVigente(Guid ProductoId, Guid? AlmacenId, decimal Minimo, decimal Maximo, decimal StockSeguridad, decimal? PuntoPedido, int? PlazoEntregaDias, decimal Multiplo,
    Guid? AlmacenOrigenId, Guid? ProveedorId);

/// <summary>Las existencias de la empresa y sus niveles de hoy.</summary>
/// <param name="Almacenes">El nombre de cada uno, también de los de baja.</param>
/// <param name="AlmacenPorDefecto">El que se usa cuando un documento no dice almacén. Null si no hay ninguno.</param>
public sealed record StockParaReponer(IReadOnlyDictionary<Guid, string> Almacenes, Guid? AlmacenPorDefecto, IReadOnlyList<StockAlmacen> Stock, IReadOnlyList<NivelVigente> Niveles)
{
    /// <summary>Lo que está de camino entre almacenes y lo de los traspasos en borrador.</summary>
    public IReadOnlyList<StockEnTraspaso> Traspasos { get; init; } = [];
}

/// <summary>Puerto que da a Compras las existencias con las que calcula qué hay que reponer. Lo implementa el módulo de Inventario.</summary>
public interface IStockParaReponer
{
    /// <param name="diasConsumo">Cuántos días hacia atrás se mira lo que ha salido.</param>
    Task<StockParaReponer> LeerAsync(Guid empresaId, DateOnly hoy, int diasConsumo, CancellationToken ct = default);
}
