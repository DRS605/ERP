using AlxorCore.Nucleo.Comun;
using AlxorCore.Tesoreria.Dominio;

namespace AlxorCore.Tesoreria.Aplicacion;

/// <summary>En qué punto está una remesa de adeudos.</summary>
public enum SituacionRemesa
{
    /// <summary>El fichero está generado y aún no se ha entregado al banco.</summary>
    Preparada = 1,
    Presentada = 2,

    /// <summary>El banco ha anticipado su importe.</summary>
    Anticipada = 3,
    CobradaEnParte = 4,
    Cobrada = 5,

    /// <summary>Se han devuelto todos los adeudos sin llegar a cobrar ninguno.</summary>
    Devuelta = 6,
    Anulada = 7,
}

/// <summary>Un adeudo de una remesa.</summary>
public sealed record LineaRemesaDto(
    Guid Id, string TipoDocumento, Guid DocumentoId, int NumeroVencimiento, int TotalVencimientos, string Referencia, string Descripcion,
    Guid? ClienteId, string ClienteNombre, DateOnly FechaVencimiento, DateOnly FechaCargo, decimal Importe, string IdentificadorAdeudo,
    string Estado, Guid? MovimientoId, string? MotivoDevolucion, DateTimeOffset? DevueltaEn,
    Guid? MandatoId = null, string? MandatoReferencia = null, string? Iban = null, string? Secuencia = null)
{
    public DateOnly? FechaDevolucion { get; init; }

    public string? CodigoDevolucion { get; init; }

    /// <summary>Lo que cobró el banco por la devolución, con su IVA.</summary>
    public decimal GastosDevolucion { get; init; }

    /// <summary>La operación con el cargo de la devolución.</summary>
    public Guid? OperacionDevolucionId { get; init; }

    /// <summary>Los gastos se han reclamado al cliente.</summary>
    public bool GastosRepercutidos { get; init; }

    /// <summary>El motivo pide revisar la cuenta o el mandato del cliente antes de volver a domiciliarle.</summary>
    public bool RevisarMandato { get; init; }

    /// <summary>Lo que cobraría el banco por devolverlo, con IVA, según las condiciones de la cuenta.</summary>
    public decimal GastosPropuestos { get; init; }

    public static LineaRemesaDto Desde(LineaRemesaAdeudo l) => new(
        l.Id, l.TipoDocumento.ToString(), l.DocumentoId, l.NumeroVencimiento, l.TotalVencimientos, l.Referencia, l.Descripcion,
        l.ClienteId, l.ClienteNombre, l.FechaVencimiento, l.FechaCargo, l.Importe, l.IdentificadorAdeudo,
        l.Estado.ToString(), l.MovimientoId, l.MotivoDevolucion, l.DevueltaEn,
        l.MandatoId, l.MandatoReferencia, l.Iban is null ? null : CuentaIban.Formatear(l.Iban), l.Secuencia)
    {
        FechaDevolucion = l.FechaDevolucion, CodigoDevolucion = l.CodigoDevolucion, GastosDevolucion = l.GastosDevolucion, OperacionDevolucionId = l.OperacionDevolucionId,
        GastosRepercutidos = l.CargoGastosId is not null, RevisarMandato = MotivosDevolucionSepa.RevisarMandato(l.CodigoDevolucion),
    };
}

/// <summary>Una liquidación del banco.</summary>
/// <param name="Liquido">Lo que entra (o, en negativo, sale) por la cuenta con todo descontado.</param>
/// <param name="Operacion">El número de la operación que la recoge.</param>
public sealed record LiquidacionRemesaDto(TipoLiquidacion Tipo, DateOnly Fecha, int Adeudos, decimal Nominal, decimal Intereses, decimal Comisiones, decimal Liquido, Guid OperacionId, string? Operacion);

/// <summary>Una remesa como sale de la base de datos, sin su fichero ni sus adeudos.</summary>
public sealed record FilaRemesa(
    Guid Id, int Numero, FormatoRemesa Formato, string Esquema, string Secuencia, EstadoRemesa Estado, string NombreArchivo, DateTimeOffset CreadoEn, ModalidadRemesa Modalidad, DateOnly? FechaPresentacion,
    DateOnly? FechaAnticipo, DateOnly? FechaCobro, DateTimeOffset? AnuladaEn, string? MotivoAnulacion, Guid? CuentaBancariaId, string? IbanAbono, DateOnly? PrimerCargo, DateOnly? UltimoCargo,
    int Adeudos, int Devueltos, int Cobrados, decimal Nominal, decimal Devuelto, decimal PorCobrar);

