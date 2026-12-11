using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Terceros.Aplicacion;

/// <summary>Vista de un tipo de tercero.</summary>
public sealed record CategoriaTerceroDto(Guid Id, string Nombre, AmbitoCategoria Ambito, bool Activo)
{
    public static CategoriaTerceroDto Desde(CategoriaTercero t) => new(t.Id, t.Nombre, t.Ambito, t.Activo);
}

/// <summary>Datos para crear o editar un tipo de tercero.</summary>
public sealed record DatosCategoriaTercero(string Nombre, AmbitoCategoria Ambito);

/// <summary>Repositorio de tipos de tercero (maestro de clasificación de clientes y proveedores).</summary>
public interface IRepositorioCategoriasTercero
{
    Task<IReadOnlyList<CategoriaTercero>> ListarAsync(Guid grupoId, AmbitoCategoria? ambito, bool soloActivos, CancellationToken ct = default);

    Task<CategoriaTercero?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default);

    Task<bool> ExisteNombreAsync(Guid grupoId, string nombre, Guid? exceptoId, CancellationToken ct = default);

    /// <summary>
    /// ¿Existe una categoría <b>activa</b> con ese nombre que aplique al lado indicado (<paramref name="lado"/>
    /// = Cliente o Proveedor; las de ámbito <see cref="AmbitoCategoria.Ambos"/> cuentan para los dos)?
    /// </summary>
    Task<bool> ExisteCategoriaActivaAsync(Guid grupoId, string nombre, AmbitoCategoria lado, CancellationToken ct = default);

    void Agregar(CategoriaTercero tipo);

    void Eliminar(CategoriaTercero tipo);
}

/// <summary>
/// Comprueba que el tipo (categoría) asignado a un cliente o proveedor existe en el maestro
/// <see cref="CategoriaTercero"/> y está activo para ese lado. Un tipo vacío es válido (sin clasificar).
/// Centraliza la validación que comparten los casos de uso de alta y edición de clientes y proveedores.
/// </summary>
internal static class ValidacionTipoTercero
{
    public static async Task<Resultado> ComprobarAsync(
        IRepositorioCategoriasTercero categorias, Guid grupoId, string? tipo, AmbitoCategoria lado, CancellationToken ct)
    {
        var limpio = tipo?.Trim();
        if (string.IsNullOrWhiteSpace(limpio))
        {
            return Resultado.Ok();
        }

        if (await categorias.ExisteCategoriaActivaAsync(grupoId, limpio, lado, ct).ConfigureAwait(false))
        {
            return Resultado.Ok();
        }

        var cual = lado == AmbitoCategoria.Cliente ? "cliente" : "proveedor";
        return Resultado.Fallo(Error.Validacion(
            $"{cual}.tipo_desconocido",
            $"El tipo «{limpio}» no existe en el maestro de tipos de {cual} o está inactivo. Créalo primero o deja el tipo vacío."));
    }
}

/// <summary>Caso de uso: listar los tipos de tercero (opcionalmente de un ámbito y solo activos).</summary>
public sealed class ListarCategoriasTercero
{
    private readonly IRepositorioCategoriasTercero _repositorio;

    public ListarCategoriasTercero(IRepositorioCategoriasTercero repositorio) => _repositorio = repositorio;

    public async Task<IReadOnlyList<CategoriaTerceroDto>> EjecutarAsync(Guid grupoId, AmbitoCategoria? ambito, bool soloActivos, CancellationToken ct = default)
    {
        var tipos = await _repositorio.ListarAsync(grupoId, ambito, soloActivos, ct).ConfigureAwait(false);
        return tipos.OrderBy(t => t.Nombre, StringComparer.OrdinalIgnoreCase).Select(CategoriaTerceroDto.Desde).ToList();
    }
}

/// <summary>Caso de uso: crear un tipo de tercero.</summary>
public sealed class CrearCategoriaTercero
{
    private readonly IRepositorioCategoriasTercero _repositorio;
    private readonly IUnidadDeTrabajoTerceros _unidad;
    private readonly IReloj _reloj;

    public CrearCategoriaTercero(IRepositorioCategoriasTercero repositorio, IUnidadDeTrabajoTerceros unidad, IReloj reloj)
    {
        _repositorio = repositorio;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<Resultado<CategoriaTerceroDto>> EjecutarAsync(Guid grupoId, DatosCategoriaTercero datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        var tipo = CategoriaTercero.Crear(grupoId, datos.Nombre, datos.Ambito, _reloj);
        if (tipo.EsFallo)
        {
            return Resultado.Fallo<CategoriaTerceroDto>(tipo.Error);
        }

        if (await _repositorio.ExisteNombreAsync(grupoId, tipo.Valor.Nombre, null, ct).ConfigureAwait(false))
        {
            return Resultado.Fallo<CategoriaTerceroDto>(Error.Validacion("tipo_tercero.duplicado", $"Ya existe un tipo «{tipo.Valor.Nombre}»."));
        }

        _repositorio.Agregar(tipo.Valor);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(CategoriaTerceroDto.Desde(tipo.Valor));
    }
}

/// <summary>Caso de uso: editar un tipo de tercero.</summary>
public sealed class ActualizarCategoriaTercero
{
    private readonly IRepositorioCategoriasTercero _repositorio;
    private readonly IUnidadDeTrabajoTerceros _unidad;
    private readonly IReloj _reloj;

    public ActualizarCategoriaTercero(IRepositorioCategoriasTercero repositorio, IUnidadDeTrabajoTerceros unidad, IReloj reloj)
    {
        _repositorio = repositorio;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<Resultado<CategoriaTerceroDto>> EjecutarAsync(Guid grupoId, Guid id, DatosCategoriaTercero datos, bool activo, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        var tipo = await _repositorio.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (tipo is null)
        {
            return Resultado.Fallo<CategoriaTerceroDto>(Error.NoEncontrado("tipo_tercero.no_encontrado", "No existe ese tipo."));
        }

        var nombre = datos.Nombre?.Trim();
        if (!string.IsNullOrWhiteSpace(nombre) && await _repositorio.ExisteNombreAsync(grupoId, nombre, id, ct).ConfigureAwait(false))
        {
            return Resultado.Fallo<CategoriaTerceroDto>(Error.Validacion("tipo_tercero.duplicado", $"Ya existe un tipo «{nombre}»."));
        }

        var r = tipo.Actualizar(datos.Nombre, datos.Ambito, activo, _reloj);
        if (r.EsFallo)
        {
            return Resultado.Fallo<CategoriaTerceroDto>(r.Error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(CategoriaTerceroDto.Desde(tipo));
    }
}

/// <summary>Caso de uso: eliminar un tipo de tercero.</summary>
public sealed class EliminarCategoriaTercero
{
    private readonly IRepositorioCategoriasTercero _repositorio;
    private readonly IUnidadDeTrabajoTerceros _unidad;

    public EliminarCategoriaTercero(IRepositorioCategoriasTercero repositorio, IUnidadDeTrabajoTerceros unidad)
    {
        _repositorio = repositorio;
        _unidad = unidad;
    }

    public async Task<Resultado> EjecutarAsync(Guid id, CancellationToken ct = default)
    {
        var tipo = await _repositorio.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (tipo is null)
        {
            return Resultado.Fallo(Error.NoEncontrado("tipo_tercero.no_encontrado", "No existe ese tipo."));
        }

        _repositorio.Eliminar(tipo);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }
}
