using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Catalogo.Aplicacion;

/// <summary>Vista de un tipo impositivo (porcentaje vigente por centro y fecha, con su cableado fiscal-contable).</summary>
public sealed record TipoImpositivoDto(
    Guid Id,
    Guid TipoIvaId,
    Guid? CentroId,
    DateOnly FechaAplicacion,
    int Orden,
    decimal PorcentajeIva,
    decimal PorcentajeRecargo,
    TerritorioIva Territorio,
    RegimenIva Regimen,
    LibroIva Libro,
    bool EsDeducible,
    bool EsOperacionAsimilada,
    string? CuentaIva,
    string? CuentaRecargo,
    string? CuentaGastosIngresos)
{
    public static TipoImpositivoDto Desde(TipoImpositivo t) => new(
        t.Id, t.TipoIvaId, t.CentroId, t.FechaAplicacion, t.Orden, t.PorcentajeIva, t.PorcentajeRecargo,
        t.Territorio, t.Regimen, t.Libro, t.EsDeducible, t.EsOperacionAsimilada, t.CuentaIva, t.CuentaRecargo, t.CuentaGastosIngresos);
}

/// <summary>Datos para crear o actualizar un tipo impositivo.</summary>
public sealed record DatosTipoImpositivo(
    Guid? CentroId,
    DateOnly FechaAplicacion,
    int Orden,
    decimal PorcentajeIva,
    decimal PorcentajeRecargo,
    TerritorioIva Territorio,
    RegimenIva Regimen,
    LibroIva Libro,
    bool EsDeducible = true,
    bool EsOperacionAsimilada = false,
    string? CuentaIva = null,
    string? CuentaRecargo = null,
    string? CuentaGastosIngresos = null);

/// <summary>Repositorio de tipos impositivos.</summary>
public interface IRepositorioTiposImpositivos
{
    Task<TipoImpositivo?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default);

    Task<IReadOnlyList<TipoImpositivo>> ListarPorTipoIvaAsync(Guid tipoIvaId, CancellationToken ct = default);

    void Agregar(TipoImpositivo tipo);

    void Eliminar(TipoImpositivo tipo);
}

/// <summary>Resultado de resolver el tipo impositivo vigente (lo consumirá Facturación/Contabilidad).</summary>
public sealed record TipoImpositivoVigente(
    decimal PorcentajeIva,
    decimal PorcentajeRecargo,
    TerritorioIva Territorio,
    RegimenIva Regimen,
    LibroIva Libro,
    bool EsDeducible,
    string? CuentaIva,
    string? CuentaRecargo,
    string? CuentaGastosIngresos);

/// <summary>Caso de uso: listar los tipos impositivos de un tipo de IVA (todas sus versiones por centro y fecha).</summary>
public sealed class ListarTiposImpositivos
{
    private readonly IRepositorioTiposImpositivos _repo;

    public ListarTiposImpositivos(IRepositorioTiposImpositivos repo) => _repo = repo;

    public async Task<IReadOnlyList<TipoImpositivoDto>> EjecutarAsync(Guid tipoIvaId, CancellationToken ct = default)
    {
        var lista = await _repo.ListarPorTipoIvaAsync(tipoIvaId, ct).ConfigureAwait(false);
        return lista
            .OrderBy(t => t.CentroId.HasValue)              // general primero
            .ThenByDescending(t => t.FechaAplicacion)       // más reciente arriba
            .ThenBy(t => t.Orden)
            .Select(TipoImpositivoDto.Desde).ToList();
    }
}

/// <summary>Caso de uso: añadir un tipo impositivo a un tipo de IVA.</summary>
public sealed class CrearTipoImpositivo
{
    private readonly IRepositorioTiposIva _tiposIva;
    private readonly IRepositorioTiposImpositivos _repo;
    private readonly IUnidadDeTrabajoCatalogo _uow;
    private readonly IReloj _reloj;

    public CrearTipoImpositivo(IRepositorioTiposIva tiposIva, IRepositorioTiposImpositivos repo, IUnidadDeTrabajoCatalogo uow, IReloj reloj)
    {
        _tiposIva = tiposIva;
        _repo = repo;
        _uow = uow;
        _reloj = reloj;
    }

