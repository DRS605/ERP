using AlxorCore.Analitica.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Analitica.Aplicacion;

/// <summary>Vista de un centro de coste.</summary>
public sealed record CentroCosteDto(Guid Id, string Codigo, string Nombre, bool Activo)
{
    public static CentroCosteDto Desde(CentroCoste c) => new(c.Id, c.Codigo, c.Nombre, c.Activo);
}

/// <summary>Unidad de trabajo del módulo Analítica.</summary>
public interface IUnidadDeTrabajoAnalitica : IUnidadDeTrabajo;

/// <summary>Repositorio de centros de coste.</summary>
public interface IRepositorioCentrosCoste
{
    Task<IReadOnlyList<CentroCoste>> ListarAsync(Guid empresaId, bool soloActivos, CancellationToken ct = default);

    Task<CentroCoste?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default);

    Task<bool> ExisteCodigoAsync(Guid empresaId, string codigo, Guid? exceptoId, CancellationToken ct = default);

    void Agregar(CentroCoste centro);
}

/// <summary>Caso de uso: listar los centros de coste de la empresa.</summary>
public sealed class ListarCentrosCoste
{
    private readonly IRepositorioCentrosCoste _repositorio;

    public ListarCentrosCoste(IRepositorioCentrosCoste repositorio) => _repositorio = repositorio;

    public async Task<IReadOnlyList<CentroCosteDto>> EjecutarAsync(Guid empresaId, bool soloActivos, CancellationToken ct = default)
    {
        var centros = await _repositorio.ListarAsync(empresaId, soloActivos, ct).ConfigureAwait(false);
        return centros.OrderBy(c => c.Codigo).Select(CentroCosteDto.Desde).ToList();
    }
}

/// <summary>Datos para crear o editar un centro de coste.</summary>
public sealed record DatosCentroCoste(string Codigo, string Nombre, bool Activo);

/// <summary>Caso de uso: crear un centro de coste.</summary>
public sealed class CrearCentroCoste
{
    private readonly IRepositorioCentrosCoste _repositorio;
    private readonly IUnidadDeTrabajoAnalitica _unidad;
    private readonly IReloj _reloj;

    public CrearCentroCoste(IRepositorioCentrosCoste repositorio, IUnidadDeTrabajoAnalitica unidad, IReloj reloj)
    {
        _repositorio = repositorio;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<Resultado<CentroCosteDto>> EjecutarAsync(Guid empresaId, DatosCentroCoste datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        var centro = CentroCoste.Crear(empresaId, datos.Codigo, datos.Nombre, _reloj);
        if (centro.EsFallo)
        {
            return Resultado.Fallo<CentroCosteDto>(centro.Error);
        }

        if (await _repositorio.ExisteCodigoAsync(empresaId, centro.Valor.Codigo, null, ct).ConfigureAwait(false))
        {
            return Resultado.Fallo<CentroCosteDto>(Error.Validacion("centro.codigo_duplicado", $"Ya existe un centro con el código «{centro.Valor.Codigo}»."));
        }

        _repositorio.Agregar(centro.Valor);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(CentroCosteDto.Desde(centro.Valor));
    }
}

/// <summary>Caso de uso: editar un centro de coste (código, nombre, activo).</summary>
public sealed class ActualizarCentroCoste
{
    private readonly IRepositorioCentrosCoste _repositorio;
    private readonly IUnidadDeTrabajoAnalitica _unidad;
    private readonly IReloj _reloj;

    public ActualizarCentroCoste(IRepositorioCentrosCoste repositorio, IUnidadDeTrabajoAnalitica unidad, IReloj reloj)
    {
        _repositorio = repositorio;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<Resultado<CentroCosteDto>> EjecutarAsync(Guid empresaId, Guid id, DatosCentroCoste datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        var centro = await _repositorio.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false);
        if (centro is null)
        {
            return Resultado.Fallo<CentroCosteDto>(Error.NoEncontrado("centro.no_encontrado", "No existe ese centro de coste."));
        }

        var codigo = datos.Codigo?.Trim().ToUpperInvariant();
        if (!string.IsNullOrWhiteSpace(codigo) && await _repositorio.ExisteCodigoAsync(empresaId, codigo, id, ct).ConfigureAwait(false))
        {
            return Resultado.Fallo<CentroCosteDto>(Error.Validacion("centro.codigo_duplicado", $"Ya existe un centro con el código «{codigo}»."));
        }

        var act = centro.Actualizar(datos.Codigo, datos.Nombre, datos.Activo, _reloj);
        if (act.EsFallo)
        {
            return Resultado.Fallo<CentroCosteDto>(act.Error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(CentroCosteDto.Desde(centro));
    }
}
