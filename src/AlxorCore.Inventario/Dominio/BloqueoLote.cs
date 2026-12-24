using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Inventario.Dominio;

/// <summary>Por qué no se puede servir un lote.</summary>
public enum TipoBloqueoLote
{
    /// <summary>A la espera de algo: un análisis, el visto bueno de calidad. Puede acabar sola un día.</summary>
    Cuarentena = 1,

    /// <summary>Tiene un problema: roto, sin documentación, reclamado al proveedor.</summary>
    Bloqueado = 2,

    /// <summary>Se retira del mercado: además de no servirse, hay que avisar a quien ya lo tiene.</summary>
    Retirada = 3,
}

/// <summary>Un bloqueo de un lote, con su motivo y sus fechas. Se guardan todos: es el historial de calidad del lote.</summary>
public sealed class BloqueoLote
{
    public const int LongitudMaximaMotivo = 200;

    private BloqueoLote() => Motivo = null!;

    internal BloqueoLote(Guid loteId, TipoBloqueoLote tipo, string motivo, DateOnly desde, DateOnly? hasta, Guid? usuarioId, DateTimeOffset ahora)
    {
        Id = Guid.NewGuid();
        LoteId = loteId;
        Tipo = tipo;
        Motivo = motivo;
        Desde = desde;
        Hasta = hasta;
        UsuarioId = usuarioId;
        CreadoEn = ahora;
    }

    public Guid Id { get; private set; }

    public Guid LoteId { get; private set; }

    public TipoBloqueoLote Tipo { get; private set; }

    public string Motivo { get; private set; }

    public DateOnly Desde { get; private set; }

    /// <summary>El último día que está bloqueado: al siguiente se vuelve a servir solo. Null = hasta que alguien lo levante.</summary>
    public DateOnly? Hasta { get; private set; }

    /// <summary>Quién lo bloqueó.</summary>
    public Guid? UsuarioId { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    /// <summary>Cuándo se levantó a mano. Null si sigue o si acabó solo.</summary>
    public DateTimeOffset? LevantadoEn { get; private set; }

    public Guid? LevantadoPor { get; private set; }

    /// <summary>Con qué se levantó: «apto según el análisis 4312».</summary>
    public string? Resultado { get; private set; }

    /// <summary>¿Sigue bloqueando ese día?</summary>
    public bool Vigente(DateOnly dia) => LevantadoEn is null && Desde <= dia && (Hasta is null || dia <= Hasta);

    /// <summary>Para decir por qué no sale: «está en cuarentena hasta el 15/01/2027 (pendiente de análisis)».</summary>
    public string Describir() => Tipo switch
    {
        TipoBloqueoLote.Cuarentena => "está en cuarentena",
        TipoBloqueoLote.Retirada => "está retirado del mercado",
        _ => "está bloqueado",
    } + (Hasta is { } h ? $" hasta el {h:dd/MM/yyyy}" : string.Empty) + $" ({Motivo})";

    internal void Levantar(string? resultado, Guid? usuarioId, IReloj reloj)
    {
        LevantadoEn = reloj.AhoraUtc;
        LevantadoPor = usuarioId;
        Resultado = string.IsNullOrWhiteSpace(resultado) ? null : resultado.Trim();
    }

    /// <summary>Por qué no vale un bloqueo, o null si vale.</summary>
    internal static Error? Revisar(TipoBloqueoLote tipo, string? motivo, DateOnly hoy, DateOnly? hasta) =>
        !Enum.IsDefined(tipo) ? Error.Validacion("lote.bloqueo_tipo", "Selecciona si queda en cuarentena, bloqueado o retirado del mercado.")
        : string.IsNullOrWhiteSpace(motivo) ? Error.Validacion("lote.bloqueo_motivo", "Indica el motivo del bloqueo.")
        : motivo.Trim().Length > LongitudMaximaMotivo ? Error.Validacion("lote.bloqueo_motivo", $"El motivo no puede pasar de {LongitudMaximaMotivo} caracteres.")
        : hasta < hoy ? Error.Validacion("lote.bloqueo_hasta", "La fecha de fin no puede ser anterior a hoy.")
        : null;
}
