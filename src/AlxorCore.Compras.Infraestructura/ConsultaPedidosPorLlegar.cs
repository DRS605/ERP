using AlxorCore.Compras.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using Microsoft.EntityFrameworkCore;

namespace AlxorCore.Compras.Infraestructura;

/// <summary>Los pedidos a proveedores en firme que aún tienen que traer un artículo: cada día en que se espera, en cada almacén.</summary>
internal sealed class ConsultaPedidosPorLlegar : IMovimientosPrevistos
{
    private readonly ComprasDbContext _contexto;

    public ConsultaPedidosPorLlegar(ComprasDbContext contexto) => _contexto = contexto;

    public async Task<IReadOnlyList<MovimientoPrevisto>> DeArticuloAsync(Guid empresaId, Guid productoId, CancellationToken ct = default) =>
        (await _contexto.Pedidos.AsNoTracking()
            .Where(p => p.EmpresaId == empresaId && (p.Estado == EstadoPedido.Confirmado || p.Estado == EstadoPedido.Recibido || p.Estado == EstadoPedido.Facturado) && p.Lineas.Any(l => l.ProductoId == productoId))
            .AsSplitQuery().ToListAsync(ct).ConfigureAwait(false))
        .SelectMany(p => p.Lineas.Where(l => l.ProductoId == productoId && p.SeEspera(l))
            .GroupBy(l => (Dia: p.FechaPrevistaDe(l) ?? p.Fecha, AlmacenId: p.AlmacenDe(l)))
            .Select(g => new MovimientoPrevisto(ClasePrevision.PedidoCompra, p.Id, p.NumeroCompleto, g.Key.Dia, p.ProveedorTexto, g.Key.AlmacenId,
                Math.Round(g.Sum(l => l.PendienteRecibir * l.FactorUnidad), 3, MidpointRounding.AwayFromZero))))
        .Where(m => m.Cantidad > 0m).ToList();
}
