namespace AlxorCore.Nucleo.Aplicacion;

/// <summary>
/// Puerto que expone la demanda de <b>componentes</b> de las órdenes de fabricación abiertas (planificadas
/// o en curso), para que Compras calcule el aprovisionamiento teniendo en cuenta lo que hay que fabricar,
/// no solo lo que se vende. Lo implementa el módulo de Producción. Un componente es un artículo, así que se
/// reutiliza <see cref="DemandaProducto"/>.
/// </summary>
public interface IDemandaProduccion
{
    /// <summary>Cantidad pendiente de cada componente en las órdenes de fabricación abiertas.</summary>
    Task<IReadOnlyList<DemandaProducto>> ComponentesPendientesAsync(Guid empresaId, CancellationToken ct = default);
}
