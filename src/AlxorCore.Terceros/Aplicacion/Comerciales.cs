using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Terceros.Aplicacion;

/// <summary>Vista de un comercial/agente.</summary>
public sealed record ComercialDto(Guid Id, string Nombre, string? Email, decimal ComisionPorcentaje, bool Activo)
{
    public static ComercialDto Desde(Comercial c) => new(c.Id, c.Nombre, c.Email, c.ComisionPorcentaje, c.Activo);
}

/// <summary>Datos para crear o editar un comercial.</summary>
public sealed record DatosComercial(string Nombre, string? Email, decimal ComisionPorcentaje);

/// <summary>Repositorio de comerciales (maestro de agentes del grupo).</summary>
public interface IRepositorioComerciales
{
    Task<IReadOnlyList<Comercial>> ListarAsync(Guid grupoId, bool soloActivos, CancellationToken ct = default);

    Task<Comercial?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default);

    Task<bool> ExisteNombreAsync(Guid grupoId, string nombre, Guid? exceptoId, CancellationToken ct = default);

    void Agregar(Comercial comercial);

    void Eliminar(Comercial comercial);
}

/// <summary>Caso de uso: listar los comerciales.</summary>
public sealed class ListarComerciales
{
    private readonly IRepositorioComerciales _repositorio;

    public ListarComerciales(IRepositorioComerciales repositorio) => _repositorio = repositorio;

    public async Task<IReadOnlyList<ComercialDto>> EjecutarAsync(Guid grupoId, bool soloActivos, CancellationToken ct = default)
    {
        var comerciales = await _repositorio.ListarAsync(grupoId, soloActivos, ct).ConfigureAwait(false);
        return comerciales.OrderBy(c => c.Nombre, StringComparer.OrdinalIgnoreCase).Select(ComercialDto.Desde).ToList();
    }
}

/// <summary>Caso de uso: crear un comercial.</summary>
public sealed class CrearComercial
{
    private readonly IRepositorioComerciales _repositorio;
    private readonly IUnidadDeTrabajoTerceros _unidad;
    private readonly IReloj _reloj;

    public CrearComercial(IRepositorioComerciales repositorio, IUnidadDeTrabajoTerceros unidad, IReloj reloj)
    {
        _repositorio = repositorio;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<Resultado<ComercialDto>> EjecutarAsync(Guid grupoId, DatosComercial datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        var comercial = Comercial.Crear(grupoId, datos.Nombre, datos.Email, datos.ComisionPorcentaje, _reloj);
        if (comercial.EsFallo)
        {
            return Resultado.Fallo<ComercialDto>(comercial.Error);
        }

        if (await _repositorio.ExisteNombreAsync(grupoId, comercial.Valor.Nombre, null, ct).ConfigureAwait(false))
        {
            return Resultado.Fallo<ComercialDto>(Error.Validacion("comercial.duplicado", $"Ya existe un comercial «{comercial.Valor.Nombre}»."));
        }

        _repositorio.Agregar(comercial.Valor);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(ComercialDto.Desde(comercial.Valor));
    }
}

/// <summary>Caso de uso: editar un comercial.</summary>
public sealed class ActualizarComercial
{
    private readonly IRepositorioComerciales _repositorio;
    private readonly IUnidadDeTrabajoTerceros _unidad;
    private readonly IReloj _reloj;

    public ActualizarComercial(IRepositorioComerciales repositorio, IUnidadDeTrabajoTerceros unidad, IReloj reloj)
    {
        _repositorio = repositorio;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<Resultado<ComercialDto>> EjecutarAsync(Guid grupoId, Guid id, DatosComercial datos, bool activo, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        var comercial = await _repositorio.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (comercial is null)
        {
            return Resultado.Fallo<ComercialDto>(Error.NoEncontrado("comercial.no_encontrado", "No existe ese comercial."));
        }

        var nombre = datos.Nombre?.Trim();
        if (!string.IsNullOrWhiteSpace(nombre) && await _repositorio.ExisteNombreAsync(grupoId, nombre, id, ct).ConfigureAwait(false))
        {
            return Resultado.Fallo<ComercialDto>(Error.Validacion("comercial.duplicado", $"Ya existe un comercial «{nombre}»."));
        }

        var r = comercial.Actualizar(datos.Nombre, datos.Email, datos.ComisionPorcentaje, activo, _reloj);
        if (r.EsFallo)
        {
            return Resultado.Fallo<ComercialDto>(r.Error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(ComercialDto.Desde(comercial));
    }
}

/// <summary>Caso de uso: eliminar un comercial.</summary>
public sealed class EliminarComercial
{
    private readonly IRepositorioComerciales _repositorio;
    private readonly IUnidadDeTrabajoTerceros _unidad;

    public EliminarComercial(IRepositorioComerciales repositorio, IUnidadDeTrabajoTerceros unidad)
    {
        _repositorio = repositorio;
        _unidad = unidad;
    }

    public async Task<Resultado> EjecutarAsync(Guid id, CancellationToken ct = default)
    {
        var comercial = await _repositorio.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (comercial is null)
        {
            return Resultado.Fallo(Error.NoEncontrado("comercial.no_encontrado", "No existe ese comercial."));
        }

        _repositorio.Eliminar(comercial);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }
}
