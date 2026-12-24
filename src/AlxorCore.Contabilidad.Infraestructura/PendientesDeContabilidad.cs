using AlxorCore.Contabilidad.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using Microsoft.EntityFrameworkCore;

namespace AlxorCore.Contabilidad.Infraestructura;

/// <summary>Los documentos del periodo que aún no tienen su asiento.</summary>
internal sealed class PendientesDeContabilidad : IPendientesDePeriodo
{
    private readonly ContabilidadDbContext _contexto;

    public PendientesDeContabilidad(ContabilidadDbContext contexto) => _contexto = contexto;

    public async Task<IReadOnlyList<PendienteDePeriodo>> HastaAsync(Guid empresaId, DateOnly hasta, CancellationToken ct = default) =>
    [
        new("Documentos sin contabilizar", await _contexto.DocumentosPendientes.CountAsync(d => d.EmpresaId == empresaId && d.Estado == EstadoContabilizacion.Pendiente && d.FechaDocumento <= hasta, ct)
            .ConfigureAwait(false), "/contabilidad?ver=pendientes"),
    ];
}
