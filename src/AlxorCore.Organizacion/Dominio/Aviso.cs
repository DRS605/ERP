using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Organizacion.Dominio;

/// <summary>Prioridad de un aviso interno.</summary>
public enum PrioridadAviso
{
    Normal,
    Alta,
}

/// <summary>Qué avisos internos recibe un usuario también por correo.</summary>
public enum AvisosPorCorreo
{
    Ninguno,

    /// <summary>Las aprobaciones y los de prioridad alta.</summary>
    Importantes,

    Todos,
}

/// <summary>En qué queda el envío por correo de un aviso.</summary>
public enum EstadoCorreoAviso
{
    /// <summary>El destinatario no lo recibe por correo.</summary>
    NoProcede,

    Pendiente,
    Enviado,

    /// <summary>Ya no hacía falta: leído antes de enviarse, o demasiado antiguo.</summary>
    Descartado,

    /// <summary>El servidor de correo no lo ha admitido en ningún intento.</summary>
    Fallido,
}

/// <summary>
/// <b>Aviso interno</b>: un mensaje que un usuario envía a otro dentro de la aplicación (p. ej. «mira
/// este asiento raro»), opcionalmente con una <b>referencia</b> a un documento (tipo, id, texto y la
/// pantalla donde abrirlo). Pertenece al grupo (holding) y se acota a una empresa; el destinatario lo
/// ve en su bandeja y puede marcarlo como leído.
/// </summary>
public sealed class Aviso : RaizAgregadoGrupo<Guid>
{
    public const int LongitudMaximaAsunto = 120;
    public const int LongitudMaximaMensaje = 2000;
    public const int LongitudMaximaRefTipo = 40;
    public const int LongitudMaximaRefId = 80;
    public const int LongitudMaximaRefTexto = 160;
    public const int LongitudMaximaRefRuta = 120;
    public const int LongitudMaximaDestinoEtiqueta = 120;

    /// <summary>Tipo de la referencia de los avisos de aprobación.</summary>
    public const string RefAprobacion = "Aprobacion";

    /// <summary>Un aviso que no ha salido en este tiempo ya no se manda por correo.</summary>
    public static readonly TimeSpan VigenciaDelCorreo = TimeSpan.FromHours(48);

    // Espera hasta el siguiente intento cuando el servidor no lo admite. Agotadas, se da por fallido.
    private static readonly TimeSpan[] Esperas = [TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(15), TimeSpan.FromHours(1), TimeSpan.FromHours(4)];

    private Aviso(Guid id)
        : base(id, Guid.Empty)
    {
        Asunto = null!;
        Mensaje = null!;
    }

    private Aviso(
        Guid id, Guid grupoId, Guid empresaId, Guid deUsuarioId, Guid paraUsuarioId,
        string asunto, string mensaje, PrioridadAviso prioridad,
        string? refTipo, string? refId, string? refTexto, string? refRuta,
        Guid? loteId, string? destinoEtiqueta, Guid hiloId, DateTimeOffset ahora)
        : base(id, grupoId)
    {
        EmpresaId = empresaId;
        DeUsuarioId = deUsuarioId;
        ParaUsuarioId = paraUsuarioId;
        Asunto = asunto;
        Mensaje = mensaje;
        Prioridad = prioridad;
        RefTipo = refTipo;
        RefId = refId;
        RefTexto = refTexto;
        RefRuta = refRuta;
        LoteId = loteId;
        DestinoEtiqueta = destinoEtiqueta;
        HiloId = hiloId;
        CreadoEn = ahora;
    }

    /// <summary>Empresa (tenant) a la que pertenece el aviso.</summary>
    public Guid EmpresaId { get; private set; }

    /// <summary>Usuario que envía el aviso.</summary>
    public Guid DeUsuarioId { get; private set; }

    /// <summary>Usuario destinatario.</summary>
    public Guid ParaUsuarioId { get; private set; }

    public string Asunto { get; private set; }

    public string Mensaje { get; private set; }

    public PrioridadAviso Prioridad { get; private set; }

    /// <summary>Tipo del documento referenciado (p. ej. «asiento», «factura»); opcional.</summary>
    public string? RefTipo { get; private set; }

    /// <summary>Identificador del documento referenciado; opcional.</summary>
    public string? RefId { get; private set; }

    /// <summary>Texto legible de la referencia (p. ej. «Asiento #123 · 14/12/2026»); opcional.</summary>
    public string? RefTexto { get; private set; }

    /// <summary>Pantalla de la aplicación donde abrir la referencia (clave de navegación); opcional.</summary>
    public string? RefRuta { get; private set; }

    /// <summary>Identificador del lote cuando el aviso es parte de un envío a varios (p. ej. a un rol); opcional.</summary>
    public Guid? LoteId { get; private set; }

    /// <summary>Etiqueta del destino del envío colectivo (p. ej. «Contabilidad»); opcional.</summary>
    public string? DestinoEtiqueta { get; private set; }

    /// <summary>Identificador del hilo (conversación). El primer aviso usa su propio id; las respuestas lo heredan.</summary>
    public Guid HiloId { get; private set; }

    public bool Leido { get; private set; }

