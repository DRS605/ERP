using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Tesoreria.Dominio;

/// <summary>
/// Partida de <b>cartera inicial</b>: un cobro (de cliente) o un pago (a proveedor) que ya estaba
/// pendiente cuando se implanta la empresa a mitad de ejercicio. Representa el efecto/documento vivo del
/// sistema anterior, sin recrear la factura: no lleva huella VeriFactu ni genera asiento (su
/// contrapartida ya está en el saldo inicial, en las cuentas 430/400). Contra ella se registran cobros o
/// pagos como cualquier documento de tesorería, y su pendiente se deriva de esos movimientos.
/// </summary>
public sealed class PartidaCarteraInicial : RaizAgregadoEmpresa<Guid>
{
    public const int LongitudMaximaTercero = 200;
    public const int LongitudMaximaReferencia = 60;

    private PartidaCarteraInicial(Guid id)
        : base(id, Guid.Empty)
    {
        TerceroNombre = null!;
    }

    private PartidaCarteraInicial(
        Guid id, Guid empresaId, SentidoMovimiento sentido, Guid? terceroId, string terceroNombre,
        string? referencia, decimal importe, DateOnly fechaEmision, DateOnly vencimiento, DateTimeOffset ahora)
        : base(id, empresaId)
    {
        Sentido = sentido;
        TerceroId = terceroId;
        TerceroNombre = terceroNombre;
        Referencia = referencia;
        Importe = importe;
        FechaEmision = fechaEmision;
        Vencimiento = vencimiento;
        CreadoEn = ahora;
    }

    /// <summary>Cobro (cliente) o pago (proveedor).</summary>
    public SentidoMovimiento Sentido { get; private set; }

    /// <summary>Cliente o proveedor al que corresponde, si se conoce.</summary>
    public Guid? TerceroId { get; private set; }

    /// <summary>Nombre del tercero (desnormalizado: la migración funciona aunque el tercero no exista aún).</summary>
    public string TerceroNombre { get; private set; }

    /// <summary>Referencia del documento original (p. ej. el número de factura del sistema anterior).</summary>
    public string? Referencia { get; private set; }

    /// <summary>Importe total pendiente al implantar.</summary>
    public decimal Importe { get; private set; }

    public DateOnly FechaEmision { get; private set; }

    public DateOnly Vencimiento { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public static Resultado<PartidaCarteraInicial> Crear(
        Guid empresaId, SentidoMovimiento sentido, Guid? terceroId, string? terceroNombre,
        string? referencia, decimal importe, DateOnly fechaEmision, DateOnly vencimiento, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);

        var nombre = (terceroNombre ?? string.Empty).Trim();
        if (nombre.Length == 0)
        {
            return Resultado.Fallo<PartidaCarteraInicial>(Error.Validacion("cartera.tercero_vacio", "Indica el nombre del cliente o proveedor."));
        }

        if (nombre.Length > LongitudMaximaTercero)
        {
            return Resultado.Fallo<PartidaCarteraInicial>(Error.Validacion("cartera.tercero_largo", $"El nombre no puede superar {LongitudMaximaTercero} caracteres."));
        }

        if (importe <= 0m)
        {
            return Resultado.Fallo<PartidaCarteraInicial>(Error.Validacion("cartera.importe_invalido", "El importe debe ser mayor que cero."));
        }

        var referenciaLimpia = string.IsNullOrWhiteSpace(referencia) ? null : referencia.Trim();
        if (referenciaLimpia is { Length: > LongitudMaximaReferencia })
        {
            return Resultado.Fallo<PartidaCarteraInicial>(Error.Validacion("cartera.referencia_larga", $"La referencia no puede superar {LongitudMaximaReferencia} caracteres."));
        }

        var partida = new PartidaCarteraInicial(
            Guid.NewGuid(), empresaId, sentido, terceroId, nombre, referenciaLimpia,
            Redondeo.Dos(importe), fechaEmision, vencimiento, reloj.AhoraUtc);
        return Resultado.Ok(partida);
    }
}