/// <summary>Una remesa de adeudos (con sus líneas en el detalle).</summary>
/// <param name="NumeroAdeudos">Los que no se han devuelto.</param>
/// <param name="Total">El importe de los que no se han devuelto.</param>
public sealed record RemesaDto(
    Guid Id, int Numero, string Formato, string Esquema, string Secuencia, string Estado, string NombreArchivo, DateTimeOffset CreadoEn,
    DateOnly? FechaCargo, DateOnly? FechaCobro, int NumeroAdeudos, int Devueltos, decimal Total, DateTimeOffset? AnuladaEn, string? MotivoAnulacion,
    IReadOnlyList<LineaRemesaDto>? Lineas, Guid? CuentaBancariaId = null, string? IbanAbono = null)
{
    public SituacionRemesa Situacion { get; init; }

    public ModalidadRemesa Modalidad { get; init; } = ModalidadRemesa.Cobro;

    public DateOnly? FechaPresentacion { get; init; }

    public DateOnly? FechaAnticipo { get; init; }

    /// <summary>El último día de cargo. El primero es <see cref="FechaCargo"/>.</summary>
    public DateOnly? UltimoCargo { get; init; }

    /// <summary>El importe de todos los adeudos que se presentaron.</summary>
    public decimal Nominal { get; init; }

    public decimal Devuelto { get; init; }

    public decimal PorCobrar { get; init; }

    /// <summary>El nombre de la cuenta en la que se abona.</summary>
    public string? Cuenta { get; init; }

    public string? Notas { get; init; }

    public IReadOnlyList<LiquidacionRemesaDto> Liquidaciones { get; init; } = [];

    /// <summary>Las facturas de la entidad con sus comisiones.</summary>
    public IReadOnlyList<FacturaEntidad> Facturas { get; init; } = [];

    /// <summary>El IVA que aplica el banco a sus comisiones, si se ha pactado.</summary>
    public decimal? IvaComisiones { get; init; }

    /// <summary>La cuenta tiene la ficha de acreedor de su entidad: sus comisiones con IVA se pueden registrar como factura.</summary>
    public bool EntidadConFicha { get; init; }

    public static RemesaDto Desde(FilaRemesa f, string? cuenta)
    {
        ArgumentNullException.ThrowIfNull(f);
        return new(f.Id, f.Numero, f.Formato.ToString(), f.Esquema, f.Secuencia, f.Estado.ToString(), f.NombreArchivo, f.CreadoEn, f.PrimerCargo, f.FechaCobro, f.Adeudos - f.Devueltos, f.Devueltos,
            Redondeo.Dos(f.Nominal - f.Devuelto), f.AnuladaEn, f.MotivoAnulacion, null, f.CuentaBancariaId, f.IbanAbono is null ? null : CuentaIban.Formatear(f.IbanAbono))
        {
            Situacion = SituacionDe(f), Modalidad = f.Modalidad, FechaPresentacion = f.FechaPresentacion, FechaAnticipo = f.FechaAnticipo, UltimoCargo = f.UltimoCargo, Nominal = f.Nominal, Devuelto = f.Devuelto,
            PorCobrar = f.PorCobrar, Cuenta = cuenta,
        };
    }

    public static RemesaDto Desde(RemesaAdeudos r, string? cuenta)
    {
        ArgumentNullException.ThrowIfNull(r);
        var devueltos = r.Lineas.Where(l => l.Estado == EstadoLineaRemesa.Devuelta).ToList();
        var fila = new FilaRemesa(r.Id, r.Numero, r.Formato, r.Esquema, r.Secuencia, r.Estado, r.NombreArchivo, r.CreadoEn, r.Modalidad, r.FechaPresentacion, r.FechaAnticipo, r.FechaCobro, r.AnuladaEn,
            r.MotivoAnulacion, r.CuentaBancariaId, r.IbanAbono, r.Lineas.Count == 0 ? null : r.Lineas.Min(l => l.FechaCargo), r.Lineas.Count == 0 ? null : r.Lineas.Max(l => l.FechaCargo), r.Lineas.Count,
            devueltos.Count, r.Lineas.Count(l => l.Cobrada && l.Estado == EstadoLineaRemesa.Incluida), r.Lineas.Sum(l => l.Importe), devueltos.Sum(l => l.Importe), r.PorCobrar.Sum(l => l.Importe));
        return Desde(fila, cuenta) with
        {
            Notas = r.Notas, Facturas = r.Facturas,
            Lineas = r.Lineas.OrderBy(l => l.FechaCargo).ThenBy(l => l.ClienteNombre, StringComparer.CurrentCulture).ThenBy(l => l.Referencia, StringComparer.Ordinal).ThenBy(l => l.NumeroVencimiento)
                .Select(LineaRemesaDto.Desde).ToList(),
        };
    }

    private static SituacionRemesa SituacionDe(FilaRemesa f) =>
        f.Estado == EstadoRemesa.Anulada ? SituacionRemesa.Anulada
        : f.Estado == EstadoRemesa.Cobrada ? SituacionRemesa.Cobrada
        : f.Devueltos == f.Adeudos ? SituacionRemesa.Devuelta
        : f.Cobrados > 0 ? SituacionRemesa.CobradaEnParte
        : f.FechaAnticipo is not null ? SituacionRemesa.Anticipada
        : f.FechaPresentacion is not null ? SituacionRemesa.Presentada
        : SituacionRemesa.Preparada;
}

