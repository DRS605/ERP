using System.Collections.Concurrent;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Puertos;

namespace AlxorCore.Api.Comun;

/// <summary>
/// La zona horaria de cada empresa, recordada unos minutos: hace falta en todas las peticiones y casi nunca cambia. Al guardar el
/// domicilio de la empresa se olvida; si hay varias instancias, las demás se enteran al caducar.
/// </summary>
public sealed class ZonasEmpresa
{
    private static readonly TimeSpan Vigencia = TimeSpan.FromMinutes(10);

    private readonly ConcurrentDictionary<Guid, (ZonaHoraria Zona, long Hasta)> _zonas = new();

    public async Task<ZonaHoraria> ObtenerAsync(Guid empresaId, IRepositorioEmpresas empresas, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(empresas);

        if (_zonas.TryGetValue(empresaId, out var guardada) && Environment.TickCount64 < guardada.Hasta)
        {
            return guardada.Zona;
        }

        var zona = await empresas.ObtenerZonaAsync(empresaId, ct).ConfigureAwait(false);
        _zonas[empresaId] = (zona, Environment.TickCount64 + (long)Vigencia.TotalMilliseconds);
        return zona;
    }

    public void Olvidar(Guid empresaId) => _zonas.TryRemove(empresaId, out _);
}

/// <summary>Deja en el contexto la zona horaria de la empresa de la sesión, para que «hoy» sea el día de su domicilio.</summary>
public sealed class MiddlewareZonaHoraria
{
    private readonly RequestDelegate _siguiente;

    public MiddlewareZonaHoraria(RequestDelegate siguiente) => _siguiente = siguiente;

    public async Task InvokeAsync(HttpContext http, IContextoEmpresaMutable contexto, IRepositorioEmpresas empresas, ZonasEmpresa zonas)
    {
        ArgumentNullException.ThrowIfNull(http);
        ArgumentNullException.ThrowIfNull(contexto);
        ArgumentNullException.ThrowIfNull(zonas);

        if (contexto.EmpresaId is { } empresaId)
        {
            contexto.FijarZona(await zonas.ObtenerAsync(empresaId, empresas, http.RequestAborted).ConfigureAwait(false));
        }

        await _siguiente(http).ConfigureAwait(false);
    }
}
