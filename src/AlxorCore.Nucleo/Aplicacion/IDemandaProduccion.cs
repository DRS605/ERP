namespace AlxorCore.Nucleo.Aplicacion;

/// <summary>
/// Puerto que expone lo que mueven las órdenes de fabricación abiertas (planificadas o en curso), para que Compras calcule el
/// aprovisionamiento contando también lo que se fabrica, no solo lo que se vende. Lo implementa el módulo de Producción.
/// </summary>
public interface IDemandaProduccion
{
    /// <summary>Lo que consumirán de cada componente, en el almacén de la orden.</summary>
    Task<IReadOnlyList<DemandaProducto>> ComponentesPendientesAsync(Guid empresaId, CancellationToken ct = default);

    /// <summary>Lo que darán de cada artículo que fabrican, en el almacén de la orden.</summary>
    Task<IReadOnlyList<DemandaProducto>> EnFabricacionAsync(Guid empresaId, CancellationToken ct = default);
}
