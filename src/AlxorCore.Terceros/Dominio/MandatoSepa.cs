using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Terceros.Dominio;

/// <summary>Esquema de adeudo SEPA que autoriza el mandato.</summary>
public enum EsquemaMandato
{
    /// <summary>Básico (Norma 19.14): para cualquier deudor; puede pedir el reembolso en 8 semanas.</summary>
    Core = 1,

    /// <summary>Entre empresas (Norma 19.44): solo empresas y autónomos, sin derecho a reembolso; el deudor lo registra en su banco.</summary>
    B2B = 2,
}

/// <summary>Si el mandato vale para muchos adeudos o para uno.</summary>
public enum TipoMandato
{
    /// <summary>Pago recurrente: el primero va como FRST y los siguientes como RCUR.</summary>
    Recurrente = 1,

    /// <summary>Pago único (OOFF): se consume con el primer adeudo.</summary>
    Unico = 2,
}

/// <summary>Situación de un mandato para domiciliar en una fecha.</summary>
public enum EstadoMandato
{
    /// <summary>Se puede usar.</summary>
    Vigente = 1,

    /// <summary>Falta la fecha de firma: hasta tenerlo firmado no se domicilia.</summary>
    PendienteFirma = 2,

    /// <summary>Su cuenta se eliminó, está de baja o no sirve para SEPA.</summary>
    SinCuenta = 3,

    /// <summary>Mandato de pago único que ya se cobró.</summary>
    Usado = 4,

    /// <summary>36 meses sin presentar adeudos: hay que firmar uno nuevo.</summary>
    Caducado = 5,

    /// <summary>Revocado o sustituido.</summary>
    Baja = 6,
}

/// <summary>Datos de un mandato tal como llegan de la pantalla.</summary>
public sealed record DatosMandato(
    string Referencia,
    Guid? CuentaId,
    EsquemaMandato Esquema = EsquemaMandato.Core,
    TipoMandato Tipo = TipoMandato.Recurrente,
    DateOnly? FechaFirma = null,
    string? Notas = null);

/// <summary>
/// <b>Mandato SEPA</b>: la orden de domiciliación que firma el deudor para que la empresa (el acreedor, con su
/// identificador de acreedor) le cargue en una de sus cuentas. Es de la empresa —cada empresa del grupo
/// tiene los suyos— y del sujeto, y apunta a una de sus cuentas bancarias. La <see cref="Referencia"/>
/// (UMR) no se repite en la empresa. Del uso que se hace de él en las remesas salen su secuencia (FRST,
/// RCUR u OOFF), su caducidad (36 meses sin adeudos) y si el banco debe saber que cambió de referencia o de
/// cuenta (modificación del mandato).
/// </summary>
public sealed class MandatoSepa : RaizAgregadoEmpresa<Guid>
{
    public const int LongitudMaximaReferencia = 35;
    public const int LongitudMaximaNotas = 500;
    public const int LongitudMaximaMotivoBaja = 200;

    /// <summary>Meses sin adeudos tras los que un mandato caduca.</summary>
    public const int MesesCaducidad = 36;

    private const string CaracteresReferencia = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789/-?:().,'+";

    private MandatoSepa(Guid id)
        : base(id, Guid.Empty)
    {
        Referencia = null!;
    }

    private MandatoSepa(Guid id, Guid empresaId, Guid sujetoId, DateTimeOffset ahora)
        : base(id, empresaId)
    {
        SujetoId = sujetoId;
        Referencia = string.Empty;
        CreadoEn = ahora;
        ActualizadoEn = ahora;
    }

    public Guid SujetoId { get; private set; }

    /// <summary>Cuenta del sujeto en la que se carga. Null solo en mandatos traídos de fichas sin cuenta.</summary>
    public Guid? CuentaId { get; private set; }

    /// <summary>Referencia única del mandato (UMR), sin espacios.</summary>
    public string Referencia { get; private set; }

    public EsquemaMandato Esquema { get; private set; } = EsquemaMandato.Core;

    public TipoMandato Tipo { get; private set; } = TipoMandato.Recurrente;

    /// <summary>Fecha en que el deudor lo firmó. Null = pendiente de firma (no se domicilia).</summary>
    public DateOnly? FechaFirma { get; private set; }

    /// <summary>Fecha de baja (revocado, sustituido…). Null = activo.</summary>
    public DateOnly? FechaBaja { get; private set; }

