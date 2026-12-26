using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Aprobaciones.Dominio;

/// <summary>Estado de una solicitud de aprobación.</summary>
public enum EstadoAprobacion
{
    /// <summary>Le falta alguna firma.</summary>
    Pendiente = 1,

    /// <summary>Aprobada: la operación puede continuar.</summary>
    Aprobada = 2,

    /// <summary>Rechazada: la operación queda vetada (con motivo).</summary>
    Rechazada = 3,

    /// <summary>Anulada: el documento ha cambiado o se ha cancelado antes de resolverla.</summary>
    Anulada = 4,
}

/// <summary>Se ha resuelto (aprobado o rechazado) una solicitud de aprobación.</summary>
public sealed record SolicitudResuelta(Guid SolicitudId, Guid EmpresaId, EstadoAprobacion Estado, Guid AprobadorUsuarioId, DateTimeOffset OcurridoEn) : IEventoDominio;

/// <summary>Lo que decidió quien resolvió un nivel, y cuándo.</summary>
public sealed record FirmaAprobacion(Guid UsuarioId, string Nombre, bool Aprobado, DateTimeOffset En)
{
    /// <summary>El aprobador en cuyo nombre ha firmado, si era su sustituto.</summary>
    public Guid? EnNombreDe { get; init; }

    /// <summary>La observación con la que lo aprobó, o el motivo del rechazo.</summary>
    public string? Comentario { get; init; }
}

/// <summary>Una de las firmas de una solicitud, tal como la pedía la regla el día en que se abrió.</summary>
/// <param name="Aprobadores">Quiénes la pueden dar. Vacío = cualquier usuario con permiso para aprobar.</param>
public sealed record PasoAprobacion(int Nivel, string? Nombre, IReadOnlyList<Guid> Aprobadores)
{
    public FirmaAprobacion? Firma { get; init; }
}

/// <summary>Quién puede firmar hoy en la empresa.</summary>
/// <param name="ConPermiso">Los usuarios con permiso para aprobar.</param>
/// <param name="Sustituciones">Las sustituciones vigentes: quien no está y quien firma por él.</param>
public sealed record PlantillaAprobadores(IReadOnlyCollection<Guid> ConPermiso, IReadOnlyList<(Guid Usuario, Guid Sustituto)> Sustituciones)
{
    /// <summary>
    /// Quiénes pueden dar una firma, y en nombre de quién. Quien pidió la aprobación no firma nunca. Si ninguno de los designados puede hacerlo (ha dejado la empresa,
    /// ha perdido el permiso o es quien la pide), la da cualquier otro usuario con permiso, para que el documento no se quede bloqueado.
    /// </summary>
    public IReadOnlyList<(Guid Usuario, Guid? EnNombreDe)> Para(SolicitudAprobacion solicitud, PasoAprobacion paso)
    {
        ArgumentNullException.ThrowIfNull(solicitud);
        ArgumentNullException.ThrowIfNull(paso);

        bool Puede(Guid usuario) => usuario != solicitud.SolicitanteUsuarioId && ConPermiso.Contains(usuario);

        var designados = paso.Aprobadores.Where(Puede).Select(a => (a, (Guid?)null))
            .Concat(Sustituciones.Where(s => s.Usuario != solicitud.SolicitanteUsuarioId && paso.Aprobadores.Contains(s.Usuario) && Puede(s.Sustituto)).Select(s => (s.Sustituto, (Guid?)s.Usuario)))
            .DistinctBy(x => x.Item1).ToList();
        if (designados.Count > 0)
        {
            return designados;
        }

        // Dos niveles sin nadie designado piden dos personas distintas, siempre que las haya.
        var otros = ConPermiso.Where(Puede).ToList();
        var nuevos = otros.Where(u => !solicitud.HaFirmado(u)).ToList();
        return (nuevos.Count > 0 ? nuevos : otros).Select(u => (u, (Guid?)null)).ToList();
    }
}

/// <summary>
/// Solicitud de aprobación de un documento que ha superado el umbral de su regla. Lleva una firma por cada nivel que alcanza su importe, y se dan en orden. Por
/// <b>segregación de funciones</b>, quien la pidió no puede dar ninguna.
/// </summary>
public sealed class SolicitudAprobacion : RaizAgregadoEmpresa<Guid>
{
    public const int LongitudMaximaReferencia = 120;
    public const int LongitudMaximaMotivo = 300;
    public const int LongitudMaximaIncidencia = 500;

    private SolicitudAprobacion(Guid id)
        : base(id, Guid.Empty)
    {
        TipoDocumento = null!;
        Referencia = null!;
        Pasos = [];
    }

