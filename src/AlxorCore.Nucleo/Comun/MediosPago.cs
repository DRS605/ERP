namespace AlxorCore.Nucleo.Comun;

/// <summary>
/// Medio (tipo de documento) con el que se cobra o se paga un vencimiento: decide si va en una remesa de
/// recibos, si se paga por transferencia o confirming y con qué método se registra el cobro o el pago. Los
/// valores coinciden con el medio habitual de la ficha del proveedor, para poder usar uno en lugar del otro.
/// </summary>
public enum MedioPago
{
    /// <summary>Sin indicar: no restringe nada (como antes de existir el medio).</summary>
    NoIndicado = 0,

    /// <summary>Transferencia bancaria.</summary>
    Transferencia = 1,

    /// <summary>Recibo domiciliado (adeudo SEPA): lo carga quien cobra en la cuenta de quien paga.</summary>
    Domiciliacion = 2,

    /// <summary>Efectivo (caja).</summary>
    Efectivo = 3,

    /// <summary>Tarjeta.</summary>
    Tarjeta = 4,

    /// <summary>Pagaré.</summary>
    Pagare = 5,

    /// <summary>Confirming: el banco paga al proveedor por cuenta de la empresa.</summary>
    Confirming = 6,

    /// <summary>Otro medio sin efecto en remesas ni ficheros.</summary>
    Otro = 7,

    /// <summary>Cheque o talón.</summary>
    Cheque = 8,

    /// <summary>Compensación de saldos con el tercero.</summary>
    Compensacion = 9,
}

/// <summary>Para qué se puede elegir una forma de pago: cobros a clientes, pagos a proveedores o los dos.</summary>
public enum UsoFormaPago
{
    /// <summary>Cobros y pagos.</summary>
    Ambos = 0,

    /// <summary>Solo cobros a clientes (facturas emitidas).</summary>
    Cobros = 1,

    /// <summary>Solo pagos a proveedores y acreedores (gastos y facturas recibidas).</summary>
    Pagos = 2,
}

/// <summary>Qué permite cada medio de pago y cómo se llama.</summary>
public static class MediosPago
{
    /// <summary>Nombre del medio para mostrar y para el método del cobro o pago registrado.</summary>
    public static string Etiqueta(MedioPago medio) => medio switch
    {
        MedioPago.Transferencia => "Transferencia",
        MedioPago.Domiciliacion => "Recibo domiciliado",
        MedioPago.Efectivo => "Efectivo",
        MedioPago.Tarjeta => "Tarjeta",
        MedioPago.Pagare => "Pagaré",
        MedioPago.Confirming => "Confirming",
        MedioPago.Cheque => "Cheque",
        MedioPago.Compensacion => "Compensación",
        MedioPago.Otro => "Otro",
        _ => "Sin indicar",
    };

    /// <summary>En minúsculas, para insertarlo en una frase («se cobra por transferencia»).</summary>
    public static string EnFrase(MedioPago medio) => medio switch
    {
        MedioPago.Domiciliacion => "recibo domiciliado",
        MedioPago.Pagare => "pagaré",
        MedioPago.Compensacion => "compensación",
        _ => Etiqueta(medio).ToLowerInvariant(),
    };

    /// <summary>¿Un cobro con este medio puede ir en una remesa de recibos (adeudos SEPA o Cuaderno 19)?</summary>
    public static bool AdmiteRemesaRecibos(MedioPago medio) => medio is MedioPago.NoIndicado or MedioPago.Otro or MedioPago.Domiciliacion;

    /// <summary>¿Un pago con este medio puede ir en un fichero de transferencias?</summary>
    public static bool AdmiteTransferencia(MedioPago medio) => medio is MedioPago.NoIndicado or MedioPago.Otro or MedioPago.Transferencia;

    /// <summary>¿Quien paga con este medio tiene que ingresar el dinero en una cuenta de quien cobra?</summary>
    public static bool SeIngresaEnCuenta(MedioPago medio) => medio is MedioPago.NoIndicado or MedioPago.Otro or MedioPago.Transferencia or MedioPago.Confirming;

    /// <summary>¿Un pago con este medio puede ir en una remesa de confirming?</summary>
    public static bool AdmiteConfirming(MedioPago medio) => medio is MedioPago.NoIndicado or MedioPago.Otro or MedioPago.Confirming;

    /// <summary>
    /// Por qué un pago con este medio no lo emite la empresa desde un fichero bancario (ni transferencia ni
    /// confirming), o null si alguno de los dos le vale.
    /// </summary>
    public static string? MotivoSinFicheroPago(MedioPago medio) => medio switch
    {
        MedioPago.Domiciliacion => "se paga por recibo domiciliado: lo carga el proveedor en la cuenta, no se le transfiere.",
        MedioPago.Efectivo or MedioPago.Tarjeta or MedioPago.Cheque or MedioPago.Pagare or MedioPago.Compensacion =>
            $"se paga con {EnFrase(medio)}, no desde un fichero bancario.",
        _ => null,
    };

    /// <summary>¿Una forma de pago con este uso se puede elegir para cobros a clientes?</summary>
    public static bool ValeParaCobros(UsoFormaPago uso) => uso != UsoFormaPago.Pagos;

    /// <summary>¿Una forma de pago con este uso se puede elegir para pagos a proveedores?</summary>
    public static bool ValeParaPagos(UsoFormaPago uso) => uso != UsoFormaPago.Cobros;
}
