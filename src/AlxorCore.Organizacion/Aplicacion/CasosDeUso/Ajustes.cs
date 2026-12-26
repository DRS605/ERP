using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;

namespace AlxorCore.Organizacion.Aplicacion.CasosDeUso;

/// <summary>
/// Un ajuste del catálogo con sus valores resueltos: el del catálogo, el de grupo, el override de la empresa
/// (si lo hay) y el <b>valor efectivo</b> resultante de la cascada empresa → grupo → defecto.
/// </summary>
public sealed record AjusteDto(
    string Clave,
    string Seccion,
    string Tipo,
    string Descripcion,
    string ValorPorDefecto,
    string? ValorGrupo,
    string? ValorEmpresa,
    string ValorEfectivo)
{
    /// <summary>Valores admitidos cuando se elige de una lista.</summary>
    public IReadOnlyList<OpcionAjuste> Opciones { get; init; } = [];
}

/// <summary>Ámbito en el que se fija (o elimina) el valor de un ajuste.</summary>
public enum AmbitoAjuste
{
    Grupo,
    Empresa,
}

/// <summary>Repositorio de ajustes (valores de grupo y overrides de empresa).</summary>
public interface IRepositorioAjustes
{
    void Agregar(Ajuste ajuste);

    void Eliminar(Ajuste ajuste);

    Task<Ajuste?> ObtenerAsync(Guid grupoId, Guid? empresaId, string clave, CancellationToken ct = default);

    /// <summary>Todas las filas (valores de grupo y de empresa) del grupo.</summary>
    Task<IReadOnlyList<Ajuste>> ListarAsync(Guid grupoId, CancellationToken ct = default);
}

/// <summary>
/// Caso de uso: consultar y fijar los <b>ajustes</b> de la instalación. La lista siempre devuelve todo el
/// catálogo con su valor efectivo resuelto; guardar/eliminar actúa sobre el ámbito indicado (grupo o la
/// empresa activa) sin afectar al otro.
/// </summary>
public sealed class GestionAjustes
{
    private readonly IRepositorioAjustes _repositorio;
    private readonly IUnidadDeTrabajoOrganizacion _unidad;
    private readonly IReloj _reloj;

    public GestionAjustes(IRepositorioAjustes repositorio, IUnidadDeTrabajoOrganizacion unidad, IReloj reloj)
    {
        _repositorio = repositorio;
        _unidad = unidad;
        _reloj = reloj;
    }

    /// <summary>Catálogo completo con valor de grupo, override de la empresa activa y valor efectivo.</summary>
    public async Task<IReadOnlyList<AjusteDto>> ListarAsync(Guid grupoId, Guid? empresaId, CancellationToken ct = default)
    {
        var filas = await _repositorio.ListarAsync(grupoId, ct).ConfigureAwait(false);
        var deGrupo = filas.Where(a => a.EmpresaId is null).ToDictionary(a => a.Clave, a => a.Valor, StringComparer.Ordinal);
        var deEmpresa = empresaId is null
            ? new Dictionary<string, string>(StringComparer.Ordinal)
            : filas.Where(a => a.EmpresaId == empresaId).ToDictionary(a => a.Clave, a => a.Valor, StringComparer.Ordinal);

        return CatalogoAjustes.Definiciones.Select(def =>
        {
            deGrupo.TryGetValue(def.Clave, out var valorGrupo);
            deEmpresa.TryGetValue(def.Clave, out var valorEmpresa);
            var efectivo = valorEmpresa ?? valorGrupo ?? def.ValorPorDefecto;
            return new AjusteDto(def.Clave, def.Seccion, def.Tipo.ToString(), def.Descripcion, def.ValorPorDefecto, valorGrupo, valorEmpresa, efectivo) { Opciones = def.Opciones };
        }).ToList();
    }

    /// <summary>Fija (crea o actualiza) el valor de un ajuste en el ámbito indicado.</summary>
    public async Task<Resultado> GuardarAsync(Guid grupoId, Guid? empresaActivaId, AmbitoAjuste ambito, string? clave, string? valor, CancellationToken ct = default)
    {
        if (CatalogoAjustes.Buscar(clave) is null)
        {
            return Resultado.Fallo(Error.Validacion("ajuste.clave_desconocida", "El ajuste indicado no existe en el catálogo."));
        }

        var empresaId = ResolverAmbito(ambito, empresaActivaId);
        if (ambito == AmbitoAjuste.Empresa && empresaId is null)
        {
            return Resultado.Fallo(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa para fijar un ajuste de empresa."));
        }

        var existente = await _repositorio.ObtenerAsync(grupoId, empresaId, clave!, ct).ConfigureAwait(false);
        if (existente is null)
        {
            var creado = Ajuste.Crear(grupoId, empresaId, clave, valor, _reloj);
            if (creado.EsFallo)
            {
                return Resultado.Fallo(creado.Error);
            }

            _repositorio.Agregar(creado.Valor);
        }
        else
        {
            var r = existente.EstablecerValor(valor, _reloj);
            if (r.EsFallo)
            {
                return r;
            }
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }

    /// <summary>Elimina el valor del ámbito indicado (revierte al valor de grupo o al del catálogo).</summary>
    public async Task<Resultado> EliminarAsync(Guid grupoId, Guid? empresaActivaId, AmbitoAjuste ambito, string? clave, CancellationToken ct = default)
    {
        if (CatalogoAjustes.Buscar(clave) is null)
        {
            return Resultado.Fallo(Error.Validacion("ajuste.clave_desconocida", "El ajuste indicado no existe en el catálogo."));
        }

        var empresaId = ResolverAmbito(ambito, empresaActivaId);
        if (ambito == AmbitoAjuste.Empresa && empresaId is null)
        {
            return Resultado.Fallo(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa para eliminar un ajuste de empresa."));
        }

        var existente = await _repositorio.ObtenerAsync(grupoId, empresaId, clave!, ct).ConfigureAwait(false);
        if (existente is not null)
        {
            _repositorio.Eliminar(existente);
            await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        }

        return Resultado.Ok();
    }

    private static Guid? ResolverAmbito(AmbitoAjuste ambito, Guid? empresaActivaId) =>
        ambito == AmbitoAjuste.Empresa ? empresaActivaId : null;
}
