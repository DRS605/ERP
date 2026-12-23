using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using Microsoft.EntityFrameworkCore;

namespace AlxorCore.Facturacion.Infraestructura;

/// <summary>
/// Implementación del puerto <see cref="IAsignacionVentas"/>: cuando entra stock (al recibir un encargo de
/// compra), reserva el nuevo disponible a los pedidos de venta que lo originaron. Recorre los pedidos vivos
/// con demanda pendiente de cada artículo, de más antiguo a más reciente, y les reserva lo que aún les falta
/// por cubrir (pendiente de servir − ya reservado), hasta agotar el disponible.
/// </summary>
internal sealed class AsignacionVentas : IAsignacionVentas
{
    private readonly FacturacionDbContext _contexto;
    private readonly IReservasStock _reservas;

    public AsignacionVentas(FacturacionDbContext contexto, IReservasStock reservas)
    {
        _contexto = contexto;
        _reservas = reservas;
    }

    public async Task<int> AsignarEntradaAsync(Guid empresaId, IReadOnlyCollection<Guid> productoIds, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(productoIds);
        if (productoIds.Count == 0)
        {
            return 0;
        }

        var ids = productoIds.ToHashSet();

        // Pedidos de venta vivos que llevan alguno de los artículos recibidos, suelto o dentro de un kit, por antigüedad (FIFO).
        var pedidos = await _contexto.PedidosVenta.AsNoTracking()
            .Where(p => p.EmpresaId == empresaId
                && (p.Estado == EstadoPedidoVenta.Confirmado || p.Estado == EstadoPedidoVenta.Servido)
                && p.Lineas.Any(l => l.ProductoId != null && (l.Kit != null || ids.Contains(l.ProductoId.Value))))
            .OrderBy(p => p.Fecha).ThenBy(p => p.Numero)
            .ToListAsync(ct).ConfigureAwait(false);
        if (pedidos.Count == 0)
        {
            return 0;
        }

        var servidos = 0;

        foreach (var pedido in pedidos)
        {
            var reservado = await _reservas.ReservadoActivoPorOrigenAsync(empresaId, "PedidoVenta", pedido.Id, ct).ConfigureAwait(false);

            var porCubrir = pedido.Lineas
                .SelectMany(l => l.Mercancia(l.PendienteServir))
                .Where(m => ids.Contains(m.ProductoId))
                .GroupBy(m => m.ProductoId)
                .Select(g =>
                {
                    var pendiente = g.Sum(m => m.Cantidad);
                    var yaReservado = reservado.GetValueOrDefault(g.Key, 0m);
                    return new LineaAReservar(g.Key, Math.Round(pendiente - yaReservado, 3, MidpointRounding.AwayFromZero));
                })
                .Where(l => l.Cantidad > 0m)
                .ToList();

            if (porCubrir.Count == 0)
            {
                continue;
            }

            // ReservarParaOrigen reserva como mucho el disponible: si el stock recibido no llega para todos,
            // los pedidos más antiguos (que van primero) se sirven antes.
            if (await _reservas.ReservarParaOrigenAsync(empresaId, "PedidoVenta", pedido.Id, pedido.NumeroCompleto, porCubrir, pedido.ClienteId, pedido.AlmacenId, ct).ConfigureAwait(false) > 0m)
            {
                servidos++;
            }
        }

        return servidos;
    }
}
