using AlxorCore.Nucleo.Comun;
using AlxorCore.Tesoreria.Dominio;

namespace AlxorCore.Tesoreria.Aplicacion;

/// <summary>En qué punto está una remesa de pagos.</summary>
public enum SituacionRemesaPago
{
    PendienteAprobacion = 1,

    /// <summary>El fichero está generado y aún no se ha entregado al banco.</summary>
    Preparada = 2,
    Presentada = 3,
    PagadaEnParte = 4,
    Pagada = 5,

    /// <summary>El banco no ha hecho ninguno de sus pagos.</summary>
    Rechazada = 6,
    Anulada = 7,
}

/// <summary>Un vencimiento de una remesa de pagos.</summary>
/// <param name="Referencia">El número de factura del proveedor.</param>
/// <param name="Registro">El número con el que está registrada en la empresa.</param>
/// <param name="Importe">En negativo, un abono que se descuenta.</param>
/// <param name="Transferencia">El identificador de la transferencia en la que va: los de un mismo proveedor pueden ir en una.</param>
public sealed record LineaRemesaPagoDto(
    Guid Id, string TipoDocumento, Guid DocumentoId, int NumeroVencimiento, int TotalVencimientos, string Referencia, string Descripcion, string? Registro, Guid? ProveedorId, string ProveedorNombre,
    DateOnly FechaDocumento, DateOnly FechaVencimiento, DateOnly FechaCargo, decimal Importe, string Transferencia, string? Iban, string? Bic, string? Titular, string Estado, Guid? MovimientoId)
{
    public DateOnly? FechaRechazo { get; init; }

    public string? CodigoRechazo { get; init; }

    public string? MotivoRechazo { get; init; }

    /// <summary>Lo que cobró el banco por el rechazo, con su IVA.</summary>
    public decimal GastosRechazo { get; init; }

    /// <summary>La operación con el abono de lo devuelto.</summary>
    public Guid? OperacionRechazoId { get; init; }

    /// <summary>El motivo pide revisar la cuenta del proveedor antes de volver a pagarle.</summary>
    public bool RevisarCuenta { get; init; }

    public DateTimeOffset? AvisadoEn { get; init; }

    public static LineaRemesaPagoDto Desde(LineaRemesaPago l)
    {
        ArgumentNullException.ThrowIfNull(l);
        return new(l.Id, l.TipoDocumento.ToString(), l.DocumentoId, l.NumeroVencimiento, l.TotalVencimientos, l.Referencia, l.Descripcion, l.Registro, l.ProveedorId, l.ProveedorNombre,
            l.FechaDocumento, l.FechaVencimiento, l.FechaCargo, l.Importe, l.Transferencia, l.Iban is null ? null : CuentaIban.Formatear(l.Iban), l.Bic, l.Titular, l.Estado.ToString(), l.MovimientoId)
        {
            FechaRechazo = l.FechaRechazo, CodigoRechazo = l.CodigoRechazo, MotivoRechazo = l.MotivoRechazo, GastosRechazo = l.GastosRechazo, OperacionRechazoId = l.OperacionRechazoId,
            RevisarCuenta = MotivosRechazoPago.RevisarCuenta(l.CodigoRechazo), AvisadoEn = l.AvisadoEn,
        };
    }
}

/// <summary>Una remesa de pagos como sale de la base de datos, sin su fichero ni sus vencimientos.</summary>
public sealed record FilaRemesaPago(
    Guid Id, int Numero, FormatoRemesaPago Formato, EstadoRemesaPago Estado, string NombreArchivo, DateTimeOffset CreadoEn, string CreadoPor, DateOnly FechaEjecucion, DateOnly? FechaPresentacion, DateOnly? FechaPago,
    DateTimeOffset? AnuladaEn, string? MotivoAnulacion, Guid? CuentaBancariaId, string IbanCargo, DateOnly? PrimerCargo, DateOnly? UltimoCargo, int Vencimientos, int Transferencias, int Rechazados, int Pagados,
    decimal Nominal, decimal Rechazado, decimal PorPagar);

