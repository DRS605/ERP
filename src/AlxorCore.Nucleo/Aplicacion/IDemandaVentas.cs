namespace AlxorCore.Nucleo.Aplicacion;

/// <summary>Cantidad de un artículo, en su unidad base, que se necesita o se espera en un almacén.</summary>
/// <param name="AlmacenId">Null = el documento no dice almacén.</param>
public sealed record DemandaProducto(Guid ProductoId, decimal Cantidad, Guid? AlmacenId = null);

/// <summary>
/// Puerto que expone la demanda de venta pendiente por artículo, para que Compras pueda calcular qué hay
/// que aprovisionar sin acoplarse a Facturación. Lo implementa el módulo de Facturación.
/// </summary>
public interface IDemandaVentas
{
    /// <summary>Pendiente de servir por artículo y almacén, sumando los pedidos de venta confirmados o servidos.</summary>
    Task<IReadOnlyList<DemandaProducto>> PendientePorProductoAsync(Guid empresaId, CancellationToken ct = default);
}