/// <summary>El fichero de una remesa, para volver a descargarlo.</summary>
public sealed record FicheroRemesaDto(string NombreArchivo, string Contenido, string TipoContenido);

/// <param name="Texto">En su número, el cliente o el documento de sus adeudos.</param>
/// <param name="Desde">El primer día de generación.</param>
public sealed record FiltroRemesas(DateOnly? Desde = null, DateOnly? Hasta = null, Guid? Cuenta = null, string? Texto = null);

/// <summary>Los datos que se cambian de una remesa. Con otra modalidad, solo mientras el banco no haya liquidado nada.</summary>
public sealed record ModificarRemesaComando(ModalidadRemesa Modalidad = ModalidadRemesa.Cobro, string? Notas = null);

/// <param name="Fecha">Null = hoy.</param>
/// <param name="Quitar">Quita la fecha: no se ha llegado a entregar.</param>
public sealed record PresentarRemesaComando(DateOnly? Fecha = null, bool Quitar = false);

public sealed record QuitarAdeudosComando(IReadOnlyList<Guid>? Adeudos = null);

/// <summary>Lo que cobra el banco por una liquidación.</summary>
/// <param name="Comisiones">Las comisiones y los gastos, sin IVA.</param>
/// <param name="Iva">El de las comisiones, si las factura.</param>
/// <param name="NumeroFactura">El de la factura de la entidad, obligatorio con IVA: se registra como factura de compra del acreedor de la cuenta.</param>
public sealed record GastosDelBanco(decimal Comisiones = 0m, decimal Iva = 0m, string? NumeroFactura = null);

/// <summary>El anticipo de una remesa al descuento.</summary>
/// <param name="Intereses">Los del descuento hasta el vencimiento.</param>
/// <param name="Comisiones">Exentas de IVA, como los intereses (LIVA, art. 20.Uno.18.º).</param>
public sealed record AnticiparRemesaComando(DateOnly? Fecha = null, decimal Intereses = 0m, decimal Comisiones = 0m);

/// <summary>Cobro de una remesa.</summary>
/// <param name="Fecha">Null = cada adeudo se cobra en su fecha de cargo.</param>
/// <param name="Hasta">Solo los que se cargan hasta ese día. Null = todos.</param>
public sealed record CobrarRemesaComando(DateOnly? Fecha = null, DateOnly? Hasta = null, GastosDelBanco? Gastos = null);

/// <summary>Un adeudo que devuelve el banco.</summary>
/// <param name="Codigo">El del motivo (AM04, MD06…).</param>
/// <param name="Motivo">Null = lo que significa el código.</param>
/// <param name="Gastos">Lo que cobra el banco por él, con su IVA.</param>
public sealed record AdeudoDevuelto(Guid LineaId, string? Codigo = null, string? Motivo = null, decimal Gastos = 0m);

/// <summary>Los adeudos que devuelve el banco en un día. Pueden ser de varias remesas.</summary>
/// <param name="Fecha">La del cargo en la cuenta. Null = hoy o, si es posterior, el día en que se cobraron.</param>
/// <param name="Iva">El IVA incluido en los gastos, si los factura la entidad.</param>
/// <param name="NumeroFactura">El de la factura de la entidad.</param>
/// <param name="Repercutir">Los gastos se reclaman a cada cliente.</param>
public sealed record DevolverAdeudosComando(IReadOnlyList<AdeudoDevuelto>? Adeudos = null, DateOnly? Fecha = null, decimal Iva = 0m, string? NumeroFactura = null, bool Repercutir = false);

/// <summary>Motivo de una anulación o de una devolución.</summary>
public sealed record MotivoRemesaComando(string? Motivo = null);

/// <summary>Lo que liquidaría el banco según las condiciones de la cuenta.</summary>
/// <param name="Aviso">Con el anticipo se pasa el límite de la línea de descuento.</param>
public sealed record PropuestaLiquidacionDto(TipoLiquidacion Tipo, DateOnly Fecha, int Adeudos, decimal Nominal, decimal Intereses, decimal Comisiones, decimal Iva, string? Aviso);

/// <summary>Una devolución del fichero del banco, con el adeudo al que corresponde.</summary>
/// <param name="Problema">Por qué no se puede registrar. Null si se puede.</param>
public sealed record DevolucionLeidaDto(int? RemesaNumero, Guid? RemesaId, Guid? LineaId, string Documento, string Cliente, decimal? Importe, string? Codigo, string? Motivo, bool RevisarMandato, decimal GastosPropuestos, string? Problema);

/// <summary>Las devoluciones de un fichero del banco.</summary>
/// <param name="IvaComisiones">El IVA pactado de las comisiones, para separar el de los gastos.</param>
/// <param name="EntidadConFicha">Las comisiones con IVA se pueden registrar como factura de la entidad.</param>
public sealed record DevolucionesLeidasDto(DateOnly? Fecha, IReadOnlyList<DevolucionLeidaDto> Devoluciones, decimal? IvaComisiones, bool EntidadConFicha);

public sealed record LeerDevolucionesComando(string? Contenido);