    private SolicitudAprobacion(Guid empresaId, string tipoDocumento, Guid documentoId, string referencia, decimal importe, Guid? centroCosteId, IReadOnlyList<PasoAprobacion> pasos, Autor solicitante, DateTimeOffset ahora)
        : base(Guid.NewGuid(), empresaId)
    {
        TipoDocumento = tipoDocumento;
        DocumentoId = documentoId;
        Referencia = referencia;
        Importe = importe;
        CentroCosteId = centroCosteId;
        Pasos = pasos;
        SolicitanteUsuarioId = solicitante.Id!.Value;
        SolicitanteNombre = solicitante.Nombre;
        Estado = EstadoAprobacion.Pendiente;
        CreadoEn = ahora;
    }

    public string TipoDocumento { get; private set; }

    /// <summary>El documento que la necesita.</summary>
    public Guid DocumentoId { get; private set; }

    public string Referencia { get; private set; }

    public decimal Importe { get; private set; }

    /// <summary>El centro de coste del documento, si lo tenía.</summary>
    public Guid? CentroCosteId { get; private set; }

    /// <summary>Las firmas que necesita, en su orden.</summary>
    public IReadOnlyList<PasoAprobacion> Pasos { get; private set; }

    /// <summary>Usuario que creó la solicitud (no puede aprobarla él mismo).</summary>
    public Guid SolicitanteUsuarioId { get; private set; }

    /// <summary>Su nombre ese día. Null en las anteriores a guardarlo.</summary>
    public string? SolicitanteNombre { get; private set; }

    public EstadoAprobacion Estado { get; private set; }

    /// <summary>Quien dio la última firma, o quien la rechazó.</summary>
    public Guid? AprobadorUsuarioId { get; private set; }

    /// <summary>Por qué se rechazó.</summary>
    public string? Motivo { get; private set; }

    /// <summary>Por qué el documento no ha podido seguir adelante después de aprobarlo. Null si lo hizo.</summary>
    public string? Incidencia { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset? ResueltaEn { get; private set; }

    /// <summary>La firma que toca dar ahora. Null si ya está resuelta.</summary>
    public PasoAprobacion? PasoActual => Estado is EstadoAprobacion.Pendiente ? Pasos.FirstOrDefault(p => p.Firma is null) : null;

    public static Resultado<SolicitudAprobacion> Crear(
        Guid empresaId, DocumentoPorAprobar documento, Guid documentoId, string? referencia, IReadOnlyList<PasoAprobacion> pasos, Autor solicitante, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(documento);
        ArgumentNullException.ThrowIfNull(pasos);
        ArgumentNullException.ThrowIfNull(solicitante);
        ArgumentNullException.ThrowIfNull(reloj);

        if (TiposAprobacion.Normalizar(documento.Tipo) is not { } tipo)
        {
            return Resultado.Fallo<SolicitudAprobacion>(Error.Validacion("aprobacion.tipo_vacio", "Indica el tipo de documento."));
        }

        if (solicitante.Id is not { } quien || quien == Guid.Empty)
        {
            return Resultado.Fallo<SolicitudAprobacion>(Error.Validacion("aprobacion.solicitante", "No se ha identificado al solicitante."));
        }

        var texto = string.IsNullOrWhiteSpace(referencia) ? TiposAprobacion.Nombre(tipo) : referencia.Trim();
        return Resultado.Ok(new SolicitudAprobacion(empresaId, tipo, documentoId, texto.Length > LongitudMaximaReferencia ? texto[..LongitudMaximaReferencia] : texto, documento.Importe,
            documento.CentroCosteId, pasos.Count > 0 ? pasos : [new PasoAprobacion(1, null, [])], solicitante, reloj.AhoraUtc));
    }

    /// <summary>Da la firma que toca y, con ella, las siguientes en las que también está designada la misma persona. La última aprueba el documento.</summary>
    public Resultado Aprobar(Autor aprobador, PlantillaAprobadores plantilla, string? comentario, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);

        var firma = Firmar(aprobador, plantilla, aprobado: true, comentario, reloj);
        if (firma.EsFallo)
        {
            return firma;
        }

        while (PasoActual is { } siguiente && YaDada(siguiente) is { } suya)
        {
            Anotar(siguiente, suya);
        }

        if (PasoActual is null)
        {
            Resolver(EstadoAprobacion.Aprobada, aprobador.Id!.Value, reloj);
        }

        return Resultado.Ok();
    }

    public Resultado Rechazar(Autor aprobador, PlantillaAprobadores plantilla, string? motivo, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);

        if (Estado is EstadoAprobacion.Pendiente && string.IsNullOrWhiteSpace(motivo))
        {
            return Resultado.Fallo(Error.Validacion("aprobacion.sin_motivo", "Indica el motivo del rechazo."));
        }