/// <summary>Una remesa de pagos (con sus vencimientos en la ficha).</summary>
/// <param name="Transferencias">Cuántos pagos hace el banco: en uno pueden ir varias facturas de un proveedor.</param>
/// <param name="Total">El importe sin lo rechazado.</param>
public sealed record RemesaDePagoDto(
    Guid Id, int Numero, FormatoRemesaPago Formato, EstadoRemesaPago Estado, SituacionRemesaPago Situacion, string NombreArchivo, DateTimeOffset CreadoEn, string CreadoPor, DateOnly FechaEjecucion,
    DateOnly? PrimerCargo, DateOnly? UltimoCargo, DateOnly? FechaPresentacion, DateOnly? FechaPago, DateTimeOffset? AnuladaEn, string? MotivoAnulacion, Guid? CuentaBancariaId, string? Cuenta, string IbanCargo,
    int Vencimientos, int Transferencias, decimal Nominal, decimal Rechazado, decimal Total, decimal PorPagar)
{
    public bool Agrupada { get; init; }

    public bool CargoUnico { get; init; }

    public bool Inmediata { get; init; }

    public string? Notas { get; init; }

    public IReadOnlyList<LineaRemesaPagoDto>? Lineas { get; init; }

    public IReadOnlyList<LiquidacionRemesaDto> Liquidaciones { get; init; } = [];

    /// <summary>Las facturas de la entidad con sus comisiones.</summary>
    public IReadOnlyList<FacturaEntidad> Facturas { get; init; } = [];

    /// <summary>El IVA que aplica el banco a sus comisiones, si se ha pactado.</summary>
    public decimal? IvaComisiones { get; init; }

    /// <summary>La cuenta tiene la ficha de acreedor de su entidad: sus comisiones con IVA se pueden registrar como factura.</summary>
    public bool EntidadConFicha { get; init; }

    public static RemesaDePagoDto Desde(FilaRemesaPago f, string? cuenta)
    {
        ArgumentNullException.ThrowIfNull(f);
        return new(f.Id, f.Numero, f.Formato, f.Estado, SituacionDe(f), f.NombreArchivo, f.CreadoEn, f.CreadoPor, f.FechaEjecucion, f.PrimerCargo, f.UltimoCargo, f.FechaPresentacion, f.FechaPago, f.AnuladaEn,
            f.MotivoAnulacion, f.CuentaBancariaId, cuenta, CuentaIban.Formatear(f.IbanCargo), f.Vencimientos, f.Transferencias, f.Nominal, f.Rechazado, Redondeo.Dos(f.Nominal - f.Rechazado), f.PorPagar);
    }

    public static RemesaDePagoDto Desde(RemesaPago r, string? cuenta)
    {
        ArgumentNullException.ThrowIfNull(r);
        var rechazadas = r.Lineas.Where(l => l.Estado == EstadoLineaPago.Rechazada).ToList();
        var fila = new FilaRemesaPago(r.Id, r.Numero, r.Formato, r.Estado, r.NombreArchivo, r.CreadoEn, r.CreadoPor, r.FechaEjecucion, r.FechaPresentacion, r.FechaPago, r.AnuladaEn, r.MotivoAnulacion,
            r.CuentaBancariaId, r.IbanCargo, r.Lineas.Min(l => (DateOnly?)l.FechaCargo), r.Lineas.Max(l => (DateOnly?)l.FechaCargo), r.Lineas.Count, r.Lineas.Select(l => l.Transferencia).Distinct().Count(),
            rechazadas.Count, r.Lineas.Count(l => l.Pagada && l.Estado == EstadoLineaPago.Incluida), r.Lineas.Sum(l => l.Importe), rechazadas.Sum(l => l.Importe), r.PorPagar.Sum(l => l.Importe));
        return Desde(fila, cuenta) with
        {
            Agrupada = r.Agrupada, CargoUnico = r.CargoUnico, Inmediata = r.Inmediata, Notas = r.Notas, Facturas = r.Facturas,
            Lineas = r.Transferencias.SelectMany(t => t.Lineas).Select(LineaRemesaPagoDto.Desde).ToList(),
        };
    }

    private static SituacionRemesaPago SituacionDe(FilaRemesaPago f) =>
        f.Estado == EstadoRemesaPago.Anulada ? SituacionRemesaPago.Anulada
        : f.Estado == EstadoRemesaPago.PendienteAprobacion ? SituacionRemesaPago.PendienteAprobacion
        : f.Rechazados == f.Vencimientos ? SituacionRemesaPago.Rechazada
        : f.Estado == EstadoRemesaPago.Pagada ? SituacionRemesaPago.Pagada
        : f.Pagados > 0 ? SituacionRemesaPago.PagadaEnParte
        : f.FechaPresentacion is not null ? SituacionRemesaPago.Presentada
        : SituacionRemesaPago.Preparada;
}

/// <summary>Un vencimiento por pagar, o un abono por descontar, con su situación para una remesa.</summary>
/// <param name="Numero">El del vencimiento dentro del documento.</param>
/// <param name="Referencia">El número de factura del proveedor.</param>
/// <param name="Pendiente">En negativo, un abono: se descuenta de lo que se paga a ese proveedor en la remesa.</param>
/// <param name="Iban">La cuenta en la que se le paga: la de sus condiciones en la empresa o su predeterminada para pagos.</param>
/// <param name="BancoPropioId">La cuenta de la empresa desde la que se le paga siempre, si tiene una fijada.</param>
/// <param name="Admitido">Puede ir en una remesa de ese formato con cargo en esa cuenta. Si no, <paramref name="Motivo"/>.</param>
/// <param name="Bloqueado">El proveedor tiene los pagos bloqueados.</param>
/// <param name="RemesaNumero">La remesa en la que ya está.</param>
public sealed record VencimientoPagableDto(
    TipoDocumentoTesoreria Tipo, Guid DocumentoId, int Numero, int TotalPlazos, string Referencia, string? Registro, string? Concepto, Guid? ProveedorId, string ProveedorNombre, DateOnly FechaDocumento,
    DateOnly FechaVencimiento, decimal Importe, decimal Pendiente, string? FormaPago, string? Iban, string? Titular, Guid? BancoPropioId, string? BancoPropio, bool Admitido, string? Motivo, bool Bloqueado,
    Guid? RemesaId, int? RemesaNumero);

