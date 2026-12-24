using AlxorCore.Compras.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using Microsoft.EntityFrameworkCore;

namespace AlxorCore.Compras.Infraestructura;

/// <summary>Los pedidos a proveedores que ya han llegado y aún no tienen su factura.</summary>
internal sealed class PendientesDeCompras : IPendientesDePeriodo
{
    private readonly ComprasDbContext _contexto;

    public PendientesDeCompras(ComprasDbContext contexto) => _contexto = contexto;

    public async Task<IReadOnlyList<PendienteDePeriodo>> HastaAsync(Guid empresaId, DateOnly hasta, CancellationToken ct = default) =>
    [
        new("Pedidos de compra recibidos sin su factura", await _contexto.Pedidos.CountAsync(p => p.EmpresaId == empresaId && p.Estado == EstadoPedido.Recibido
            && p.Lineas.Any(l => l.CantidadRecibida > l.CantidadFacturada) && _contexto.Albaranes.Any(a => a.PedidoId == p.Id && a.Fecha <= hasta), ct).ConfigureAwait(false), "/pedidos-compra"),
    ];
}
