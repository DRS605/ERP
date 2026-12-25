using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Facturacion.Dominio;

/// <summary>A qué servicio de la AEAT se remiten los registros. El de pruebas no tiene efectos.</summary>
public enum EntornoAeat
{
    Pruebas = 1,
    Produccion = 2,
}

/// <summary>En qué punto está la remisión de un registro de facturación.</summary>
public enum EstadoRemision
{
    /// <summary>Se generó sin que la empresa remitiera sus registros a la AEAT.</summary>
    NoRemitido = 1,
    Pendiente = 2,

    /// <summary>Va en un envío del que aún no hay respuesta.</summary>
    EnCurso = 3,
    Aceptado = 4,

    /// <summary>Consta en la AEAT, pero hay que corregirlo.</summary>
    AceptadoConErrores = 5,
    Rechazado = 6,
}

/// <summary>Cómo acabó un envío.</summary>
public enum EstadoEnvio
{
    EnCurso = 1,

    /// <summary>La AEAT ha aceptado todos los registros.</summary>
    Correcto = 2,
    ParcialmenteCorrecto = 3,

    /// <summary>No ha aceptado ninguno.</summary>
    Incorrecto = 4,

    /// <summary>No se ha podido conectar o no ha llegado la respuesta: se repite.</summary>
    SinRespuesta = 5,

    /// <summary>Lo ha devuelto entero, sin mirar los registros: por el certificado, por los datos de la empresa o por el formato.</summary>
    Devuelto = 6,
}

/// <summary>Un envío de registros de facturación a la AEAT y su respuesta.</summary>
public sealed class EnvioVerifactu : RaizAgregadoEmpresa<Guid>
{
    public const int LongitudMaximaMensaje = 1_000;

    private EnvioVerifactu(Guid id, Guid empresaId)
        : base(id, empresaId)
    {
    }

    /// <param name="incidencia">Lleva registros que no se pudieron remitir en su momento (Orden HAC/1177/2024, art. 16).</param>
    public EnvioVerifactu(Guid empresaId, EntornoAeat entorno, IReadOnlyCollection<RegistroFacturacion> registros, bool incidencia, DateTimeOffset ahora)
        : base(Guid.NewGuid(), empresaId)
    {
        ArgumentNullException.ThrowIfNull(registros);
        (Entorno, Registros, Incidencia, IniciadoEn, Estado) = (entorno, registros.Count, incidencia, ahora.ToUniversalTime(), EstadoEnvio.EnCurso);
        (PrimerOrden, UltimoOrden) = (registros.Min(r => r.Orden), registros.Max(r => r.Orden));
    }

    public EntornoAeat Entorno { get; private set; }

    public EstadoEnvio Estado { get; private set; }

    public DateTimeOffset IniciadoEn { get; private set; }

    public DateTimeOffset? TerminadoEn { get; private set; }

    /// <summary>Cuántos lleva.</summary>
    public int Registros { get; private set; }

    /// <summary>Los puestos en la cadena del primero y del último.</summary>
    public long PrimerOrden { get; private set; }

    public long UltimoOrden { get; private set; }

    public bool Incidencia { get; private set; }

    public int Aceptados { get; private set; }

    public int ConErrores { get; private set; }

    public int Rechazados { get; private set; }

    /// <summary>El código seguro de verificación con el que la AEAT acredita la presentación. No lo da si no acepta ninguno.</summary>
    public string? Csv { get; private set; }

    /// <summary>La hora de la presentación, según la AEAT.</summary>
    public DateTimeOffset? PresentadoEn { get; private set; }

    /// <summary>El error por el que se ha devuelto entero.</summary>
    public int? Codigo { get; private set; }

    public string? Mensaje { get; private set; }

    /// <summary>La respuesta de la AEAT tal como llegó.</summary>
    public string? Respuesta { get; private set; }

    /// <summary>La AEAT ha contestado por cada registro.</summary>
    public void Contestado(int aceptados, int conErrores, int rechazados, string? csv, DateTimeOffset? presentadoEn, string respuesta, DateTimeOffset ahora)
    {
        Estado = rechazados == 0 && conErrores == 0 ? EstadoEnvio.Correcto : aceptados + conErrores == 0 ? EstadoEnvio.Incorrecto : EstadoEnvio.ParcialmenteCorrecto;
        (Aceptados, ConErrores, Rechazados) = (aceptados, conErrores, rechazados);
        (Csv, PresentadoEn, Respuesta, TerminadoEn) = (csv, presentadoEn?.ToUniversalTime(), respuesta, ahora.ToUniversalTime());
    }