        var firma = Firmar(aprobador, plantilla, aprobado: false, motivo, reloj);
        if (firma.EsFallo)
        {
            return firma;
        }

        Motivo = Recortado(motivo, LongitudMaximaMotivo);
        Resolver(EstadoAprobacion.Rechazada, aprobador.Id!.Value, reloj);
        return Resultado.Ok();
    }

    /// <summary>Ya no hay nada que resolver: el documento ha cambiado o se ha cancelado.</summary>
    public void Anular(IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (Estado is EstadoAprobacion.Pendiente)
        {
            (Estado, ResueltaEn) = (EstadoAprobacion.Anulada, reloj.AhoraUtc);
        }
    }

    /// <summary>Se aprobó, pero el documento no pudo seguir adelante y ya no interesa.</summary>
    public void Descartar(IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (Estado is EstadoAprobacion.Aprobada && Incidencia is not null)
        {
            (Estado, ResueltaEn) = (EstadoAprobacion.Anulada, reloj.AhoraUtc);
        }
    }

    /// <summary>Anota por qué el documento no ha seguido adelante después de aprobarlo, o que ya lo ha hecho.</summary>
    public void AnotarIncidencia(string? incidencia) => Incidencia = Recortado(incidencia, LongitudMaximaIncidencia);

    /// <summary>La firma que ya ha dado, en otro nivel, alguien designado en este.</summary>
    private FirmaAprobacion? YaDada(PasoAprobacion paso) =>
        Pasos.Select(p => p.Firma).OfType<FirmaAprobacion>().Where(f => paso.Aprobadores.Contains(f.UsuarioId)).Select(f => f with { EnNombreDe = null, Comentario = null }).FirstOrDefault()
        ?? Pasos.Select(p => p.Firma).OfType<FirmaAprobacion>().Where(f => f.EnNombreDe is { } otro && paso.Aprobadores.Contains(otro)).Select(f => f with { Comentario = null }).FirstOrDefault();

    public bool HaFirmado(Guid usuarioId) => Pasos.Any(p => p.Firma?.UsuarioId == usuarioId);

    private Resultado Firmar(Autor aprobador, PlantillaAprobadores plantilla, bool aprobado, string? comentario, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(aprobador);
        ArgumentNullException.ThrowIfNull(plantilla);

        if (PasoActual is not { } paso)
        {
            return Resultado.Fallo(Error.Conflicto("aprobacion.ya_resuelta", Estado is EstadoAprobacion.Anulada ? "La solicitud está anulada: el documento ha cambiado o se ha cancelado." : "La solicitud ya está resuelta."));
        }

        if (aprobador.Id is not { } quien || quien == Guid.Empty)
        {
            return Resultado.Fallo(Error.Validacion("aprobacion.aprobador", "No se ha identificado al aprobador."));
        }

        // Segregación de funciones: quien solicita no puede aprobar su propia solicitud.
        if (quien == SolicitanteUsuarioId)
        {
            return Resultado.Fallo(Error.Conflicto("aprobacion.segregacion", "Por segregación de funciones, no puedes aprobar tu propia solicitud."));
        }

        var suya = plantilla.Para(this, paso).Where(x => x.Usuario == quien).ToList();
        if (suya.Count == 0)
        {
            return Resultado.Fallo(HaFirmado(quien)
                ? Error.Conflicto("aprobacion.ya_firmada", "Ya la has aprobado en un nivel anterior: la siguiente firma corresponde a otro usuario.")
                : Error.Prohibido("aprobacion.no_designado", $"La firma {(paso.Nombre is { } nombre ? $"de {nombre}" : $"del nivel {paso.Nivel}")} corresponde a otros usuarios."));
        }

        Anotar(paso, new FirmaAprobacion(quien, aprobador.Nombre, aprobado, reloj.AhoraUtc) { EnNombreDe = suya[0].EnNombreDe, Comentario = Recortado(comentario, LongitudMaximaMotivo) });
        return Resultado.Ok();
    }

    private void Anotar(PasoAprobacion paso, FirmaAprobacion firma) => Pasos = Pasos.Select(p => p.Nivel == paso.Nivel ? p with { Firma = firma } : p).ToList();

    private void Resolver(EstadoAprobacion estado, Guid aprobador, IReloj reloj)
    {
        (Estado, AprobadorUsuarioId, ResueltaEn) = (estado, aprobador, reloj.AhoraUtc);
        RegistrarEvento(new SolicitudResuelta(Id, EmpresaId, Estado, aprobador, reloj.AhoraUtc));
    }

    private static string? Recortado(string? texto, int maximo) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim() is var t && t.Length > maximo ? t[..maximo] : t;
}
