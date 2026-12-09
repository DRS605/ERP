using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Catalogo.Aplicacion;

/// <summary>Vista de una característica del catálogo (eje de variante con sus valores permitidos).</summary>
public sealed record CaracteristicaDto(Guid Id, string Nombre, IReadOnlyList<string> Valores, bool Activa)
{
    public static CaracteristicaDto Desde(Caracteristica c) => new(c.Id, c.Nombre, c.Valores, c.Activa);
}

/// <summary>Datos para crear o actualizar una característica.</summary>
public sealed record DatosCaracteristica(string? Nombre, IReadOnlyList<string>? Valores, bool Activa = true);

/// <summary>Repositorio de características del catálogo.</summary>
public interface IRepositorioCaracteristicas
{
    Task<Caracteristica?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default);

    Task<IReadOnlyList<Caracteristica>> ListarAsync(Guid grupoId, CancellationToken ct = default);

    void Agregar(Caracteristica c);

    void Eliminar(Caracteristica c);
}

/// <summary>Caso de uso: listar las características del catálogo.</summary>
public sealed class ListarCaracteristicas
{
    private readonly IRepositorioCaracteristicas _repo;

    public ListarCaracteristicas(IRepositorioCaracteristicas repo) => _repo = repo;

    public async Task<IReadOnlyList<CaracteristicaDto>> EjecutarAsync(Guid grupoId, CancellationToken ct = default) =>
        (await _repo.ListarAsync(grupoId, ct).ConfigureAwait(false)).Select(CaracteristicaDto.Desde).ToList();
}

/// <summary>Caso de uso: crear una característica.</summary>
public sealed class CrearCaracteristica
{
    private readonly IRepositorioCaracteristicas _repo;
    private readonly IUnidadDeTrabajoCatalogo _uow;
    private readonly IReloj _reloj;

    public CrearCaracteristica(IRepositorioCaracteristicas repo, IUnidadDeTrabajoCatalogo uow, IReloj reloj)
    {
        _repo = repo;
        _uow = uow;
        _reloj = reloj;
    }

    public async Task<Resultado<CaracteristicaDto>> EjecutarAsync(Guid grupoId, DatosCaracteristica datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        var creada = Caracteristica.Crear(grupoId, datos.Nombre, datos.Valores, _reloj);
        if (creada.EsFallo)
        {
            return Resultado.Fallo<CaracteristicaDto>(creada.Error);
        }

        _repo.Agregar(creada.Valor);
        await _uow.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(CaracteristicaDto.Desde(creada.Valor));
    }
}

/// <summary>Caso de uso: actualizar una característica.</summary>
public sealed class ActualizarCaracteristica
{
    private readonly IRepositorioCaracteristicas _repo;
    private readonly IUnidadDeTrabajoCatalogo _uow;
    private readonly IReloj _reloj;

    public ActualizarCaracteristica(IRepositorioCaracteristicas repo, IUnidadDeTrabajoCatalogo uow, IReloj reloj)
    {
        _repo = repo;
        _uow = uow;
        _reloj = reloj;
    }

    public async Task<Resultado<CaracteristicaDto>> EjecutarAsync(Guid id, DatosCaracteristica datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        var c = await _repo.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (c is null)
        {
            return Resultado.Fallo<CaracteristicaDto>(Error.NoEncontrado("caracteristica.no_encontrada", "La característica no existe."));
        }

        var r = c.Actualizar(datos.Nombre, datos.Valores, datos.Activa, _reloj);
        if (r.EsFallo)
        {
            return Resultado.Fallo<CaracteristicaDto>(r.Error);
        }

        await _uow.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(CaracteristicaDto.Desde(c));
    }
}

/// <summary>Caso de uso: eliminar una característica.</summary>
public sealed class EliminarCaracteristica
{
    private readonly IRepositorioCaracteristicas _repo;
    private readonly IUnidadDeTrabajoCatalogo _uow;

    public EliminarCaracteristica(IRepositorioCaracteristicas repo, IUnidadDeTrabajoCatalogo uow)
    {
        _repo = repo;
        _uow = uow;
    }

    public async Task<Resultado> EjecutarAsync(Guid id, CancellationToken ct = default)
    {
        var c = await _repo.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (c is null)
        {
            return Resultado.Fallo(Error.NoEncontrado("caracteristica.no_encontrada", "La característica no existe."));
        }

        _repo.Eliminar(c);
        await _uow.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }
}
