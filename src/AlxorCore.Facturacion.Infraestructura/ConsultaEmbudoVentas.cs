using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Comun;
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
            .Select(p => new { p.BaseImponible, p.Cambio })
            .ToListAsync(ct).ConfigureAwait(false);

        var pedidos = await _contexto.PedidosVenta.AsNoTracking()
            .Where(p => p.EmpresaId == empresaId && p.Fecha >= desde && p.Fecha <= hasta && p.Estado != EstadoPedidoVenta.Cancelado)
            .ToListAsync(ct).ConfigureAwait(false);

        var albaranes = await _contexto.AlbaranesVenta.AsNoTracking()
            .Where(a => a.EmpresaId == empresaId && a.Fecha >= desde && a.Fecha <= hasta && a.Estado != EstadoAlbaranVenta.Anulado)
            .ToListAsync(ct).ConfigureAwait(false);

        return new EmbudoPreviasDto(
            presupuestos.Count, presupuestos.Sum(p => Redondeo.Dos(p.BaseImponible * p.Cambio)),
            pedidos.Count, pedidos.Sum(p => p.Moneda.AEuros(p.Total)),
            albaranes.Count, albaranes.Sum(a => a.Moneda.AEuros(a.Base)));
    }
}
