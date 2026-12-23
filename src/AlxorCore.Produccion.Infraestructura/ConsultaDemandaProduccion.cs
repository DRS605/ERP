using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Produccion.Dominio;
using Microsoft.EntityFrameworkCore;

namespace AlxorCore.Produccion.Infraestructura;

/// <summary>
/// Implementación del puerto <see cref="IDemandaProduccion"/>: lo que consumirán y lo que darán las órdenes de fabricación
/// <b>abiertas</b> (planificadas o en curso), en el almacén de cada una.
/// </summary>
internal sealed class ConsultaDemandaProduccion : IDemandaProduccion, IMovimientosPrevistos
{
    private readonly ProduccionDbContext _contexto;

    public ConsultaDemandaProduccion(ProduccionDbContext contexto) => _contexto = contexto;

    public async Task<IReadOnlyList<DemandaProducto>> ComponentesPendientesAsync(Guid empresaId, CancellationToken ct = default) =>
        Sumar((await AbiertasAsync(empresaId, ct).ConfigureAwait(false)).SelectMany(o => o.Componentes.Select(c => new DemandaProducto(c.ComponenteId, c.CantidadTotal, o.AlmacenId))));

    public async Task<IReadOnlyList<DemandaProducto>> EnFabricacionAsync(Guid empresaId, CancellationToken ct = default) =>
        Sumar((await AbiertasAsync(empresaId, ct).ConfigureAwait(false)).Select(o => new DemandaProducto(o.ProductoId, o.Cantidad, o.AlmacenId)));

    public async Task<IReadOnlyList<MovimientoPrevisto>> DeArticuloAsync(Guid empresaId, Guid productoId, CancellationToken ct = default) =>
        (await AbiertasAsync(empresaId, ct).ConfigureAwait(false)).SelectMany(o => (MovimientoPrevisto[])[
                new(ClasePrevision.Fabricacion, o.Id, o.NumeroCompleto, o.Fecha, null, o.AlmacenId, o.ProductoId == productoId ? o.Cantidad : 0m),
                new(ClasePrevision.ComponenteFabricacion, o.Id, o.NumeroCompleto, o.Fecha, $"Para {o.ProductoNombre}", o.AlmacenId, -o.Componentes.Where(c => c.ComponenteId == productoId).Sum(c => c.CantidadTotal))])
            .Where(m => m.Cantidad != 0m).ToList();

    private Task<List<OrdenFabricacion>> AbiertasAsync(Guid empresaId, CancellationToken ct) =>
        _contexto.Ordenes.AsNoTracking()
            .Where(o => o.EmpresaId == empresaId && (o.Estado == EstadoOrdenFabricacion.Planificada || o.Estado == EstadoOrdenFabricacion.EnCurso))
            .ToListAsync(ct);

    private static List<DemandaProducto> Sumar(IEnumerable<DemandaProducto> filas) =>
        filas.GroupBy(d => (d.ProductoId, d.AlmacenId)).Select(g => new DemandaProducto(g.Key.ProductoId, Math.Round(g.Sum(d => d.Cantidad), 3, MidpointRounding.AwayFromZero), g.Key.AlmacenId)).ToList();
}
