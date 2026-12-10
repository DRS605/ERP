using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Terceros.Aplicacion;

/// <summary>Vista de una zona/ruta de reparto.</summary>
public sealed record ZonaRepartoDto(Guid Id, string Nombre, string? Codigo, int? DiaReparto, int Orden, bool Activa)
{
    public static ZonaRepartoDto Desde(ZonaReparto z) => new(z.Id, z.Nombre, z.Codigo, z.DiaReparto, z.Orden, z.Activa);
}

/// <summary>Datos para crear o editar una zona/ruta de reparto.</summary>
public sealed record DatosZonaReparto(string Nombre, string? Codigo = null, int? DiaReparto = null, int Orden = 0, bool Activa = true);

/// <summary>Repositorio de zonas/rutas de reparto (maestro del grupo).</summary>
public interface IRepositorioZonasReparto
{
    Task<IReadOnlyList<ZonaReparto>> ListarAsync(Guid grupoId, bool soloActivas, CancellationToken ct = default);

    Task<ZonaReparto?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default);

    Task<bool> ExisteNombreAsync(Guid grupoId, string nombre, Guid? exceptoId, CancellationToken ct = default);

    void Agregar(ZonaReparto zona);

    void Eliminar(ZonaReparto zona);
}

/// <summary>Caso de uso: listar las zonas/rutas de reparto.</summary>
public sealed class ListarZonasReparto
{
    private readonly IRepositorioZonasReparto _repositorio;

    public ListarZonasReparto(IRepositorioZonasReparto repositorio) => _repositorio = repositorio;

    public async Task<IReadOnlyList<ZonaRepartoDto>> EjecutarAsync(Guid grupoId, bool soloActivas, CancellationToken ct = default)
    {
        var zonas = await _repositorio.ListarAsync(grupoId, soloActivas, ct).ConfigureAwait(false);
        return zonas
            .OrderBy(z => z.Orden)
            .ThenBy(z => z.Nombre, StringComparer.OrdinalIgnoreCase)
            .Select(ZonaRepartoDto.Desde)
            .ToList();
    }
}

/// <summary>Caso de uso: crear una zona/ruta de reparto.</summary>
public sealed class CrearZonaReparto
{
    private readonly IRepositorioZonasReparto _repositorio;
    private readonly IUnidadDeTrabajoTerceros _unidad;
    private readonly IReloj _reloj;

    public CrearZonaReparto(IRepositorioZonasReparto repositorio, IUnidadDeTrabajoTerceros unidad, IReloj reloj)
    {
        _repositorio = repositorio;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<Resultado<ZonaRepartoDto>> EjecutarAsync(Guid grupoId, DatosZonaReparto datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        var zona = ZonaReparto.Crear(grupoId, datos.Nombre, datos.Codigo, datos.DiaReparto, datos.Orden, _reloj);
        if (zona.EsFallo)
        {
            return Resultado.Fallo<ZonaRepartoDto>(zona.Error);
        }

        if (await _repositorio.ExisteNombreAsync(grupoId, zona.Valor.Nombre, null, ct).ConfigureAwait(false))
        {
            return Resultado.Fallo<ZonaRepartoDto>(Error.Validacion("zona_reparto.duplicada", $"Ya existe una zona/ruta «{zona.Valor.Nombre}»."));
        }

        _repositorio.Agregar(zona.Valor);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(ZonaRepartoDto.Desde(zona.Valor));
    }
}

/// <summary>Caso de uso: editar una zona/ruta de reparto.</summary>
public sealed class ActualizarZonaReparto
{
    private readonly IRepositorioZonasReparto _repositorio;
    private readonly IUnidadDeTrabajoTerceros _unidad;
    private readonly IReloj _reloj;

    public ActualizarZonaReparto(IRepositorioZonasReparto repositorio, IUnidadDeTrabajoTerceros unidad, IReloj reloj)
    {
        _repositorio = repositorio;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<Resultado<ZonaRepartoDto>> EjecutarAsync(Guid grupoId, Guid id, DatosZonaReparto datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        var zona = await _repositorio.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (zona is null)
        {
            return Resultado.Fallo<ZonaRepartoDto>(Error.NoEncontrado("zona_reparto.no_encontrada", "No existe esa zona/ruta."));
        }

        var nombre = datos.Nombre?.Trim();
        if (!string.IsNullOrWhiteSpace(nombre) && await _repositorio.ExisteNombreAsync(grupoId, nombre, id, ct).ConfigureAwait(false))
        {
            return Resultado.Fallo<ZonaRepartoDto>(Error.Validacion("zona_reparto.duplicada", $"Ya existe una zona/ruta «{nombre}»."));
        }

        var r = zona.Actualizar(datos.Nombre, datos.Codigo, datos.DiaReparto, datos.Orden, datos.Activa, _reloj);
        if (r.EsFallo)
        {
            return Resultado.Fallo<ZonaRepartoDto>(r.Error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(ZonaRepartoDto.Desde(zona));
    }
}

/// <summary>Caso de uso: eliminar una zona/ruta de reparto.</summary>
public sealed class EliminarZonaReparto
{
    private readonly IRepositorioZonasReparto _repositorio;
    private readonly IUnidadDeTrabajoTerceros _unidad;

    public EliminarZonaReparto(IRepositorioZonasReparto repositorio, IUnidadDeTrabajoTerceros unidad)
    {
        _repositorio = repositorio;
        _unidad = unidad;
    }

    public async Task<Resultado> EjecutarAsync(Guid id, CancellationToken ct = default)
    {
        var zona = await _repositorio.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (zona is null)
        {
            return Resultado.Fallo(Error.NoEncontrado("zona_reparto.no_encontrada", "No existe esa zona/ruta."));
        }

        _repositorio.Eliminar(zona);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }
}