    /// <summary>No se ha procesado: ninguno de sus registros se da por remitido.</summary>
    public void NoProcesado(EstadoEnvio estado, int? codigo, string mensaje, string? respuesta, DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(mensaje);
        (Estado, Codigo, Mensaje) = (estado, codigo, mensaje.Length > LongitudMaximaMensaje ? mensaje[..LongitudMaximaMensaje] : mensaje);
        (Respuesta, TerminadoEn) = (respuesta, ahora.ToUniversalTime());
    }
}

/// <summary>El certificado con el que la empresa se identifica ante la AEAT. El fichero se guarda cifrado y no se vuelve a entregar.</summary>
/// <param name="Nif">El de la empresa si es suyo o de su representante; si no, el de la persona. Null si no lo lleva.</param>
/// <param name="DeSello">Sello electrónico de entidad: la AEAT los atiende en otra dirección.</param>
public sealed record CertificadoVerifactu(byte[] Cifrado, string Titular, string? Nif, string Emisor, DateTimeOffset Desde, DateTimeOffset Hasta, bool DeSello, string Huella, DateTimeOffset CargadoEn);

/// <summary>Cómo remite una empresa sus registros de facturación y cómo va la remisión.</summary>
public sealed class ConfiguracionVerifactu : RaizAgregadoEmpresa<Guid>
{
    /// <summary>Lo que hay que esperar entre dos envíos si la AEAT no dice otra cosa (Orden HAC/1177/2024, art. 16).</summary>
    public const int EsperaInicial = 60;

    /// <summary>Los que admite un envío.</summary>
    public const int MaximoRegistros = 1_000;

    /// <summary>Tras una incidencia hay que volver a intentarlo al menos cada hora.</summary>
    private static readonly TimeSpan ReintentoMaximo = TimeSpan.FromHours(1);

    private ConfiguracionVerifactu(Guid id, Guid empresaId)
        : base(id, empresaId)
    {
    }

    public ConfiguracionVerifactu(Guid empresaId)
        : base(Guid.NewGuid(), empresaId)
    {
        (Entorno, Espera, RegistrosPorEnvio) = (EntornoAeat.Pruebas, EsperaInicial, MaximoRegistros);
    }

    public EntornoAeat Entorno { get; private set; }

    public CertificadoVerifactu? Certificado { get; private set; }

    /// <summary>Quien presenta en nombre de la empresa, si el certificado no es suyo.</summary>
    public string? RepresentanteNif { get; private set; }

    public string? RepresentanteNombre { get; private set; }

    /// <summary>El 31 de diciembre en que la empresa deja de remitir sus registros. Se comunica a la AEAT en los envíos.</summary>
    public DateOnly? FinRemision { get; private set; }

    /// <summary>El día de la primera remisión con efectos.</summary>
    public DateOnly? EnProduccionDesde { get; private set; }

    /// <summary>Segundos entre dos envíos: los da la AEAT en cada respuesta.</summary>
    public int Espera { get; private set; }

    /// <summary>Hasta entonces no se remite nada. Null si se puede ya.</summary>
    public DateTimeOffset? ProximoEnvio { get; private set; }

    /// <summary>Desde cuándo no se puede remitir. Null si va bien.</summary>
    public DateTimeOffset? IncidenciaDesde { get; private set; }

    public string? Incidencia { get; private set; }

    /// <summary>Intentos seguidos sin conseguirlo.</summary>
    public int Fallos { get; private set; }

    /// <summary>Cuántos se remiten de una vez. Menos que el máximo mientras se busca el que hace que la AEAT devuelva los envíos enteros.</summary>
    public int RegistrosPorEnvio { get; private set; }

    /// <summary>A quién se avisa de los rechazos, de las incidencias y de que caduca el certificado.</summary>
    public Guid? ResponsableId { get; private set; }

    /// <summary>Los días de antelación con los que ya se ha avisado de que caduca el certificado.</summary>
    public int? CaducidadAvisada { get; private set; }

