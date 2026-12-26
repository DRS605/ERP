using AlxorCore.Organizacion.Aplicacion.CasosDeUso;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;
using AlxorCore.Recepcion.Aplicacion;

namespace AlxorCore.Recepcion.Infraestructura;

/// <summary>Los avisos del buzón llegan a su responsable como avisos internos, con el enlace a las facturas recibidas.</summary>
internal sealed class AvisosDelBuzon : IAvisosDelBuzon
{
    private readonly GestionAvisos _avisos;
    private readonly IConsultaEmpresas _empresas;

    public AvisosDelBuzon(GestionAvisos avisos, IConsultaEmpresas empresas) => (_avisos, _empresas) = (avisos, empresas);

    public async Task AvisarAsync(Guid empresaId, Guid responsable, string asunto, string mensaje, bool urgente, CancellationToken ct = default)
    {
        if (await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false) is { } empresa)
        {
            await _avisos.EnviarAsync(empresa.GrupoId, empresaId, responsable,
                new EnviarAvisoComando(responsable, asunto, mensaje, urgente ? PrioridadAviso.Alta : PrioridadAviso.Normal, "Recepcion", RefTexto: "Facturas recibidas", RefRuta: "/recepcion"), ct).ConfigureAwait(false);
        }
    }
}
