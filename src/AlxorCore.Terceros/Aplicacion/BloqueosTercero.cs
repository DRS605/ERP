using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Terceros.Aplicacion;

/// <summary>Bloqueo de un tercero por proceso en la empresa activa.</summary>
public sealed record BloqueoTerceroDto(Guid Id, Guid SujetoId, ProcesoBloqueado Proceso, string Motivo,
    DateOnly? FechaInicio, DateOnly? FechaFin, bool Activo)
{
    public static BloqueoTerceroDto Desde(BloqueoTercero b) =>
        new(b.Id, b.SujetoId, b.Proceso, b.Motivo, b.FechaInicio, b.FechaFin, b.Activo);
}

/// <summary>Datos para crear un bloqueo de tercero.</summary>
public sealed record DatosBloqueoTercero(ProcesoBloqueado Proceso, string? Motivo, DateOnly? FechaInicio = null, DateOnly? FechaFin = null);

/// <summary>Repositorio de bloqueos de tercero (escritura y lectura por sujeto).</summary>
public interface IRepositorioBloqueosTercero
{
    void Agregar(BloqueoTercero bloqueo);

    Task<BloqueoTercero?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default);

    Task<IReadOnlyList<BloqueoTerceroDto>> ListarPorSujetoAsync(Guid sujetoId, CancellationToken ct = default);
}

/// <summary>
/// Puerto de solo lectura que otros módulos (Facturación, Compras) usan para vetar operaciones con un
/// tercero bloqueado. Devuelve el motivo del primer bloqueo activo que aplique, o null si no hay ninguno.
/// La empresa activa la aplica el filtro multiempresa del contexto.
/// </summary>
public interface IBloqueosTercero
{
    Task<string?> MotivoBloqueoActivoAsync(Guid sujetoId, ProcesoBloqueado proceso, DateOnly fecha, CancellationToken ct = default);
}

/// <summary>Caso de uso: crea un bloqueo de tercero en la empresa activa.</summary>
public sealed class CrearBloqueoTercero
{
    private readonly IRepositorioBloqueosTercero _repo;
    private readonly IUnidadDeTrabajoTerceros _unidad;
    private readonly IReloj _reloj;

    public CrearBloqueoTercero(IRepositorioBloqueosTercero repo, IUnidadDeTrabajoTerceros unidad, IReloj reloj)
    {
        _repo = repo;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<Resultado<BloqueoTerceroDto>> EjecutarAsync(Guid empresaId, Guid sujetoId, DatosBloqueoTercero datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var creado = BloqueoTercero.Crear(empresaId, sujetoId, datos.Proceso, datos.Motivo, datos.FechaInicio, datos.FechaFin, _reloj);
        if (creado.EsFallo)
        {
            return Resultado.Fallo<BloqueoTerceroDto>(creado.Error);
        }

        _repo.Agregar(creado.Valor);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(BloqueoTerceroDto.Desde(creado.Valor));
    }
}

/// <summary>Caso de uso: lista los bloqueos de un tercero en la empresa activa.</summary>
public sealed class ListarBloqueosTercero
{
    private readonly IRepositorioBloqueosTercero _repo;

    public ListarBloqueosTercero(IRepositorioBloqueosTercero repo) => _repo = repo;

    public Task<IReadOnlyList<BloqueoTerceroDto>> EjecutarAsync(Guid sujetoId, CancellationToken ct = default) =>
        _repo.ListarPorSujetoAsync(sujetoId, ct);
}

/// <summary>Caso de uso: levanta (desactiva) un bloqueo de tercero.</summary>
public sealed class LevantarBloqueoTercero
{
    private readonly IRepositorioBloqueosTercero _repo;
    private readonly IUnidadDeTrabajoTerceros _unidad;
    private readonly IReloj _reloj;

    public LevantarBloqueoTercero(IRepositorioBloqueosTercero repo, IUnidadDeTrabajoTerceros unidad, IReloj reloj)
    {
        _repo = repo;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<Resultado<BloqueoTerceroDto>> EjecutarAsync(Guid bloqueoId, CancellationToken ct = default)
    {
        var bloqueo = await _repo.ObtenerPorIdAsync(bloqueoId, ct).ConfigureAwait(false);
        if (bloqueo is null)
        {
            return Resultado.Fallo<BloqueoTerceroDto>(Error.NoEncontrado("bloqueo.no_encontrado", "No se encontró el bloqueo."));
        }

        var r = bloqueo.Levantar(_reloj);
        if (r.EsFallo)
        {
            return Resultado.Fallo<BloqueoTerceroDto>(r.Error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(BloqueoTerceroDto.Desde(bloqueo));
    }
}
