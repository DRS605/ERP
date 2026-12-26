using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Gastos.Dominio;

/// <summary>Qué operación es la compra a efectos del IVA o del IGIC: dice en qué casillas y con qué clave se declara.</summary>
public enum OperacionCompra
{
    /// <summary>Compra corriente: el proveedor cobra la cuota.</summary>
    Interior = 0,

    /// <summary>Adquisición intracomunitaria: la empresa autoliquida la cuota.</summary>
    Intracomunitaria = 1,

    /// <summary>Inversión del sujeto pasivo: la empresa autoliquida la cuota.</summary>
    InversionSujetoPasivo = 2,

    /// <summary>Importación: la cuota se liquida en el despacho de aduana.</summary>
    Importacion = 3,

    /// <summary>Compra a un agricultor del REAGP: se paga la compensación a tanto alzado.</summary>
    Agricultura = 4,

    Exenta = 5,

    NoSujeta = 6,
}

/// <summary>El impuesto de una línea, ya resuelto.</summary>
/// <param name="Porcentaje">El que cobra el proveedor o, si la cuota la autoliquida la empresa, el que se autoliquida.</param>
public sealed record ImpuestoDeLinea(string CodigoIva, decimal Porcentaje, decimal Recargo = 0m, OperacionCompra Operacion = OperacionCompra.Interior)
{
    /// <summary>La cuota la liquida la empresa y no la cobra el proveedor.</summary>
    public bool Autoliquidado => EsAutoliquidada(Operacion);

    public static bool EsAutoliquidada(OperacionCompra operacion) => operacion is OperacionCompra.Intracomunitaria or OperacionCompra.InversionSujetoPasivo;
}

/// <summary>De qué línea o concepto adicional de un albarán o de un pedido de compra viene una línea.</summary>
/// <param name="Documento">El número del albarán o del pedido.</param>
public sealed record OrigenLineaGasto(Guid? AlbaranId, Guid? LineaAlbaranId, Guid? PedidoId, Guid? LineaPedidoId, Guid? ConceptoId, string? Documento);

/// <summary>Los datos de una línea de una factura de compra. Los importes, en la moneda de la factura y sin IVA.</summary>
public sealed record DatosLineaGasto(string? Descripcion, decimal Cantidad, decimal PrecioUnitario, ImpuestoDeLinea Impuesto)
{
    /// <summary>La línea que ya estaba en la factura. Null = nueva.</summary>
    public Guid? Id { get; init; }

    public Guid? ProductoId { get; init; }

    public string? Unidad { get; init; }

    public string? ReferenciaProveedor { get; init; }

    public decimal Descuento { get; init; }

    public decimal Descuento2 { get; init; }

    /// <summary>Lo que suma la línea, si no es la cantidad por el precio con sus descuentos.</summary>
    public decimal? Importe { get; init; }

    /// <summary>La parte de la cuota que se puede deducir: el 50 % de un turismo, por ejemplo.</summary>
    public decimal PorcentajeDeducible { get; init; } = 100m;

    /// <summary>La cuenta de gasto o de inmovilizado. Null = la que digan el artículo, su familia, el proveedor o las reglas.</summary>
    public string? Cuenta { get; init; }

    /// <summary>Null = el de la factura o el del artículo.</summary>
    public Guid? CentroCosteId { get; init; }

    /// <summary>En una operación con otro país de la Unión, es un servicio y no mercancía: el modelo 349 lo declara con otra clave.</summary>
    public bool Servicio { get; init; }

    /// <summary>Pagado por el proveedor en nombre de la empresa (tasas, aranceles): suma al total, pero no a la base imponible.</summary>
    public bool Suplido { get; init; }

    public OrigenLineaGasto? Origen { get; init; }

    /// <summary>En euros: la parte de su base que ya se contabilizó con el albarán (4009).</summary>
    public decimal BaseReconocida { get; init; }

    /// <summary>Los conceptos adicionales de ventas y compras que se le pagan con ella a su acreedor.</summary>
    public IReadOnlyList<ConceptoLiquidado> Liquida { get; init; } = [];