    public Resultado Configurar(EntornoAeat entorno, string? representanteNif, string? representanteNombre, bool termina, Guid? responsableId, DateOnly hoy)
    {
        if (!Enum.IsDefined(entorno))
        {
            return Resultado.Fallo(Error.Validacion("verifactu.entorno", "Entorno desconocido."));
        }

        if (entorno == EntornoAeat.Pruebas && EnProduccionDesde is not null)
        {
            return Resultado.Fallo(Error.Conflicto("verifactu.produccion", "La empresa ya remite sus registros con efectos: no puede volver al entorno de pruebas."));
        }

        var (nif, nombre) = (representanteNif?.Trim().ToUpperInvariant(), representanteNombre?.Trim());
        if (string.IsNullOrEmpty(nif) != string.IsNullOrEmpty(nombre))
        {
            return Resultado.Fallo(Error.Validacion("verifactu.representante", "El representante requiere NIF y nombre."));
        }

        if (termina && entorno != EntornoAeat.Produccion)
        {
            return Resultado.Fallo(Error.Validacion("verifactu.fin_en_pruebas", "El fin de la remisión solo se comunica en el entorno de producción."));
        }

        // La AEAT admite el 31 de diciembre del año en curso o del anterior: el ya comunicado no se mueve al año siguiente.
        var fin = termina ? FinRemision ?? new DateOnly(hoy.Year, 12, 31) : (DateOnly?)null;
        if (FinRemision is { } comunicado && fin is null && hoy > comunicado)
        {
            return Resultado.Fallo(Error.Conflicto("verifactu.fin_pasado", $"La remisión terminó el {comunicado:dd/MM/yyyy}."));
        }

        (Entorno, RepresentanteNif, RepresentanteNombre, FinRemision) = (entorno, string.IsNullOrEmpty(nif) ? null : nif, string.IsNullOrEmpty(nombre) ? null : nombre, fin);
        ResponsableId = responsableId;
        ReintentarYa();
        return Resultado.Ok();
    }

    /// <param name="quien">Quien lo carga: se le avisa si no hay otro responsable.</param>
    public void PonerCertificado(CertificadoVerifactu? certificado, Guid? quien = null)
    {
        (Certificado, CaducidadAvisada) = (certificado, null);
        ResponsableId ??= quien;
        ReintentarYa();
    }

    /// <summary>¿Hay que avisar hoy de que el certificado caduca? Una vez al quedar 30 días, otra al quedar 7 y otra al caducar.</summary>
    public bool AvisarDeCaducidad(DateTimeOffset ahora)
    {
        if (Certificado is not { } certificado)
        {
            return false;
        }

        var quedan = (certificado.Hasta - ahora).TotalDays;
        int? toca = quedan <= 0 ? 0 : quedan <= 7 ? 7 : quedan <= DiasDeAvisoCaducidad ? DiasDeAvisoCaducidad : null;
        if (toca is null || CaducidadAvisada <= toca)
        {
            return false;
        }

        CaducidadAvisada = toca;
        return true;
    }

    public const int DiasDeAvisoCaducidad = 30;

    /// <summary>La AEAT ha contestado.</summary>
    /// <param name="completaOtro">Quedan registros para llenar otro envío: no se espera.</param>
    /// <param name="conEfectos">Ha aceptado algún registro en producción.</param>
    public void Contestado(int espera, bool completaOtro, bool conEfectos, DateTimeOffset ahora, DateOnly hoy)
    {
        (Espera, Fallos, IncidenciaDesde, Incidencia) = (Math.Max(espera, 0), 0, null, null);
        ProximoEnvio = ahora.ToUniversalTime().AddSeconds(completaOtro ? 0 : Espera);
        if (conEfectos)
        {
            EnProduccionDesde ??= hoy;
        }
    }

    /// <summary>
    /// La AEAT ha devuelto un envío entero por el formato. Si llevaba varios registros, el siguiente lleva la mitad, hasta dar con el que falla; si llevaba uno, ya
    /// se sabe cuál es y se vuelve a remitir con normalidad.
    /// </summary>
    public void Dividir(int llevaba, DateTimeOffset ahora)
    {
        RegistrosPorEnvio = llevaba > 1 ? llevaba / 2 : MaximoRegistros;
        ProximoEnvio = ahora.ToUniversalTime().AddSeconds(Espera);
    }

    /// <summary>No se ha podido remitir: se vuelve a intentar cada vez con más espera, sin pasar de una hora.</summary>
    public void NoContestado(string motivo, DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(motivo);
        Fallos++;
        IncidenciaDesde ??= ahora.ToUniversalTime();
        Incidencia = motivo.Length > EnvioVerifactu.LongitudMaximaMensaje ? motivo[..EnvioVerifactu.LongitudMaximaMensaje] : motivo;
        var espera = TimeSpan.FromSeconds(Math.Max(Espera, EsperaInicial) * Math.Pow(2, Math.Min(Fallos - 1, 10)));
        ProximoEnvio = ahora.ToUniversalTime().Add(espera > ReintentoMaximo ? ReintentoMaximo : espera);
    }

    /// <summary>Al cambiar la configuración no se espera al siguiente intento.</summary>
    private void ReintentarYa()
    {
        if (IncidenciaDesde is not null)
        {
            ProximoEnvio = null;
        }
    }
}