    public async Task<Resultado<TipoImpositivoDto>> EjecutarAsync(Guid empresaId, Guid tipoIvaId, DatosTipoImpositivo datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        var tipoIva = await _tiposIva.ObtenerPorIdAsync(tipoIvaId, ct).ConfigureAwait(false);
        if (tipoIva is null)
        {
            return Resultado.Fallo<TipoImpositivoDto>(Error.NoEncontrado("tipoiva.no_encontrado", "El tipo de IVA no existe."));
        }

        var creado = TipoImpositivo.Crear(empresaId, tipoIvaId, datos.CentroId, datos.FechaAplicacion, datos.Orden,
            datos.PorcentajeIva, datos.PorcentajeRecargo, datos.Territorio, datos.Regimen, datos.Libro,
            datos.EsDeducible, datos.EsOperacionAsimilada, datos.CuentaIva, datos.CuentaRecargo, datos.CuentaGastosIngresos, _reloj);
        if (creado.EsFallo)
        {
            return Resultado.Fallo<TipoImpositivoDto>(creado.Error);
        }

        _repo.Agregar(creado.Valor);
        await _uow.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(TipoImpositivoDto.Desde(creado.Valor));
    }
}

/// <summary>Caso de uso: actualizar un tipo impositivo.</summary>
public sealed class ActualizarTipoImpositivo
{
    private readonly IRepositorioTiposImpositivos _repo;
    private readonly IUnidadDeTrabajoCatalogo _uow;
    private readonly IReloj _reloj;

    public ActualizarTipoImpositivo(IRepositorioTiposImpositivos repo, IUnidadDeTrabajoCatalogo uow, IReloj reloj)
    {
        _repo = repo;
        _uow = uow;
        _reloj = reloj;
    }

    public async Task<Resultado<TipoImpositivoDto>> EjecutarAsync(Guid id, DatosTipoImpositivo datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        var tipo = await _repo.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (tipo is null)
        {
            return Resultado.Fallo<TipoImpositivoDto>(Error.NoEncontrado("tipoimpositivo.no_encontrado", "El tipo impositivo no existe."));
        }

        var r = tipo.Actualizar(datos.CentroId, datos.FechaAplicacion, datos.Orden, datos.PorcentajeIva, datos.PorcentajeRecargo,
            datos.Territorio, datos.Regimen, datos.Libro, datos.EsDeducible, datos.EsOperacionAsimilada,
            datos.CuentaIva, datos.CuentaRecargo, datos.CuentaGastosIngresos, _reloj);
        if (r.EsFallo)
        {
            return Resultado.Fallo<TipoImpositivoDto>(r.Error);
        }

        await _uow.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(TipoImpositivoDto.Desde(tipo));
    }
}

/// <summary>Caso de uso: eliminar un tipo impositivo.</summary>
public sealed class EliminarTipoImpositivo
{
    private readonly IRepositorioTiposImpositivos _repo;
    private readonly IUnidadDeTrabajoCatalogo _uow;

    public EliminarTipoImpositivo(IRepositorioTiposImpositivos repo, IUnidadDeTrabajoCatalogo uow)
    {
        _repo = repo;
        _uow = uow;
    }

    public async Task<Resultado> EjecutarAsync(Guid id, CancellationToken ct = default)
    {
        var tipo = await _repo.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (tipo is null)
        {
            return Resultado.Fallo(Error.NoEncontrado("tipoimpositivo.no_encontrado", "El tipo impositivo no existe."));
        }

        _repo.Eliminar(tipo);
        await _uow.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }
}

/// <summary>
/// Caso de uso: <b>resolver el tipo impositivo vigente</b> de un tipo de IVA en un centro y a una fecha.
/// Elige el de mayor <c>FechaAplicacion</c> ≤ fecha, prefiriendo el específico del centro sobre el
/// general. Es la pieza que usan Facturación y Contabilidad para tomar el porcentaje y las cuentas
/// correctos (incluido al refacturar operaciones antiguas, que toman el tipo que regía entonces).
/// </summary>
public sealed class ResolverTipoImpositivo
{
    private readonly IRepositorioTiposImpositivos _repo;

    public ResolverTipoImpositivo(IRepositorioTiposImpositivos repo) => _repo = repo;

    public async Task<TipoImpositivoVigente?> EjecutarAsync(Guid tipoIvaId, Guid? centroId, DateOnly fecha, LibroIva? libro = null, CancellationToken ct = default)
    {
        var todos = await _repo.ListarPorTipoIvaAsync(tipoIvaId, ct).ConfigureAwait(false);
        var candidato = todos
            .Where(t => t.FechaAplicacion <= fecha)
            .Where(t => t.CentroId == null || t.CentroId == centroId)
            .Where(t => libro is null || t.Libro == libro)
            .OrderByDescending(t => t.CentroId == centroId && centroId != null)  // específico del centro gana
            .ThenByDescending(t => t.FechaAplicacion)
            .ThenBy(t => t.Orden)
            .FirstOrDefault();

        return candidato is null
            ? null
            : new TipoImpositivoVigente(candidato.PorcentajeIva, candidato.PorcentajeRecargo, candidato.Territorio,
                candidato.Regimen, candidato.Libro, candidato.EsDeducible, candidato.CuentaIva, candidato.CuentaRecargo, candidato.CuentaGastosIngresos);
    }
}
