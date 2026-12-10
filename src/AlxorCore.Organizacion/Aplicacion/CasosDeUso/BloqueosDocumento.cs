using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;

namespace AlxorCore.Organizacion.Aplicacion.CasosDeUso;

/// <summary>Bloqueo de periodo de un tipo de documento (fecha de cierre; <c>null</c> = sin bloqueo).</summary>
public sealed record BloqueoDocumentoDto(string Tipo, DateOnly? Fecha);

/// <summary>Repositorio de bloqueos de periodo por documento (por empresa).</summary>
public interface IRepositorioBloqueosDocumento
{
    void Agregar(BloqueoDocumento bloqueo);

    void Eliminar(BloqueoDocumento bloqueo);

    Task<BloqueoDocumento?> ObtenerAsync(Guid empresaId, TipoDocumento tipo, CancellationToken ct = default);

    Task<IReadOnlyList<BloqueoDocumento>> ListarAsync(Guid empresaId, CancellationToken ct = default);
}

/// <summary>
/// Caso de uso: consultar y fijar los <b>bloqueos de periodo</b> por tipo de documento. La lista siempre
/// devuelve los tipos bloqueables con su fecha (o <c>null</c>); guardar con fecha nula elimina el bloqueo.
/// </summary>
public sealed class GestionBloqueosDocumento
{
    private readonly IRepositorioBloqueosDocumento _repositorio;
    private readonly IUnidadDeTrabajoOrganizacion _unidad;
    private readonly IReloj _reloj;

    public GestionBloqueosDocumento(IRepositorioBloqueosDocumento repositorio, IUnidadDeTrabajoOrganizacion unidad, IReloj reloj)
    {
        _repositorio = repositorio;
        _unidad = unidad;
        _reloj = reloj;
    }

    /// <summary>Fecha de bloqueo de cada tipo bloqueable (null si no hay).</summary>
    public async Task<IReadOnlyList<BloqueoDocumentoDto>> ListarAsync(Guid empresaId, CancellationToken ct = default)
    {
        var existentes = (await _repositorio.ListarAsync(empresaId, ct).ConfigureAwait(false))
            .ToDictionary(b => b.Tipo, b => b.FechaBloqueo);
        return BloqueoDocumento.TiposBloqueables
            .Select(t => new BloqueoDocumentoDto(t.ToString(), existentes.TryGetValue(t, out var f) ? f : null))
            .ToList();
    }

    /// <summary>Fija (o elimina, si <paramref name="fecha"/> es nula) el bloqueo de un tipo de documento.</summary>
    public async Task<Resultado> GuardarAsync(Guid empresaId, TipoDocumento tipo, DateOnly? fecha, CancellationToken ct = default)
    {
        if (!BloqueoDocumento.EsBloqueable(tipo))
        {
            return Resultado.Fallo(Error.Validacion("bloqueo.tipo_invalido", "Ese tipo de documento no admite bloqueo de periodo."));
        }

        var existente = await _repositorio.ObtenerAsync(empresaId, tipo, ct).ConfigureAwait(false);
        if (fecha is null)
        {
            if (existente is not null)
            {
                _repositorio.Eliminar(existente);
                await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
            }

            return Resultado.Ok();
        }

        if (existente is null)
        {
            var creado = BloqueoDocumento.Crear(empresaId, tipo, fecha.Value, _reloj);
            if (creado.EsFallo)
            {
                return Resultado.Fallo(creado.Error);
            }

            _repositorio.Agregar(creado.Valor);
        }
        else
        {
            existente.EstablecerFecha(fecha.Value, _reloj);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }
}
