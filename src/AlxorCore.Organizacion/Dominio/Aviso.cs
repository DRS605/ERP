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
