using AlxorCore.Aprobaciones.Dominio;
using AlxorCore.Nucleo.Aplicacion;

namespace AlxorCore.Aprobaciones.Aplicacion;

/// <summary>Vista de una regla de aprobación.</summary>
public sealed record ReglaAprobacionDto(Guid Id, string TipoDocumento, decimal UmbralImporte, bool Activa)
{
    /// <summary>Cómo se llama el documento en pantalla.</summary>
    public string TipoNombre { get; init; } = string.Empty;

    public Guid? CentroCosteId { get; init; }

    public string? CentroCoste { get; init; }

    public IReadOnlyList<NivelAprobacion> Niveles { get; init; } = [];

    public static ReglaAprobacionDto Desde(ReglaAprobacion r, IReadOnlyDictionary<Guid, string>? centros = null) => new(r.Id, r.TipoDocumento, r.UmbralImporte, r.Activa)
    {
        TipoNombre = TiposAprobacion.Nombre(r.TipoDocumento), CentroCosteId = r.CentroCosteId, CentroCoste = r.CentroCosteId is { } c ? centros?.GetValueOrDefault(c) : null, Niveles = r.Niveles,
    };
}

/// <summary>Una firma de la solicitud.</summary>
/// <param name="Estado">«Aprobado», «Rechazado», «Pendiente» (la que toca ahora), «EnEspera» (depende de las anteriores) o «SinFirmar» (se resolvió antes de llegar a ella).</param>
/// <param name="Aprobadores">Quiénes la pueden dar. Vacío = cualquier usuario con permiso para aprobar.</param>
/// <param name="EnNombreDe">El aprobador al que sustituía quien firmó.</param>
public sealed record PasoAprobacionDto(int Nivel, string? Nombre, string Estado, IReadOnlyList<string> Aprobadores, string? Firma, string? EnNombreDe, DateTimeOffset? En, string? Comentario);

/// <summary>Vista de una solicitud de aprobación.</summary>
public sealed record SolicitudAprobacionDto(
    Guid Id, string TipoDocumento, Guid DocumentoId, string Referencia, decimal Importe,
    Guid SolicitanteUsuarioId, string Estado, Guid? AprobadorUsuarioId, string? Motivo,
    DateTimeOffset CreadoEn, DateTimeOffset? ResueltaEn)
{
    public string TipoNombre { get; init; } = string.Empty;

    public string? SolicitanteNombre { get; init; }

    public Guid? CentroCosteId { get; init; }

    public string? CentroCoste { get; init; }

    public IReadOnlyList<PasoAprobacionDto> Pasos { get; init; } = [];

    /// <summary>¿Puede dar ahora la firma quien la mira?</summary>
    public bool PuedoResolver { get; init; }

    /// <summary>Por qué el documento no ha podido seguir adelante después de aprobarlo.</summary>
    public string? Incidencia { get; init; }
}

/// <summary>Qué solicitudes se listan.</summary>
public sealed record FiltroSolicitudes(string? Estado = null, string? Tipo = null, string? Texto = null, DateOnly? Desde = null, DateOnly? Hasta = null, bool PorFirmar = false, bool Mias = false);

/// <summary>Vista de una sustitución.</summary>
public sealed record SustitucionDto(Guid Id, Guid UsuarioId, string Usuario, Guid SustitutoId, string Sustituto, DateOnly Desde, DateOnly Hasta, bool Vigente);

/// <summary>Unidad de trabajo del módulo Aprobaciones.</summary>
public interface IUnidadDeTrabajoAprobaciones : IUnidadDeTrabajo;

/// <summary>Repositorio de reglas de aprobación.</summary>
public interface IRepositorioReglas
{
    Task<ReglaAprobacion?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default);

    /// <summary>Las de un tipo de documento: la general y las de cada centro.</summary>
    Task<IReadOnlyList<ReglaAprobacion>> DeTipoAsync(Guid empresaId, string tipoDocumento, CancellationToken ct = default);

    Task<IReadOnlyList<ReglaAprobacion>> ListarAsync(Guid empresaId, CancellationToken ct = default);

    void Agregar(ReglaAprobacion regla);

    void Eliminar(ReglaAprobacion regla);
}

/// <summary>Repositorio de solicitudes de aprobación.</summary>
public interface IRepositorioSolicitudes
{
    Task<SolicitudAprobacion?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default);

    void Agregar(SolicitudAprobacion solicitud);

    /// <summary>Las más recientes que cumplen el filtro.</summary>
    /// <param name="solicitante">Solo las que pidió ese usuario.</param>
    Task<IReadOnlyList<SolicitudAprobacion>> ListarAsync(Guid empresaId, FiltroSolicitudes filtro, Guid? solicitante, int maximo, CancellationToken ct = default);

    /// <summary>Todas las de un documento, de la más antigua a la más reciente.</summary>
    Task<IReadOnlyList<SolicitudAprobacion>> DeDocumentoAsync(Guid empresaId, string tipoDocumento, Guid documentoId, CancellationToken ct = default);

    /// <summary>Las que tiene por resolver un documento, para cambiarlas.</summary>
    Task<IReadOnlyList<SolicitudAprobacion>> PendientesDeAsync(Guid empresaId, string tipoDocumento, Guid documentoId, CancellationToken ct = default);
}

/// <summary>Repositorio de sustituciones.</summary>
public interface IRepositorioSustituciones
{
    Task<SustitucionAprobador?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default);

    /// <summary>Las que no han terminado antes de ese día.</summary>
    Task<IReadOnlyList<SustitucionAprobador>> DesdeAsync(Guid empresaId, DateOnly dia, CancellationToken ct = default);

    void Agregar(SustitucionAprobador sustitucion);

    void Eliminar(SustitucionAprobador sustitucion);
}

/// <summary>Avisa a los usuarios de lo que tienen por aprobar y de cómo ha ido lo que pidieron.</summary>
public interface IAvisosDeAprobacion
{
    Task AvisarAsync(SolicitudAprobacion solicitud, Guid de, IReadOnlyCollection<Guid> para, string asunto, string mensaje, CancellationToken ct = default);
}
