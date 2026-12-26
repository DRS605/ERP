using AlxorCore.Nucleo.Comun;

namespace AlxorCore.Recepcion.Dominio;

/// <summary>De dónde salen los datos leídos de un documento.</summary>
public enum FormatoFactura
{
    /// <summary>No se ha podido leer: una foto o un PDF escaneado.</summary>
    Ninguno = 0,

    /// <summary>Factura electrónica Facturae 3.x.</summary>
    Facturae = 1,

    /// <summary>Factura electrónica UBL 2.1.</summary>
    Ubl = 2,

    /// <summary>Factura electrónica CII (UN/CEFACT), suelta o dentro de un PDF (Factur-X, ZUGFeRD).</summary>
    Cii = 3,

    /// <summary>El texto de un PDF.</summary>
    Pdf = 4,
}

/// <summary>Lo que se ha leído de una factura recibida. Es una propuesta: quien la registra la confirma o la corrige. Los importes, en la moneda de la factura; los de un abono, en negativo.</summary>
public sealed record FacturaLeida
{
    public const int MaximoLineas = 500;

    public FormatoFactura Formato { get; init; }

    /// <summary>El NIF de quien la expide, o su NIF-IVA si es de otro país.</summary>
    public string? Nif { get; init; }

    public string? Nombre { get; init; }

    public DomicilioLeido? Domicilio { get; init; }

    /// <summary>A quién va dirigida.</summary>
    public string? NifDestinatario { get; init; }

    /// <summary>Con su serie.</summary>
    public string? Numero { get; init; }

    public DateOnly? Fecha { get; init; }

    public DateOnly? FechaOperacion { get; init; }

    public string Divisa { get; init; } = DivisasConocidas.Euro;

    public decimal? Base { get; init; }

    /// <summary>El que trae escrito, con impuestos y retención.</summary>
    public decimal? Total { get; init; }

    public decimal? PorcentajeRetencion { get; init; }

    public decimal? Retencion { get; init; }

    /// <summary>La cuenta en la que pide que se le pague.</summary>
    public string? Iban { get; init; }

    /// <summary>Es una rectificativa.</summary>
    public bool Rectificativa { get; init; }

    public RectificacionLeida? Rectifica { get; init; }

    public IReadOnlyList<ImpuestoLeido> Impuestos { get; init; } = [];

    public IReadOnlyList<LineaLeida> Lineas { get; init; } = [];

    public IReadOnlyList<VencimientoLeido> Vencimientos { get; init; } = [];

    /// <summary>Los números de los pedidos que cita.</summary>
    public IReadOnlyList<string> Pedidos { get; init; } = [];

    /// <summary>Los números de los albaranes que cita.</summary>
    public IReadOnlyList<string> Albaranes { get; init; } = [];

    /// <summary>Es una factura electrónica: sus datos no son una estimación.</summary>
    public bool Electronica => Formato is FormatoFactura.Facturae or FormatoFactura.Ubl or FormatoFactura.Cii;
}

public sealed record DomicilioLeido(string? Calle, string? CodigoPostal, string? Poblacion, string? Provincia, string? Pais, string? Correo = null, string? Telefono = null);

/// <summary>La factura que corrige una rectificativa.</summary>
/// <param name="PorSustitucion">Trae los importes correctos en lugar de la diferencia.</param>
public sealed record RectificacionLeida(string? Numero, DateOnly? Fecha, bool PorSustitucion, string? Motivo);

/// <param name="Porcentaje">El tipo. Cero si está exenta o no sujeta.</param>
/// <param name="Exencion">Por qué no lleva impuesto, si lo dice.</param>
public sealed record ImpuestoLeido(decimal Porcentaje, decimal Base, decimal Cuota, decimal Recargo = 0m, string? Exencion = null);

/// <param name="Importe">Con sus descuentos y sin impuestos.</param>
public sealed record LineaLeida(string Descripcion, decimal Cantidad, decimal Precio, decimal Importe)
{
    /// <summary>El código que le da el proveedor.</summary>
    public string? Referencia { get; init; }

    /// <summary>El código que le da la empresa.</summary>
    public string? ReferenciaPropia { get; init; }

    public string? CodigoBarras { get; init; }

    public string? Unidad { get; init; }

    /// <summary>En %, si no es un importe.</summary>
    public decimal Descuento { get; init; }

    /// <summary>Null = la factura no lo dice.</summary>
    public decimal? Porcentaje { get; init; }

    /// <summary>Lo pagó el proveedor por cuenta de la empresa.</summary>
    public bool Suplido { get; init; }

    public string? Pedido { get; init; }

    public string? Albaran { get; init; }
}

public sealed record VencimientoLeido(DateOnly Fecha, decimal Importe, string? Iban = null);
