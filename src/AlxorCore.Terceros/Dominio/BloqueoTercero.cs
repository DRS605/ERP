using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Terceros.Dominio;

/// <summary>Proceso que un bloqueo de tercero impide (equivale al TipoBloqueo de Hispatec).</summary>
public enum ProcesoBloqueado
{
    /// <summary>Impide venderle (pedidos/albaranes/facturas de venta).</summary>
    Ventas = 1,

    /// <summary>Impide comprarle (pedidos/albaranes de compra).</summary>
    Compras = 2,

    /// <summary>Impide cualquier operación con el tercero (ventas y compras).</summary>
    Todo = 3,
}

/// <summary>
/// <b>Bloqueo de un tercero por proceso en una empresa</b> (el <c>AcreedorBloqueos</c> de Hispatec). Impide
/// operar con el <see cref="SujetoId"/> (la identidad compartida de cliente/proveedor) en <see cref="Proceso"/>
/// durante su vigencia (<see cref="FechaInicio"/>–<see cref="FechaFin"/>), con un <see cref="Motivo"/>
/// obligatorio. Es un control más fino que el límite de riesgo: no mira importes, veta la operación.
/// </summary>
public sealed class BloqueoTercero : RaizAgregadoEmpresa<Guid>
{
    public const int LongitudMaximaMotivo = 400;

    private BloqueoTercero(Guid id)
        : base(id, Guid.Empty)
    {
        Motivo = null!;
    }

    private BloqueoTercero(Guid id, Guid empresaId, Guid sujetoId, ProcesoBloqueado proceso, string motivo,
        DateOnly? fechaInicio, DateOnly? fechaFin, DateTimeOffset ahora)
        : base(id, empresaId)
    {
        SujetoId = sujetoId;
        Proceso = proceso;
        Motivo = motivo;
        FechaInicio = fechaInicio;
        FechaFin = fechaFin;
        Activo = true;
        CreadoEn = ahora;
        ActualizadoEn = ahora;
    }

    /// <summary>Identidad fiscal (sujeto) del tercero bloqueado; cubre sus roles de cliente y proveedor.</summary>
    public Guid SujetoId { get; private set; }

    /// <summary>Proceso vetado.</summary>
    public ProcesoBloqueado Proceso { get; private set; }

    /// <summary>Motivo del bloqueo (obligatorio); se muestra al intentar operar con el tercero.</summary>
    public string Motivo { get; private set; }

    /// <summary>Inicio de la vigencia. Null = desde siempre.</summary>
    public DateOnly? FechaInicio { get; private set; }

    /// <summary>Fin de la vigencia (inclusive). Null = sin fin.</summary>
    public DateOnly? FechaFin { get; private set; }

    /// <summary>Si el bloqueo sigue vigente (false cuando se ha levantado).</summary>
    public bool Activo { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

    /// <summary>¿Este bloqueo veta el proceso indicado en la fecha dada?</summary>
    public bool AplicaA(ProcesoBloqueado proceso, DateOnly fecha)
    {
        if (!Activo)
        {
            return false;
        }

        if (Proceso != ProcesoBloqueado.Todo && Proceso != proceso)
        {
            return false;
        }

        if (FechaInicio is { } inicio && fecha < inicio)
        {
            return false;
        }

        if (FechaFin is { } fin && fecha > fin)
        {
            return false;
        }

        return true;
    }

    public static Resultado<BloqueoTercero> Crear(Guid empresaId, Guid sujetoId, ProcesoBloqueado proceso, string? motivo,
        DateOnly? fechaInicio, DateOnly? fechaFin, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);

        if (sujetoId == Guid.Empty)
        {
            return Resultado.Fallo<BloqueoTercero>(Error.Validacion("bloqueo.sujeto_requerido", "Falta el tercero a bloquear."));
        }

        if (string.IsNullOrWhiteSpace(motivo))
        {
            return Resultado.Fallo<BloqueoTercero>(Error.Validacion("bloqueo.motivo_requerido", "El motivo del bloqueo es obligatorio."));
        }

        if (fechaInicio is { } ini && fechaFin is { } fin && fin < ini)
        {
            return Resultado.Fallo<BloqueoTercero>(Error.Validacion("bloqueo.fechas", "La fecha de fin no puede ser anterior a la de inicio."));
        }

        var limpio = motivo.Trim();
        if (limpio.Length > LongitudMaximaMotivo)
        {
            limpio = limpio[..LongitudMaximaMotivo];
        }

        return Resultado.Ok(new BloqueoTercero(Guid.NewGuid(), empresaId, sujetoId, proceso, limpio, fechaInicio, fechaFin, reloj.AhoraUtc));
    }

    /// <summary>Levanta el bloqueo (lo desactiva sin borrarlo, para conservar el histórico).</summary>
    public Resultado Levantar(IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (!Activo)
        {
            return Resultado.Fallo(Error.Conflicto("bloqueo.ya_levantado", "El bloqueo ya estaba levantado."));
        }

        Activo = false;
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }
}