    /// <summary>Los albaranes de compra a cuyo coste se carga. Null = a ninguno.</summary>
    public ImputacionCoste? Imputa { get; init; }

    /// <summary>En una rectificativa, qué factura (y qué línea suya) corrige.</summary>
    public LineaRectificada? Rectifica { get; init; }
}

/// <summary>Una línea de una factura de compra.</summary>
public sealed class LineaGasto : EntidadBase<Guid>
{
    public const int LongitudMaximaDescripcion = 300;
    public const int LongitudMaximaUnidad = 20;
    public const int LongitudMaximaReferencia = 60;
    public const int LongitudMaximaCuenta = 20;
    public const int LongitudMaximaDocumento = 40;

    private LineaGasto(Guid id)
        : base(id)
    {
        Descripcion = null!;
        CodigoIva = null!;
    }

    internal LineaGasto(int orden, DatosLineaGasto d)
        : this(d.Id ?? Guid.NewGuid()) => Cambiar(orden, d);

    public int Orden { get; private set; }

    public Guid? ProductoId { get; private set; }

    public string Descripcion { get; private set; }

    public string? ReferenciaProveedor { get; private set; }

    public decimal Cantidad { get; private set; }

    public string? Unidad { get; private set; }

    public decimal PrecioUnitario { get; private set; }

    public decimal Descuento { get; private set; }

    public decimal Descuento2 { get; private set; }

    /// <summary>Lo que suma, sin IVA y en la moneda de la factura.</summary>
    public decimal Importe { get; private set; }

    /// <summary>Lo mismo en euros.</summary>
    public decimal Base { get; private set; }

    public string CodigoIva { get; private set; }

    public decimal PorcentajeIva { get; private set; }

    public decimal PorcentajeRecargo { get; private set; }

    public OperacionCompra Operacion { get; private set; }

    public decimal PorcentajeDeducible { get; private set; }

    /// <summary>En euros: la cuota y el recargo que no se deducen y son más gasto.</summary>
    public decimal NoDeducible { get; private set; }

    public string? Cuenta { get; private set; }

    public Guid? CentroCosteId { get; private set; }

    /// <summary>En una operación con otro país de la Unión, es un servicio y no mercancía.</summary>
    public bool Servicio { get; private set; }

    public bool Suplido { get; private set; }

    public Guid? AlbaranId { get; private set; }

    public Guid? LineaAlbaranId { get; private set; }

    public Guid? PedidoId { get; private set; }

    public Guid? LineaPedidoId { get; private set; }

    public Guid? ConceptoId { get; private set; }

    /// <summary>El número del albarán o del pedido del que viene.</summary>
    public string? OrigenDocumento { get; private set; }

    public decimal BaseReconocida { get; private set; }

    /// <summary>Los conceptos adicionales de ventas y compras que se le pagan con ella a su acreedor.</summary>
    public IReadOnlyList<ConceptoLiquidado> Liquida { get; private set; } = [];

    /// <summary>Los albaranes de compra a cuyo coste se carga. Null = a ninguno.</summary>
    public ImputacionCoste? Imputa { get; private set; }

    /// <summary>En una rectificativa, la factura que corrige.</summary>
    public Guid? RectificaFacturaId { get; private set; }

    /// <summary>La línea de esa factura. Null = no es de ninguna en concreto.</summary>
    public Guid? RectificaLineaId { get; private set; }

    public LineaRectificada? Rectifica => RectificaFacturaId is { } factura ? new(factura, RectificaLineaId) : null;

    /// <summary>Lo que cuesta de verdad, en euros: su base y los impuestos que no se deducen.</summary>
    public decimal Coste => Base + NoDeducible;

    public OrigenLineaGasto? Origen => AlbaranId is null && PedidoId is null ? null : new(AlbaranId, LineaAlbaranId, PedidoId, LineaPedidoId, ConceptoId, OrigenDocumento);

