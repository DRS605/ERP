using AlxorCore.Aprobaciones.Aplicacion;
using AlxorCore.Aprobaciones.Dominio;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Organizacion.Aplicacion.CasosDeUso;
using AlxorCore.Organizacion.Dominio;

namespace AlxorCore.Api.Comun;

/// <summary>Lleva los avisos de las aprobaciones al buzón interno de cada usuario, con el enlace a la solicitud.</summary>
public sealed class AvisosDeAprobacion : IAvisosDeAprobacion
{
    private readonly GestionAvisos _avisos;
    private readonly IContextoEmpresa _contexto;

    public AvisosDeAprobacion(GestionAvisos avisos, IContextoEmpresa contexto)
    {
        _avisos = avisos;
        _contexto = contexto;
    }

    public async Task AvisarAsync(SolicitudAprobacion solicitud, Guid de, IReadOnlyCollection<Guid> para, string asunto, string mensaje, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(solicitud);
        ArgumentNullException.ThrowIfNull(para);
        ArgumentNullException.ThrowIfNull(asunto);

        // Una petición sin grupo (un proceso sin empresa abierta) no tiene buzón al que escribir.
        if (_contexto.GrupoId is not { } grupo)
        {
            return;
        }

        var titulo = asunto.Length > Aviso.LongitudMaximaAsunto ? string.Concat(asunto.AsSpan(0, Aviso.LongitudMaximaAsunto - 1), "…") : asunto;
        foreach (var usuario in para.Where(u => u != de))
        {
            await _avisos.EnviarAsync(grupo, solicitud.EmpresaId, de, new EnviarAvisoComando(usuario, titulo, mensaje, PrioridadAviso.Normal, Aviso.RefAprobacion, solicitud.Id.ToString(), solicitud.Referencia,
                $"/aprobaciones/{solicitud.Id}"), ct).ConfigureAwait(false);
        }
    }
}
