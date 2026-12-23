using AlxorCore.Compras.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using Microsoft.EntityFrameworkCore;

namespace AlxorCore.Compras.Infraestructura;

/// <summary>Los pedidos a proveedores confirmados que aún tienen que traer un artículo.</summary>
internal sealed class ConsultaPedidosPorLlegar : IMovimientosPrevistos
{
    private readonly ComprasDbContext _contexto;

    public ConsultaPedidosPorLlegar(ComprasDbContext contexto) => _contexto = contexto;

    public async Task<IReadOnlyList<MovimientoPrevisto>> DeArticuloAsync(Guid empresaId, Guid productoId, CancellationToken ct = default) =>
        (await _contexto.Pedidos.AsNoTracking()
            .Where(p => p.EmpresaId == empresaId && (p.Estado == EstadoPedido.Confirmado || p.Estado == EstadoPedido.Recibido) && p.Lineas.Any(l => l.ProductoId == productoId))
            .ToListAsync(ct).ConfigureAwait(false))
        .Select(p => new MovimientoPrevisto(ClasePrevision.PedidoCompra, p.Id, p.NumeroCompleto, p.Fecha, p.ProveedorTexto, p.AlmacenId,
            Math.Round(p.Lineas.Where(l => l.ProductoId == productoId).Sum(l => Math.Max(0m, l.Cantidad - l.CantidadRecibida) * l.FactorUnidad), 3, MidpointRounding.AwayFromZero)))
        .Where(m => m.Cantidad > 0m).ToList();
}