    internal static Error? NoValida(DatosLineaGasto d) =>
        string.IsNullOrWhiteSpace(d.Descripcion) ? Error.Validacion("gasto.linea_sin_descripcion", "Cada línea necesita una descripción.")
        : d.Descripcion.Trim().Length > LongitudMaximaDescripcion ? Error.Validacion("gasto.linea_larga", $"La descripción de una línea admite hasta {LongitudMaximaDescripcion} caracteres.")
        : d.Descuento is < 0m or > 100m || d.Descuento2 is < 0m or > 100m ? Error.Validacion("gasto.descuento_invalido", $"«{d.Descripcion.Trim()}»: el descuento ha de estar entre 0 y 100.")
        : d.PorcentajeDeducible is < 0m or > 100m ? Error.Validacion("gasto.deducible_invalido", $"«{d.Descripcion.Trim()}»: el IVA deducible ha de estar entre 0 y 100 %.")
        : d.Suplido && d.ProductoId is not null ? Error.Validacion("gasto.suplido_con_articulo", $"«{d.Descripcion.Trim()}»: un artículo no puede ser un suplido.")
        : d.Unidad?.Trim().Length > LongitudMaximaUnidad || d.ReferenciaProveedor?.Trim().Length > LongitudMaximaReferencia || d.Cuenta?.Trim().Length > LongitudMaximaCuenta
            ? Error.Validacion("gasto.linea_larga", $"«{d.Descripcion.Trim()}»: la unidad, la referencia o la cuenta son demasiado largas.")
        : null;

    internal void Cambiar(int orden, DatosLineaGasto d)
    {
        Orden = orden;
        ProductoId = d.ProductoId is { } p && p != Guid.Empty ? p : null;
        Descripcion = d.Descripcion!.Trim();
        ReferenciaProveedor = Limpio(d.ReferenciaProveedor);
        Cantidad = d.Cantidad;
        Unidad = Limpio(d.Unidad);
        PrecioUnitario = Redondeo.PrecioLinea(d.PrecioUnitario);
        (Descuento, Descuento2) = (d.Descuento, d.Descuento2);
        Importe = Redondeo.Dos(d.Importe ?? ImporteDe(d.Cantidad, PrecioUnitario, d.Descuento, d.Descuento2));
        CodigoIva = d.Suplido ? AlxorCore.Nucleo.Comun.Impuesto.CodigoNoSujeto : d.Impuesto.CodigoIva;
        (PorcentajeIva, PorcentajeRecargo) = d.Suplido ? (0m, 0m) : (d.Impuesto.Porcentaje, d.Impuesto.Recargo);
        Operacion = d.Suplido ? OperacionCompra.NoSujeta : d.Impuesto.Operacion;
        PorcentajeDeducible = d.PorcentajeDeducible;
        Cuenta = Limpio(d.Cuenta);
        CentroCosteId = d.CentroCosteId is { } c && c != Guid.Empty ? c : null;
        (Suplido, Servicio) = (d.Suplido, d.Servicio && !d.Suplido);
        (AlbaranId, LineaAlbaranId, PedidoId, LineaPedidoId, ConceptoId) = (d.Origen?.AlbaranId, d.Origen?.LineaAlbaranId, d.Origen?.PedidoId, d.Origen?.LineaPedidoId, d.Origen?.ConceptoId);
        OrigenDocumento = Limpio(d.Origen?.Documento) is { } documento ? documento[..Math.Min(documento.Length, LongitudMaximaDocumento)] : null;
        BaseReconocida = d.BaseReconocida;
        (Liquida, Imputa) = ([.. d.Liquida], d.Imputa);
        (RectificaFacturaId, RectificaLineaId) = (d.Rectifica?.FacturaId, d.Rectifica?.LineaId);
    }

    /// <summary>Lo que suma una cantidad a ese precio con sus descuentos, igual que en el pedido y en el albarán.</summary>
    public static decimal ImporteDe(decimal cantidad, decimal precio, decimal descuento, decimal descuento2) =>
        Redondeo.Dos(cantidad * precio * (1m - (descuento / 100m)) * (1m - (descuento2 / 100m)));

    internal void EnEuros(decimal suBase, decimal noDeducible) => (Base, NoDeducible) = (suBase, noDeducible);

    private static string? Limpio(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();
}
