using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Tiempo;
using Microsoft.EntityFrameworkCore;

namespace AlxorCore.Tesoreria.Infraestructura;

/// <summary>Las cajas del mostrador que se abrieron en el periodo y siguen sin cerrar.</summary>
internal sealed class PendientesDeCajas : IPendientesDePeriodo
{
    private readonly TesoreriaDbContext _contexto;
    private readonly IReloj _reloj;

    public PendientesDeCajas(TesoreriaDbContext contexto, IReloj reloj)
    {
        _contexto = contexto;
        _reloj = reloj;
    }

    public async Task<IReadOnlyList<PendienteDePeriodo>> HastaAsync(Guid empresaId, DateOnly hasta, CancellationToken ct = default)
    {
        var abiertas = await _contexto.TurnosCaja.Where(t => t.EmpresaId == empresaId && t.CerradoEn == null).Select(t => t.AbiertoEn).ToListAsync(ct).ConfigureAwait(false);
        return [new("Cajas sin cerrar", abiertas.Count(t => _reloj.Zona.Dia(t) <= hasta), "/cajas")];
    }
}
