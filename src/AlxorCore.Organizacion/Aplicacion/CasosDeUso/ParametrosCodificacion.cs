using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;

namespace AlxorCore.Organizacion.Aplicacion.CasosDeUso;

/// <summary>Codificación del código autonumerado de una entidad: longitud de relleno (0 = sin relleno) y prefijo.</summary>
public sealed record ParametroCodificacionDto(string Entidad, int Longitud, string Prefijo)
{
    public static ParametroCodificacionDto Desde(ParametroCodificacion p) => new(p.Entidad, p.Longitud, p.Prefijo);
}

/// <summary>Repositorio de parámetros de codificación (por grupo).</summary>
public interface IRepositorioParametrosCodificacion
{
    void Agregar(ParametroCodificacion parametro);

    Task<ParametroCodificacion?> ObtenerAsync(Guid grupoId, string entidad, CancellationToken ct = default);

    Task<IReadOnlyList<ParametroCodificacion>> ListarAsync(Guid grupoId, CancellationToken ct = default);
}

/// <summary>
/// Caso de uso: consultar y fijar los parámetros de <b>codificación</b> (longitud de código) de los
/// maestros del grupo. La lista siempre devuelve las entidades válidas, con longitud 0 cuando aún no se
/// ha configurado ninguna.
/// </summary>
public sealed class GestionParametrosCodificacion
{
    private readonly IRepositorioParametrosCodificacion _repositorio;
    private readonly IUnidadDeTrabajoOrganizacion _unidad;
    private readonly IReloj _reloj;

    public GestionParametrosCodificacion(IRepositorioParametrosCodificacion repositorio, IUnidadDeTrabajoOrganizacion unidad, IReloj reloj)
    {
        _repositorio = repositorio;
        _unidad = unidad;
        _reloj = reloj;
    }

    /// <summary>Codificación configurada para cada entidad válida (longitud 0 y sin prefijo si no hay parámetro).</summary>
    public async Task<IReadOnlyList<ParametroCodificacionDto>> ListarAsync(Guid grupoId, CancellationToken ct = default)
    {
        var existentes = (await _repositorio.ListarAsync(grupoId, ct).ConfigureAwait(false))
            .ToDictionary(p => p.Entidad, p => p);
        return ParametroCodificacion.EntidadesValidas
            .Select(e => existentes.TryGetValue(e, out var p) ? ParametroCodificacionDto.Desde(p) : new ParametroCodificacionDto(e, 0, string.Empty))
            .ToList();
    }

    /// <summary>Fija (crea o actualiza) la longitud y el prefijo del código de una entidad.</summary>
    public async Task<Resultado> GuardarAsync(Guid grupoId, string? entidad, int longitud, string? prefijo, CancellationToken ct = default)
    {
        var clave = ParametroCodificacion.Normalizar(entidad);
        if (clave is null)
        {
            return Resultado.Fallo(Error.Validacion("parametro.entidad_invalida", "La entidad del parámetro de codificación no es válida."));
        }

        var existente = await _repositorio.ObtenerAsync(grupoId, clave, ct).ConfigureAwait(false);
        if (existente is null)
        {
            var creado = ParametroCodificacion.Crear(grupoId, clave, longitud, prefijo, _reloj);
            if (creado.EsFallo)
            {
                return Resultado.Fallo(creado.Error);
            }

            _repositorio.Agregar(creado.Valor);
        }
        else
        {
            var r = existente.Establecer(longitud, prefijo, _reloj);
            if (r.EsFallo)
            {
                return r;
            }
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }
}
