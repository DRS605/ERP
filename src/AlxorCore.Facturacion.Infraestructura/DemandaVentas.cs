using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using Microsoft.EntityFrameworkCore;

namespace AlxorCore.Facturacion.Infraestructura;

/// <summary>
/// Implementación del puerto <see cref="IDemandaVentas"/>: expone el pendiente de servir por artículo
/// de los pedidos de venta vivos (confirmados o servidos), para que Compras calcule el aprovisionamiento.
/// </summary>
internal sealed class ConsultaDemandaVentas : IDemandaVentas
{
    private readonly FacturacionDbContext _contexto;

    public ConsultaDemandaVentas(FacturacionDbContext contexto) => _contexto = contexto;

    public async Task<IReadOnlyList<DemandaProducto>> PendientePorProductoAsync(Guid empresaId, CancellationToken ct = default)
    {
        var filas = await _contexto.PedidosVenta.AsNoTracking()
            .Where(p => p.EmpresaId == empresaId && (p.Estado == EstadoPedidoVenta.Confirmado || p.Estado == EstadoPedidoVenta.Servido))
            .SelectMany(p => p.Lineas.Where(l => l.ProductoId != null)
                .Select(l => new { l.ProductoId, l.Kit, p.AlmacenId, Pendiente = l.Cantidad - l.CantidadServida }))
            .ToListAsync(ct).ConfigureAwait(false);

        // De un kit no hacen falta existencias suyas, sino de sus componentes.
        return filas.SelectMany(x => MercanciaDeLinea.De(x.ProductoId, x.Kit, x.Pendiente).Select(m => (m.ProductoId, x.AlmacenId, m.Cantidad)))
            .GroupBy(x => (x.ProductoId, x.AlmacenId))
            .Select(g => new DemandaProducto(g.Key.ProductoId, Math.Round(g.Sum(x => x.Cantidad), 3, MidpointRounding.AwayFromZero), g.Key.AlmacenId))
            .ToList();
    }
}
