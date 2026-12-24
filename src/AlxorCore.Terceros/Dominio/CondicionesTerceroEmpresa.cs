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
/// ClientesEmpresas/ProveedoresEmpresa). El tercero (cliente/proveedor) es un maestro del grupo, pero su
/// <b>forma de cobro/pago, días de vencimiento, días de pago, la cuenta bancaria por la que se le cobra o
/// paga, el banco propio, la cuenta de gasto y la tarifa de venta</b> pueden diferir en cada empresa del grupo. La subcuenta
/// contable no va aquí: es de Contabilidad (cada empresa tiene la suya enlazada al tercero).
/// </summary>
public sealed class CondicionesTerceroEmpresa : RaizAgregadoEmpresa<Guid>
{
    public const int DiasMaximos = 365;
    public const int MaximoDiasPago = 3;
    public const int LongitudMinimaCuentaGasto = 3;
    /// <summary>Lo más largo que admite un código del plan contable (la columna guarda hasta 15 por compatibilidad).</summary>
    public const int LongitudMaximaCuentaGasto = 12;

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

    /// <summary>Forma de cobro (cliente) o de pago (proveedor) por defecto en esta empresa. Null = la habitual del tercero.</summary>
    public Guid? FormaPagoId { get; private set; }

    /// <summary>Días hasta el vencimiento cuando no hay forma de cobro/pago que los fije. 0 = al contado.</summary>
    public int DiasVencimiento { get; private set; }

    /// <summary>Primer día de pago del mes (1-31; 0 = ninguno). Los tres se guardan ordenados.</summary>
    public int DiaPago1 { get; private set; }

    /// <summary>Segundo día de pago del mes (0 = ninguno).</summary>
    public int DiaPago2 { get; private set; }

    /// <summary>Tercer día de pago del mes (0 = ninguno).</summary>
    public int DiaPago3 { get; private set; }

    /// <summary>
    /// Cuenta bancaria del tercero (de su pestaña Bancos) por la que se le cobra o se le paga en esta
    /// empresa. Null = la predeterminada para cobros o pagos.
    /// </summary>
    public Guid? CuentaBancariaSujetoId { get; private set; }

    /// <summary>Banco propio de la empresa por el que se giran sus cobros o se hacen sus pagos. Null = el que se elija al remesar.</summary>
    public Guid? CuentaBancariaEmpresaId { get; private set; }

    /// <summary>Cuenta de gasto por defecto (solo proveedores): la del asiento de sus facturas. Null = la de las reglas contables.</summary>
    public string? CuentaGasto { get; private set; }

    /// <summary>Tarifa de venta en esta empresa (solo clientes). Null = la de su ficha.</summary>
    public Guid? TarifaId { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

    /// <summary>Días de pago fijados, ordenados (vacío si no hay).</summary>
    public IReadOnlyList<int> DiasPago => new[] { DiaPago1, DiaPago2, DiaPago3 }.Where(d => d > 0).ToList();

    public static Resultado<CondicionesTerceroEmpresa> Crear(Guid empresaId, TipoTercero tipo, Guid terceroId, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (terceroId == Guid.Empty)
        {
            return Resultado.Fallo<CondicionesTerceroEmpresa>(Error.Validacion("condiciones.tercero_requerido", "Falta el tercero."));
        }

        return Resultado.Ok(new CondicionesTerceroEmpresa(Guid.NewGuid(), empresaId, tipo, terceroId, reloj.AhoraUtc));
    }

    /// <summary>
    /// Fija las condiciones. Los días de pago se ordenan y se quitan los repetidos (un 0 es «sin día»); la
    /// cuenta de gasto solo la admite un proveedor y ha de ser de los grupos 6 (gastos) o 2 (inmovilizado).
    /// </summary>
    public Resultado Establecer(Guid? formaPagoId, int diasVencimiento, IReadOnlyCollection<int>? diasPago, Guid? cuentaBancariaSujetoId,
        Guid? cuentaBancariaEmpresaId, string? cuentaGasto, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);

        if (diasVencimiento is < 0 or > DiasMaximos)
        {
            return Resultado.Fallo(Error.Validacion("condiciones.dias_invalidos", $"Los días hasta el vencimiento han de estar entre 0 y {DiasMaximos}."));
        }

        var dias = (diasPago ?? []).Where(d => d != 0).ToList();
        if (dias.FirstOrDefault(d => d is < 1 or > 31) is var malo && malo != 0)
        {
            return Resultado.Fallo(Error.Validacion("condiciones.dia_pago_invalido", $"El día de pago {malo} no es válido: ha de ser un día del mes (1-31)."));
        }

        dias = dias.Distinct().Order().ToList();
        if (dias.Count > MaximoDiasPago)
        {
            return Resultado.Fallo(Error.Validacion("condiciones.demasiados_dias_pago", $"Se pueden fijar {MaximoDiasPago} días de pago al mes como máximo."));
        }

        var gasto = string.IsNullOrWhiteSpace(cuentaGasto) ? null : cuentaGasto.Trim();
        if (gasto is not null)
        {
            if (Tipo != TipoTercero.Proveedor)
            {
                return Resultado.Fallo(Error.Validacion("condiciones.cuenta_gasto_solo_proveedor", "La cuenta de gasto solo se fija en los proveedores."));
            }

            if (gasto.Length is < LongitudMinimaCuentaGasto or > LongitudMaximaCuentaGasto || !gasto.All(char.IsAsciiDigit) || gasto[0] is not ('6' or '2'))
            {
                return Resultado.Fallo(Error.Validacion("condiciones.cuenta_gasto_invalida",
                    $"La cuenta de gasto «{gasto}» no es válida: han de ser de {LongitudMinimaCuentaGasto} a {LongitudMaximaCuentaGasto} dígitos de los grupos 6 (gastos) o 2 (inmovilizado)."));
            }
        }

        FormaPagoId = Valor(formaPagoId);
        DiasVencimiento = diasVencimiento;
        DiaPago1 = dias.Count > 0 ? dias[0] : 0;
        DiaPago2 = dias.Count > 1 ? dias[1] : 0;
        DiaPago3 = dias.Count > 2 ? dias[2] : 0;
        CuentaBancariaSujetoId = Valor(cuentaBancariaSujetoId);
        CuentaBancariaEmpresaId = Valor(cuentaBancariaEmpresaId);
        CuentaGasto = gasto;
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    /// <summary>Pone o quita la tarifa de venta que tiene solo en esta empresa.</summary>
    public Resultado EstablecerTarifa(Guid? tarifaId, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        var tarifa = Valor(tarifaId);
        if (tarifa is not null && Tipo != TipoTercero.Cliente)
        {
            return Resultado.Fallo(Error.Validacion("condiciones.tarifa_solo_cliente", "La tarifa de venta solo se fija en los clientes."));
        }

        TarifaId = tarifa;
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    /// <summary>Deja de usar una cuenta bancaria del tercero que se ha eliminado (vuelve a la predeterminada).</summary>
    public void OlvidarCuentaBancariaSujeto(IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        CuentaBancariaSujetoId = null;
        ActualizadoEn = reloj.AhoraUtc;
    }

    private static Guid? Valor(Guid? id) => id is { } g && g != Guid.Empty ? g : null;
}
