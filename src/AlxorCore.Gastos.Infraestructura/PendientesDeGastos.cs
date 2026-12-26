using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Gastos.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using Microsoft.EntityFrameworkCore;

namespace AlxorCore.Gastos.Infraestructura;

/// <summary>Las facturas de compra sin aprobar y las importaciones a las que les falta un documento.</summary>
internal sealed class PendientesDeGastos : IPendientesDePeriodo
{
    private readonly GastosDbContext _contexto;
    private readonly IConsultaDuas _duas;

    public PendientesDeGastos(GastosDbContext contexto, IConsultaDuas duas) => (_contexto, _duas) = (contexto, duas);

    public async Task<IReadOnlyList<PendienteDePeriodo>> HastaAsync(Guid empresaId, DateOnly hasta, CancellationToken ct = default)
    {
        var facturas = _contexto.Gastos.AsNoTracking().Where(g => g.EmpresaId == empresaId && g.Fecha <= hasta);
        var porLiquidar = await _duas.ListarAsync(empresaId, new FiltroDuas(Hasta: hasta, Situacion: SituacionDua.PorLiquidar), ct).ConfigureAwait(false);
        return
        [
            new("Facturas de compra pendientes de aprobación", await facturas.CountAsync(g => g.Estado == EstadoGasto.PendienteAprobacion, ct).ConfigureAwait(false), "/facturas-compra?situacion=PendienteAprobacion"),
            new("Facturas de importación pendientes de DUA", await ConsultaFacturasCompra.SinDua(_contexto, empresaId, facturas).CountAsync(ct).ConfigureAwait(false), "/importaciones?vista=pendientes"),
            new("Declaraciones de importación pendientes de liquidar", porLiquidar.Declaraciones.Count, "/importaciones?situacion=PorLiquidar"),
        ];
    }
}
