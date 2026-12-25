using AlxorCore.Compras.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using Microsoft.EntityFrameworkCore;

namespace AlxorCore.Compras.Infraestructura;

/// <summary>Los albaranes de proveedores que aún no tienen su factura.</summary>
internal sealed class PendientesDeCompras : IPendientesDePeriodo
{
    private readonly ComprasDbContext _contexto;

    public PendientesDeCompras(ComprasDbContext contexto) => _contexto = contexto;

    public async Task<IReadOnlyList<PendienteDePeriodo>> HastaAsync(Guid empresaId, DateOnly hasta, CancellationToken ct = default) =>
    [
        new("Albaranes de compra pendientes de facturar", await _contexto.Albaranes.CountAsync(a => a.EmpresaId == empresaId && a.Fecha <= hasta
            && (a.Estado == EstadoAlbaranCompra.PendienteValorar || a.Estado == EstadoAlbaranCompra.PendienteFacturar || a.Estado == EstadoAlbaranCompra.FacturadoParcial), ct).ConfigureAwait(false), "/albaranes-compra?estado=pendientes"),
    ];
}
