using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using Microsoft.EntityFrameworkCore;

namespace AlxorCore.Facturacion.Infraestructura;

/// <summary>
/// Implementación del puerto <see cref="IConsultaEmbudoVentas"/>: cuenta e importa las etapas previas del
/// embudo comercial en el periodo. Presupuestos: todos los del periodo (base imponible, columna). Pedidos:
/// los no cancelados (importe = suma de bases de líneas, calculado en memoria). Albaranes: recuento de los no anulados.
/// </summary>
internal sealed class ConsultaEmbudoVentas : IConsultaEmbudoVentas
{
    private readonly FacturacionDbContext _contexto;

    public ConsultaEmbudoVentas(FacturacionDbContext contexto) => _contexto = contexto;

    public async Task<EmbudoPreviasDto> ObtenerAsync(Guid empresaId, DateOnly desde, DateOnly hasta, CancellationToken ct = default)
    {
        var presupuestos = await _contexto.Presupuestos.AsNoTracking()
            .Where(p => p.EmpresaId == empresaId && p.Fecha >= desde && p.Fecha <= hasta && p.Estado != EstadoPresupuesto.Sustituido)
            .Select(p => p.BaseImponible)
            .ToListAsync(ct).ConfigureAwait(false);

        var pedidos = await _contexto.PedidosVenta.AsNoTracking()
            .Where(p => p.EmpresaId == empresaId && p.Fecha >= desde && p.Fecha <= hasta && p.Estado != EstadoPedidoVenta.Cancelado)
            .ToListAsync(ct).ConfigureAwait(false);

        var albaranes = await _contexto.AlbaranesVenta.AsNoTracking()
            .CountAsync(a => a.EmpresaId == empresaId && a.Fecha >= desde && a.Fecha <= hasta && a.Estado != EstadoAlbaranVenta.Anulado, ct).ConfigureAwait(false);

        return new EmbudoPreviasDto(
            presupuestos.Count, Math.Round(presupuestos.Sum(), 2, MidpointRounding.AwayFromZero),
            pedidos.Count, Math.Round(pedidos.Sum(p => p.Total), 2, MidpointRounding.AwayFromZero),
            albaranes);
    }
}