/// <summary>Un vencimiento que se quiere pagar en una remesa.</summary>
/// <param name="Importe">Null = todo lo que le queda pendiente.</param>
public sealed record VencimientoPorPagar(TipoDocumentoTesoreria Tipo, Guid DocumentoId, int Numero = 1, decimal? Importe = null);

/// <summary>Datos para generar una remesa de pagos.</summary>
/// <param name="GastoIds">Facturas enteras: todo lo que tienen pendiente.</param>
/// <param name="Fecha">El día en que el banco hace las transferencias; en un confirming, el primero en el que puede pagar. Null = el siguiente día laborable.</param>
/// <param name="CuentaBancariaId">La cuenta de cargo. Null = la de los datos de cobro de la empresa.</param>
/// <param name="Agrupar">Una sola transferencia por proveedor. Si se le descuenta un abono, va siempre agrupada.</param>
/// <param name="CargoUnico">El banco carga todas las transferencias de una vez.</param>
public sealed record GenerarRemesaPagoComando(
    FormatoRemesaPago Formato = FormatoRemesaPago.Transferencia, IReadOnlyList<VencimientoPorPagar>? Vencimientos = null, IReadOnlyList<Guid>? GastoIds = null, DateOnly? Fecha = null, Guid? CuentaBancariaId = null,
    bool Agrupar = false, bool CargoUnico = true, bool Inmediata = false, string? Notas = null);

/// <summary>Una remesa de pagos recién generada, con lo que se ha quedado fuera y por qué.</summary>
public sealed record RemesaPagoGenerada(RemesaDePagoDto Remesa, IReadOnlyList<string> Omitidos);

/// <summary>Los datos que se cambian de una remesa de pagos. Con otra fecha u otra forma de cargo, solo antes de presentarla.</summary>
public sealed record ModificarRemesaPagoComando(DateOnly? FechaEjecucion = null, bool? CargoUnico = null, bool? Inmediata = null, string? Notas = null);

/// <param name="Lineas">Los vencimientos que se quitan.</param>
public sealed record QuitarPagosComando(IReadOnlyList<Guid>? Lineas = null);

/// <summary>Pago de una remesa.</summary>
/// <param name="Fecha">Null = cada vencimiento se paga en su fecha de cargo.</param>
/// <param name="Hasta">Solo los que se cargan hasta ese día. Null = todos.</param>
public sealed record PagarRemesaComando(DateOnly? Fecha = null, DateOnly? Hasta = null, GastosDelBanco? Gastos = null);

/// <summary>Un pago que rechaza o devuelve el banco.</summary>
/// <param name="LineaId">Cualquiera de los vencimientos de la transferencia: se rechaza entera.</param>
/// <param name="Codigo">El del motivo (AC01, AC04…).</param>
/// <param name="Motivo">Null = lo que significa el código.</param>
/// <param name="Gastos">Lo que cobra el banco por él, con su IVA.</param>
public sealed record PagoRechazado(Guid LineaId, string? Codigo = null, string? Motivo = null, decimal Gastos = 0m);

/// <summary>Los pagos que rechaza o devuelve el banco en un día. Pueden ser de varias remesas.</summary>
/// <param name="Fecha">La del abono en la cuenta. Null = hoy o, si es posterior, el día en que se pagaron.</param>
/// <param name="Iva">El IVA incluido en los gastos, si los factura la entidad.</param>
/// <param name="NumeroFactura">El de la factura de la entidad.</param>
public sealed record RechazarPagosComando(IReadOnlyList<PagoRechazado>? Pagos = null, DateOnly? Fecha = null, decimal Iva = 0m, string? NumeroFactura = null);

/// <summary>Lo que cargaría el banco según las condiciones de la cuenta.</summary>
public sealed record PropuestaPagoDto(DateOnly Fecha, int Vencimientos, int Transferencias, decimal Nominal, decimal Comisiones, decimal Iva);

/// <summary>Un rechazo del fichero del banco, con el pago al que corresponde.</summary>
/// <param name="LineaId">Uno de los vencimientos de la transferencia.</param>
/// <param name="Problema">Por qué no se puede registrar. Null si se puede.</param>
public sealed record RechazoLeidoDto(int? RemesaNumero, Guid? RemesaId, Guid? LineaId, string Documento, string Proveedor, decimal? Importe, string? Codigo, string? Motivo, bool RevisarCuenta, string? Problema);

/// <summary>Los rechazos de un fichero del banco.</summary>
/// <param name="EntidadConFicha">Las comisiones con IVA se pueden registrar como factura de la entidad.</param>
public sealed record RechazosLeidosDto(DateOnly? Fecha, IReadOnlyList<RechazoLeidoDto> Rechazos, decimal? IvaComisiones, bool EntidadConFicha);