    public DateTimeOffset? LeidoEn { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    /// <summary>En qué queda su envío por correo.</summary>
    public EstadoCorreoAviso Correo { get; private set; }

    /// <summary>Envíos por correo que no ha admitido el servidor.</summary>
    public int CorreoIntentos { get; private set; }

    /// <summary>Cuándo toca enviarlo por correo. Null si no está pendiente.</summary>
    public DateTimeOffset? CorreoDesde { get; private set; }

    /// <summary>Una aprobación o un aviso de prioridad alta.</summary>
    public bool EsImportante => Prioridad == PrioridadAviso.Alta || RefTipo == RefAprobacion;

    /// <summary>Lo deja pendiente de enviar por correo si el destinatario recibe así los de su clase.</summary>
    public void EnviarPorCorreo(AvisosPorCorreo recibe)
    {
        if (recibe == AvisosPorCorreo.Todos || (recibe == AvisosPorCorreo.Importantes && EsImportante))
        {
            Correo = EstadoCorreoAviso.Pendiente;
            CorreoDesde = CreadoEn;
        }
    }

    /// <summary>Si aún hace falta enviarlo por correo: no está leído ni es antiguo. Si no, deja de estar pendiente.</summary>
    public bool SigueEnElCorreo(DateTimeOffset ahora)
    {
        if (Correo == EstadoCorreoAviso.Pendiente && (Leido || ahora - CreadoEn > VigenciaDelCorreo))
        {
            CerrarCorreo(EstadoCorreoAviso.Descartado);
        }

        return Correo == EstadoCorreoAviso.Pendiente;
    }

    /// <summary>El correo ha salido, o no hay a dónde mandarlo.</summary>
    public void CerrarCorreo(EstadoCorreoAviso final)
    {
        Correo = final;
        CorreoDesde = null;
    }

    /// <summary>El servidor no lo ha admitido: se vuelve a intentar más tarde, hasta agotar los intentos.</summary>
    public void CorreoNoAdmitido(DateTimeOffset ahora)
    {
        CorreoIntentos++;
        if (CorreoIntentos > Esperas.Length)
        {
            CerrarCorreo(EstadoCorreoAviso.Fallido);
            return;
        }

        CorreoDesde = ahora + Esperas[CorreoIntentos - 1];
    }

    /// <summary>Crea un aviso de un usuario a otro, con una referencia opcional a un documento.</summary>
    public static Resultado<Aviso> Crear(
        Guid grupoId, Guid empresaId, Guid deUsuarioId, Guid paraUsuarioId,
        string? asunto, string? mensaje, PrioridadAviso prioridad,
        string? refTipo, string? refId, string? refTexto, string? refRuta, IReloj reloj,
        Guid? loteId = null, string? destinoEtiqueta = null, Guid? hiloId = null)
    {
        ArgumentNullException.ThrowIfNull(reloj);

        if (deUsuarioId == Guid.Empty || paraUsuarioId == Guid.Empty)
        {
            return Resultado.Fallo<Aviso>(Error.Validacion("aviso.usuarios", "El remitente y el destinatario son obligatorios."));
        }

        var asu = (asunto ?? string.Empty).Trim();
        if (asu.Length == 0)
        {
            return Resultado.Fallo<Aviso>(Error.Validacion("aviso.asunto_requerido", "El asunto es obligatorio."));
        }

        if (asu.Length > LongitudMaximaAsunto)
        {
            return Resultado.Fallo<Aviso>(Error.Validacion("aviso.asunto_largo", $"El asunto no puede superar {LongitudMaximaAsunto} caracteres."));
        }

        var msg = (mensaje ?? string.Empty).Trim();
        if (msg.Length == 0)
        {
            return Resultado.Fallo<Aviso>(Error.Validacion("aviso.mensaje_requerido", "El mensaje es obligatorio."));
        }

        if (msg.Length > LongitudMaximaMensaje)
        {
            return Resultado.Fallo<Aviso>(Error.Validacion("aviso.mensaje_largo", $"El mensaje no puede superar {LongitudMaximaMensaje} caracteres."));
        }

        var id = Guid.NewGuid();
        return Resultado.Ok(new Aviso(
            id, grupoId, empresaId, deUsuarioId, paraUsuarioId, asu, msg, prioridad,
            Recorta(refTipo, LongitudMaximaRefTipo), Recorta(refId, LongitudMaximaRefId),
            Recorta(refTexto, LongitudMaximaRefTexto), Recorta(refRuta, LongitudMaximaRefRuta),
            loteId, Recorta(destinoEtiqueta, LongitudMaximaDestinoEtiqueta), hiloId ?? id, reloj.AhoraUtc));
    }

    /// <summary>Marca el aviso como leído (idempotente).</summary>
    public void MarcarLeido(IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (Leido)
        {
            return;
        }

        Leido = true;
        LeidoEn = reloj.AhoraUtc;
    }

    private static string? Recorta(string? valor, int max)
    {
        var v = (valor ?? string.Empty).Trim();
        if (v.Length == 0)
        {
            return null;
        }

        return v.Length > max ? v[..max] : v;
    }
}