    public string? MotivoBaja { get; private set; }

    public string? Notas { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

    /// <summary>Código del esquema en el fichero: CORE o B2B.</summary>
    public string CodigoEsquema => Codigo(Esquema);

    public static string Codigo(EsquemaMandato esquema) => esquema == EsquemaMandato.B2B ? "B2B" : "CORE";

    public static Resultado<MandatoSepa> Crear(Guid empresaId, Guid sujetoId, DatosMandato datos, DateOnly hoy, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(datos);
        ArgumentNullException.ThrowIfNull(reloj);
        if (empresaId == Guid.Empty)
        {
            return Resultado.Fallo<MandatoSepa>(Error.Validacion("empresa.no_seleccionada", "Selecciona antes una empresa: el mandato pertenece a la empresa acreedora."));
        }

        if (sujetoId == Guid.Empty)
        {
            return Resultado.Fallo<MandatoSepa>(Error.Validacion("mandato.sujeto_requerido", "Falta el deudor del mandato."));
        }

        var mandato = new MandatoSepa(Guid.NewGuid(), empresaId, sujetoId, reloj.AhoraUtc);
        var r = mandato.Aplicar(datos, hoy, reloj);
        return r.EsFallo ? Resultado.Fallo<MandatoSepa>(r.Error) : Resultado.Ok(mandato);
    }

    /// <summary>
    /// Cambia sus datos. Si ya se presentó al banco no puede cambiar de esquema ni de tipo (hace falta un
    /// mandato nuevo); la referencia y la cuenta sí, y el siguiente adeudo avisa del cambio al banco.
    /// </summary>
    public Resultado Actualizar(DatosMandato datos, UsoMandato uso, DateOnly hoy, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(datos);
        ArgumentNullException.ThrowIfNull(uso);
        ArgumentNullException.ThrowIfNull(reloj);
        if (uso.Presentado && (datos.Esquema != Esquema || datos.Tipo != Tipo))
        {
            return Resultado.Fallo(Error.Conflicto("mandato.ya_usado",
                $"El mandato {Referencia} ya se ha presentado al banco: no puede pasar de {CodigoEsquema} a {Codigo(datos.Esquema)} ni cambiar de recurrente a único. Dalo de baja y firma uno nuevo."));
        }

        return Aplicar(datos, hoy, reloj);
    }

    /// <summary>Lo da de baja (revocado por el deudor, sustituido por otro…). Se conserva para consultar.</summary>
    public Resultado DarDeBaja(DateOnly fecha, string? motivo, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (FechaFirma is { } firma && fecha < firma)
        {
            return Resultado.Fallo(Error.Validacion("mandato.baja_antes_de_firma", $"La baja ({fecha:dd/MM/yyyy}) no puede ser anterior a la firma ({firma:dd/MM/yyyy})."));
        }

        FechaBaja = fecha;
        MotivoBaja = Recortar(motivo, LongitudMaximaMotivoBaja);
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    public void Reactivar(IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (FechaBaja is null)
        {
            return;
        }

        FechaBaja = null;
        MotivoBaja = null;
        ActualizadoEn = reloj.AhoraUtc;
    }

    /// <summary>Fecha a partir de la cual está caducado: 36 meses desde el último adeudo presentado (o desde la firma si no se ha usado).</summary>
    public DateOnly? CaducaEl(UsoMandato uso)
    {
        ArgumentNullException.ThrowIfNull(uso);
        return (uso.UltimoCargo ?? FechaFirma)?.AddMonths(MesesCaducidad);
    }

    /// <summary>Situación del mandato para un cargo en <paramref name="fecha"/>.</summary>
    /// <param name="cuentaUtilizable">Su cuenta existe, está activa y es SEPA con un IBAN válido.</param>
    public EstadoMandato Estado(UsoMandato uso, DateOnly fecha, bool cuentaUtilizable)
    {
        ArgumentNullException.ThrowIfNull(uso);
        if (FechaBaja is not null)
        {
            return EstadoMandato.Baja;
        }

        if (!cuentaUtilizable)
        {
            return EstadoMandato.SinCuenta;
        }

        if (FechaFirma is null)
        {
            return EstadoMandato.PendienteFirma;
        }

        if (Tipo == TipoMandato.Unico && uso.Adeudos > 0)
        {
            return EstadoMandato.Usado;
        }

        return CaducaEl(uso) is { } caduca && fecha > caduca ? EstadoMandato.Caducado : EstadoMandato.Vigente;
    }

    /// <summary>Secuencia del siguiente adeudo: OOFF (único), FRST (primero) o RCUR (siguientes).</summary>
    public string SiguienteSecuencia(UsoMandato uso)
    {
        ArgumentNullException.ThrowIfNull(uso);
        return Tipo == TipoMandato.Unico ? "OOFF" : uso.Adeudos > 0 ? "RCUR" : "FRST";
    }

    /// <summary>Normaliza y comprueba una referencia de mandato (UMR): sin espacios, hasta 35 caracteres.</summary>
    public static Resultado<string> RevisarReferencia(string? texto)
    {
        var referencia = NormalizarReferencia(texto);
        if (referencia is null)
        {
            return Resultado.Fallo<string>(Error.Validacion("mandato.referencia_requerida", "Indica la referencia del mandato."));
        }

        if (referencia.Length > LongitudMaximaReferencia)
        {
            return Resultado.Fallo<string>(Error.Validacion("mandato.referencia_larga", $"La referencia del mandato admite hasta {LongitudMaximaReferencia} caracteres (tiene {referencia.Length})."));
        }

        var raro = referencia.FirstOrDefault(c => !CaracteresReferencia.Contains(c, StringComparison.Ordinal));
        if (raro != default)
        {
            return Resultado.Fallo<string>(Error.Validacion("mandato.referencia_caracter",
                $"La referencia «{referencia}» contiene «{raro}»: solo admite letras sin acentos ni eñes, números y / - ? : ( ) . , ' +"));
        }

        if (referencia.StartsWith('/') || referencia.EndsWith('/') || referencia.Contains("//", StringComparison.Ordinal))
        {
            return Resultado.Fallo<string>(Error.Validacion("mandato.referencia_barras", $"La referencia «{referencia}» no puede empezar ni acabar por «/» ni contener «//»."));
        }

        return Resultado.Ok(referencia);
    }

    public static string? NormalizarReferencia(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return null;
        }

        var limpio = new string(texto.Where(c => !char.IsWhiteSpace(c)).ToArray());
        return limpio.Length == 0 ? null : limpio;
    }

    private Resultado Aplicar(DatosMandato datos, DateOnly hoy, IReloj reloj)
    {
        // Una referencia guardada que no cambia no se vuelve a validar: la de un mandato antiguo es la que
        // conoce el banco aunque lleve algún carácter que hoy no se admitiría.
        var sinCambio = Referencia.Length > 0 && NormalizarReferencia(datos.Referencia) == Referencia;
        var referencia = sinCambio ? Resultado.Ok(Referencia) : RevisarReferencia(datos.Referencia);
        if (referencia.EsFallo)
        {
            return Resultado.Fallo(referencia.Error);
        }

        if (!Enum.IsDefined(datos.Esquema) || !Enum.IsDefined(datos.Tipo))
        {
            return Resultado.Fallo(Error.Validacion("mandato.esquema_invalido", "El esquema debe ser CORE o B2B y el tipo, recurrente o único."));
        }

        if (datos.FechaFirma is { } firma && firma > hoy)
        {
            return Resultado.Fallo(Error.Validacion("mandato.firma_futura", $"La fecha de firma ({firma:dd/MM/yyyy}) no puede ser posterior a hoy."));
        }

        if (datos.FechaFirma is { } f && FechaBaja is { } baja && baja < f)
        {
            return Resultado.Fallo(Error.Validacion("mandato.baja_antes_de_firma", $"La baja ({baja:dd/MM/yyyy}) no puede ser anterior a la firma ({f:dd/MM/yyyy})."));
        }

        Referencia = referencia.Valor;
        CuentaId = datos.CuentaId is { } c && c != Guid.Empty ? c : null;
        Esquema = datos.Esquema;
        Tipo = datos.Tipo;
        FechaFirma = datos.FechaFirma;
        Notas = Recortar(datos.Notas, LongitudMaximaNotas);
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    private static string? Recortar(string? valor, int max)
    {
        if (string.IsNullOrWhiteSpace(valor))
        {
            return null;
        }

        var t = valor.Trim();
        return t.Length <= max ? t : t[..max];
    }
}
