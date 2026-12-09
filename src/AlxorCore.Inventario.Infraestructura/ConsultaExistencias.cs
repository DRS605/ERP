using AlxorCore.Nucleo.Aplicacion;
using Microsoft.EntityFrameworkCore;

namespace AlxorCore.Inventario.Infraestructura;

/// <summary>
/// Implementación del puerto <see cref="IExistenciasConsulta"/>: stock físico total (sumado de todos los
/// almacenes) por artículo. Lo usa Compras para calcular necesidades de aprovisionamiento.
/// </summary>
internal sealed class ConsultaExistencias : IExistenciasConsulta
{
    private readonly InventarioDbContext _contexto;

    public ConsultaExistencias(InventarioDbContext contexto) => _contexto = contexto;

    public async Task<IReadOnlyDictionary<Guid, decimal>> FisicoPorProductoAsync(Guid empresaId, IReadOnlyCollection<Guid> productoIds, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(productoIds);
        if (productoIds.Count == 0)
        {
            return new Dictionary<Guid, decimal>();
        }

        var ids = productoIds.ToHashSet();
        var filas = await _contexto.Existencias.AsNoTracking()
            .Where(e => e.EmpresaId == empresaId && ids.Contains(e.ProductoId))
            .GroupBy(e => e.ProductoId)
            .Select(g => new { ProductoId = g.Key, Fisico = g.Sum(x => x.Cantidad) })
            .ToListAsync(ct).ConfigureAwait(false);

        return filas.ToDictionary(f => f.ProductoId, f => f.Fisico);
    }
}
