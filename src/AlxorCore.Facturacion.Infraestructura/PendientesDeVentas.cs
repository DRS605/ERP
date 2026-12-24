using System.Globalization;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using Microsoft.EntityFrameworkCore;

namespace AlxorCore.Facturacion.Infraestructura;

/// <summary>Lo que falta por hacer en ventas antes de cerrar un periodo.</summary>
internal sealed class PendientesDeVentas : IPendientesDePeriodo
{
    private readonly FacturacionDbContext _contexto;

    public PendientesDeVentas(FacturacionDbContext contexto) => _contexto = contexto;

    public async Task<IReadOnlyList<PendienteDePeriodo>> HastaAsync(Guid empresaId, DateOnly hasta, CancellationToken ct = default)
    {
        var dia = hasta.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var albaranes = _contexto.AlbaranesVenta.Where(a => a.EmpresaId == empresaId && a.Fecha <= hasta);
        var devoluciones = _contexto.DevolucionesVenta.Where(d => d.EmpresaId == empresaId && d.Fecha <= hasta);
        var periodicas = await _contexto.FacturasRecurrentes.AsNoTracking().Where(r => r.EmpresaId == empresaId && r.Activa && r.ProximaEmision <= hasta).ToListAsync(ct).ConfigureAwait(false);
        return
        [
            new("Albaranes de venta sin precio", await albaranes.CountAsync(a => a.Estado == EstadoAlbaranVenta.PendienteValorar, ct).ConfigureAwait(false),
                $"/albaranes?estado=PendienteValorar&hasta={dia}"),
            new("Albaranes de venta sin facturar", await albaranes.CountAsync(a => a.Estado == EstadoAlbaranVenta.PendienteFacturar || a.Estado == EstadoAlbaranVenta.FacturadoParcial, ct).ConfigureAwait(false),
                $"/albaranes?estado=pendientes&hasta={dia}"),
            new("Devoluciones de clientes pendientes de recibir", await devoluciones.CountAsync(d => d.Estado == EstadoDevolucionVenta.PorRecibir, ct).ConfigureAwait(false),
                $"/devoluciones?estado=PorRecibir&hasta={dia}"),
            new("Devoluciones de clientes pendientes de abonar", await devoluciones.CountAsync(d => d.Estado == EstadoDevolucionVenta.PorAbonar, ct).ConfigureAwait(false),
                $"/devoluciones?estado=PorAbonar&hasta={dia}"),
            new("Facturas periódicas sin emitir", periodicas.Count(r => r.Estado == EstadoPeriodica.Activa), "/facturas-recurrentes"),
        ];
    }
}
