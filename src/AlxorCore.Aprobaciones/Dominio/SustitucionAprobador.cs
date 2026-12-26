using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Aprobaciones.Dominio;

/// <summary>Quién firma por un aprobador mientras está fuera (vacaciones, baja…). Firma en su nombre, y queda anotado quién lo ha hecho.</summary>
public sealed class SustitucionAprobador : RaizAgregadoEmpresa<Guid>
{
    private SustitucionAprobador(Guid id)
        : base(id, Guid.Empty)
    {
    }

    private SustitucionAprobador(Guid id, Guid empresaId, Guid usuarioId, Guid sustitutoId, DateOnly desde, DateOnly hasta, DateTimeOffset ahora)
        : base(id, empresaId)
    {
        UsuarioId = usuarioId;
        SustitutoId = sustitutoId;
        Desde = desde;
        Hasta = hasta;
        CreadoEn = ahora;
    }

    /// <summary>El aprobador que no está.</summary>
    public Guid UsuarioId { get; private set; }

    /// <summary>Quien firma por él.</summary>
    public Guid SustitutoId { get; private set; }

    public DateOnly Desde { get; private set; }

    /// <summary>El último día, incluido.</summary>
    public DateOnly Hasta { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public static Resultado<SustitucionAprobador> Crear(Guid empresaId, Guid usuarioId, Guid sustitutoId, DateOnly desde, DateOnly hasta, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);

        if (usuarioId == Guid.Empty || sustitutoId == Guid.Empty)
        {
            return Resultado.Fallo<SustitucionAprobador>(Error.Validacion("aprobacion.sustitucion_incompleta", "Indica el aprobador y su sustituto."));
        }

        if (usuarioId == sustitutoId)
        {
            return Resultado.Fallo<SustitucionAprobador>(Error.Validacion("aprobacion.sustituto_mismo", "El sustituto ha de ser otro usuario."));
        }

        return hasta < desde || hasta < reloj.Hoy
            ? Resultado.Fallo<SustitucionAprobador>(Error.Validacion("aprobacion.sustitucion_fechas", hasta < desde ? "La fecha final es anterior a la inicial." : "La sustitución ya habría terminado."))
            : Resultado.Ok(new SustitucionAprobador(Guid.NewGuid(), empresaId, usuarioId, sustitutoId, desde, hasta, reloj.AhoraUtc));
    }

    public bool Vigente(DateOnly dia) => Desde <= dia && dia <= Hasta;

    /// <summary>¿Coincide en algún día con ese periodo?</summary>
    public bool Coincide(DateOnly desde, DateOnly hasta) => Desde <= hasta && desde <= Hasta;
}
