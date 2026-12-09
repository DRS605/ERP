namespace AlxorCore.Nucleo.Aplicacion;

/// <summary>Demanda de venta pendiente de un artículo (suma del pendiente de servir de pedidos vivos).</summary>
public sealed record DemandaProducto(Guid ProductoId, decimal Cantidad);

/// <summary>
/// Puerto que expone la demanda de venta pendiente por artículo, para que Compras pueda calcular qué hay
/// que aprovisionar sin acoplarse a Facturación. Lo implementa el módulo de Facturación.
/// </summary>
public interface IDemandaVentas
{
    /// <summary>Pendiente de servir por artículo, sumando los pedidos de venta confirmados o servidos.</summary>
    Task<IReadOnlyList<DemandaProducto>> PendientePorProductoAsync(Guid empresaId, CancellationToken ct = default);
}
