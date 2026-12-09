using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Terceros.Dominio;

/// <summary>Rol contable/comercial de un tercero (determina la raíz de su subcuenta y el signo).</summary>
public enum TipoTercero
{
    /// <summary>Cliente (cuenta 430, cobros).</summary>
    Cliente = 1,

    /// <summary>Proveedor (cuenta 400, pagos).</summary>
    Proveedor = 2,
}

/// <summary>
/// <b>Condiciones de un tercero en una empresa</b> (el <i>overlay por empresa</i> del modelo Hispatec
/// ClientesEmpresas/ProveedoresEmpresa). El tercero (cliente/proveedor) es un maestro del grupo, pero
/// su <b>cuenta contable, forma de cobro/pago, días de vencimiento y banco de domiciliación</b> pueden
/// diferir en cada empresa del grupo. Esta entidad guarda esa capa por <see cref="EmpresaId"/>, y es la
/// que alimenta la generación de vencimientos (cartera) y el asiento.
/// </summary>
public sealed class CondicionesTerceroEmpresa : RaizAgregadoEmpresa<Guid>
{
    public const int LongitudMaximaCuenta = 15;
    public const int DiasMaximos = 365;

    private CondicionesTerceroEmpresa(Guid id)
        : base(id, Guid.Empty)
    {
    }

    private CondicionesTerceroEmpresa(Guid id, Guid empresaId, TipoTercero tipo, Guid terceroId, DateTimeOffset ahora)
        : base(id, empresaId)
    {
        Tipo = tipo;
        TerceroId = terceroId;
        CreadoEn = ahora;
        ActualizadoEn = ahora;
    }

    /// <summary>Rol del tercero (cliente/proveedor).</summary>
    public TipoTercero Tipo { get; private set; }

    /// <summary>Identificador del cliente o proveedor (maestro del grupo).</summary>
    public Guid TerceroId { get; private set; }

    /// <summary>Código de la cuenta/subcuenta contable del tercero en esta empresa. Null = automática.</summary>
    public string? CuentaContable { get; private set; }

    /// <summary>Forma de cobro (cliente) o de pago (proveedor) por defecto en esta empresa. Null = sin fijar.</summary>
    public Guid? FormaPagoId { get; private set; }

    /// <summary>Días hasta el vencimiento. 0 = usar los de la forma de cobro/pago.</summary>
    public int DiasVencimiento { get; private set; }

    /// <summary>Día del mes de cobro/pago (1-31). 0 = sin día fijo. Habitual en domiciliaciones.</summary>
    public int DiaVencimientoFijo { get; private set; }

    /// <summary>IBAN para domiciliar cobros (adeudos SEPA) o para pagar por transferencia. Null = sin IBAN.</summary>
    public string? IbanDomiciliacion { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

    public static Resultado<CondicionesTerceroEmpresa> Crear(Guid empresaId, TipoTercero tipo, Guid terceroId, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (terceroId == Guid.Empty)
        {
            return Resultado.Fallo<CondicionesTerceroEmpresa>(Error.Validacion("condiciones.tercero_requerido", "Falta el tercero."));
        }

        return Resultado.Ok(new CondicionesTerceroEmpresa(Guid.NewGuid(), empresaId, tipo, terceroId, reloj.AhoraUtc));
    }

    public Resultado Establecer(string? cuentaContable, Guid? formaPagoId, int diasVencimiento, int diaVencimientoFijo, string? ibanDomiciliacion, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);

        if (diasVencimiento is < 0 or > DiasMaximos)
        {
            return Resultado.Fallo(Error.Validacion("condiciones.dias_invalidos", "Los días de vencimiento no son válidos."));
        }

        if (diaVencimientoFijo is < 0 or > 31)
        {
            return Resultado.Fallo(Error.Validacion("condiciones.dia_fijo_invalido", "El día de vencimiento fijo no es válido (1-31)."));
        }

        CuentaContable = NormalizarCuenta(cuentaContable);
        FormaPagoId = formaPagoId is { } f && f != Guid.Empty ? f : null;
        DiasVencimiento = diasVencimiento;
        DiaVencimientoFijo = diaVencimientoFijo;
        IbanDomiciliacion = NormalizarIban(ibanDomiciliacion);
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    private static string? NormalizarCuenta(string? cuenta)
    {
        if (string.IsNullOrWhiteSpace(cuenta))
        {
            return null;
        }

        var limpio = cuenta.Trim();
        return limpio.Length > LongitudMaximaCuenta ? limpio[..LongitudMaximaCuenta] : limpio;
    }

    private static string? NormalizarIban(string? iban) =>
        string.IsNullOrWhiteSpace(iban) ? null : iban.Replace(" ", string.Empty, StringComparison.Ordinal).ToUpperInvariant();
}
