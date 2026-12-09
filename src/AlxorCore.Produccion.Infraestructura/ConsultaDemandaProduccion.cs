using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Produccion.Dominio;
using Microsoft.EntityFrameworkCore;

namespace AlxorCore.Produccion.Infraestructura;

/// <summary>
/// Implementación del puerto <see cref="IDemandaProduccion"/>: suma, por componente, lo que consumirán las
/// órdenes de fabricación <b>abiertas</b> (planificadas o en curso). Es la demanda de producción que, junto
/// con la de ventas, usa Compras para calcular qué aprovisionar.
/// </summary>
internal sealed class ConsultaDemandaProduccion : IDemandaProduccion
{
    private readonly ProduccionDbContext _contexto;

    public ConsultaDemandaProduccion(ProduccionDbContext contexto) => _contexto = contexto;

    public async Task<IReadOnlyList<DemandaProducto>> ComponentesPendientesAsync(Guid empresaId, CancellationToken ct = default)
    {
        var ordenes = await _contexto.Ordenes.AsNoTracking()
            .Where(o => o.EmpresaId == empresaId
                && (o.Estado == EstadoOrdenFabricacion.Planificada || o.Estado == EstadoOrdenFabricacion.EnCurso))
            .ToListAsync(ct).ConfigureAwait(false);

        return ordenes
            .SelectMany(o => o.Componentes)
            .GroupBy(c => c.ComponenteId)
            .Select(g => new DemandaProducto(g.Key, Math.Round(g.Sum(x => x.CantidadTotal), 3, MidpointRounding.AwayFromZero)))
            .ToList();
    }
}
