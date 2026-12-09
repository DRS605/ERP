namespace AlxorCore.Nucleo.Aplicacion;

/// <summary>
/// Puerto de lectura del stock físico (multi-almacén) por artículo. Lo usa Compras para calcular
/// necesidades de aprovisionamiento sin depender del módulo de Inventario, que es quien lo implementa.
/// </summary>
public interface IExistenciasConsulta
{
    /// <summary>Stock físico total (sumado de todos los almacenes) de cada artículo indicado.</summary>
    Task<IReadOnlyDictionary<Guid, decimal>> FisicoPorProductoAsync(Guid empresaId, IReadOnlyCollection<Guid> productoIds, CancellationToken ct = default);
}
