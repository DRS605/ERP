using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Organizacion.Aplicacion.Puertos;

namespace AlxorCore.Api.Comun;

/// <summary>Fija la empresa cuando no la trae la sesión de un usuario: procesos en segundo plano y claves de API.</summary>
public static class EmpresaDeProceso
{
    /// <summary>
    /// Deja <paramref name="empresaId"/> como empresa activa del ámbito, con su grupo (sin él no se ven los maestros
    /// compartidos: clientes, artículos, ajustes del grupo) y con su zona horaria.
    /// </summary>
    public static async Task FijarEmpresaAsync(this IServiceProvider servicios, Guid empresaId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(servicios);

        var contexto = servicios.GetRequiredService<IContextoEmpresaMutable>();
        contexto.Fijar(empresaId);
        var empresas = servicios.GetRequiredService<IRepositorioEmpresas>();
        contexto.FijarZona(await servicios.GetRequiredService<ZonasEmpresa>().ObtenerAsync(empresaId, empresas, ct).ConfigureAwait(false));
        if (await empresas.ObtenerGrupoIdAsync(empresaId, ct).ConfigureAwait(false) is { } grupoId)
        {
            contexto.FijarGrupo(grupoId);
        }
    }
}
