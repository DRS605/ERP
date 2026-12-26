using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Compras.Dominio;

/// <summary>Un lote (o un número de serie) de lo recibido.</summary>
/// <param name="Cantidad">En la unidad en que se lleva el stock del artículo.</param>
/// <param name="LoteProveedor">El código que le da el proveedor, si aquí se usa otro.</param>
public sealed record LoteAlbaran(string Codigo, decimal Cantidad, DateOnly? Caducidad = null, DateOnly? FechaFabricacion = null, string? LoteProveedor = null);

/// <summary>El plástico de toda la cantidad recibida de una línea, según la ficha del artículo ese día: es lo que se declara si viene de otro país de la UE.</summary>
/// <param name="Kg">Kilos de plástico; de ellos, <paramref name="KgNoReciclado"/> no son reciclados.</param>
public sealed record PlasticoRecibido(string Articulo, ClavePlastico Clave, decimal Kg, decimal KgNoReciclado, RegimenPlastico Regimen);

/// <summary>De qué línea de qué pedido es lo recibido.</summary>
public sealed record OrigenDeLinea(Guid PedidoId, Guid LineaPedidoId);

/// <summary>Una línea de un albarán de compra tal como ha de quedar.</summary>
/// <param name="Linea">Cantidad y precio, en su unidad. Sus conceptos son los del albarán y los que ya traía en el precio desde el pedido.</param>
/// <param name="Origen">Null = se recibe sin pedido.</param>
public sealed record DatosLineaAlbaran(DatosLineaCompra Linea, OrigenDeLinea? Origen = null)
{
    /// <summary>Con qué lotes o números de serie entra. Vacío si no va por lote.</summary>
    public IReadOnlyList<LoteAlbaran> Lotes { get; init; } = [];

    /// <summary>El que lleva, si es un envase de los que pagan impuesto.</summary>
    public PlasticoRecibido? Plastico { get; init; }

    /// <summary>Aún no se sabe el precio: el proveedor lo dirá con su factura.</summary>
    public bool SinValorar { get; init; }

    /// <summary>En una reposición, lo que costó cada unidad de la mercancía a la que sustituye, en euros. Null = no es una reposición, o el que tenía.</summary>
    public decimal? CosteRepuesto { get; init; }

    /// <summary>De qué país es la mercancía (ISO 3166). Null = el que diga la ficha del artículo.</summary>
    public string? PaisOrigen { get; init; }

    internal Error? NoValida() => Linea.NoValida("albaran")
        ?? (PaisOrigen is null || NombresDePais.Existe(PaisOrigen) ? null : Error.Validacion("albaran.pais", $"«{Linea.Descripcion?.Trim()}»: «{PaisOrigen}» no es un código de país."));
}

/// <summary>Línea de un albarán de compra: lo que ha entrado, con el precio al que se compra. Si es de un pedido, dice de qué línea.</summary>
public sealed class LineaAlbaran : LineaDeCompra
{
    private LineaAlbaran()
    {
    }

    internal LineaAlbaran(int orden, DatosLineaAlbaran datos)
        : base(orden, datos.Linea) => Completar(datos);

    /// <summary>Null = se recibió sin pedido.</summary>
    public Guid? PedidoId { get; private set; }

    public Guid? LineaPedidoId { get; private set; }

    /// <summary>Con qué lotes o números de serie entró. Vacío si no va por lote.</summary>
    public IReadOnlyList<LoteAlbaran> Lotes { get; private set; } = [];

    /// <summary>El plástico de lo recibido, para el impuesto sobre los envases. Null si no lleva.</summary>
    public PlasticoRecibido? Plastico { get; private set; }

    /// <summary>Aún no se sabe el precio.</summary>
    public bool SinValorar { get; private set; }

    public decimal CantidadFacturada { get; private set; }

    /// <summary>Lo devuelto al proveedor que no ha de facturar o, si ya lo ha facturado, ha de abonar. Lo que repone no cuenta.</summary>
    public decimal CantidadDevuelta { get; private set; }

    /// <summary>De lo devuelto, lo que no estaba facturado: ya no se espera en ninguna factura.</summary>
    public decimal CantidadDescontada => Math.Min(CantidadDevuelta, SinFacturar);

    /// <summary>En una reposición, lo que costó cada unidad de la mercancía a la que sustituye, en euros.</summary>
    public decimal? CosteRepuesto { get; private set; }

    /// <summary>De qué país es la mercancía (ISO 3166). Null = el que diga la ficha del artículo.</summary>
    public string? PaisOrigen { get; private set; }

    /// <summary>Lo que aún puede traer una factura: el proveedor puede facturar lo devuelto y abonarlo después.</summary>
    public decimal SinFacturar => Math.Max(0m, Cantidad - CantidadFacturada);

    /// <summary>Lo que se espera que facture.</summary>
    public decimal PendienteFacturar => Math.Max(0m, Cantidad - CantidadFacturada - CantidadDevuelta);

    public decimal Importe => ImporteDe(Cantidad);

    internal void Cambiar(int orden, DatosLineaAlbaran datos)
    {
        Cambiar(orden, datos.Linea);
        Completar(datos);
    }

    /// <summary>Lo que no puede cambiar de una línea que ya está en una factura.</summary>
    internal bool CambiaLoFacturado(DatosLineaAlbaran l) =>
        CambiaLaMercancia(l) || Precio(l.Linea.Precio) != PrecioUnitario || Redondeo.Dos(l.Linea.Descuento) != Descuento || Redondeo.Dos(l.Linea.Descuento2) != Descuento2
        || !string.Equals(Vacio(l.Linea.CodigoIva), CodigoIva, StringComparison.OrdinalIgnoreCase);

    /// <summary>¿Cambia lo que ha entrado en el almacén?</summary>
    internal bool CambiaLaMercancia(DatosLineaAlbaran l) => l.Linea.ProductoId != ProductoId || l.Linea.Cantidad != Cantidad || Vacio(l.Linea.Unidad) != Unidad || l.Origen?.LineaPedidoId != LineaPedidoId;

    internal void Facturar(decimal cantidad) => CantidadFacturada = Medida(CantidadFacturada + cantidad);

    internal void Desfacturar(decimal cantidad) => CantidadFacturada = Math.Max(0m, Medida(CantidadFacturada - cantidad));

    internal void AnotarDevuelta(decimal cantidad) => CantidadDevuelta = Math.Clamp(Medida(cantidad), 0m, Cantidad);

    private void Completar(DatosLineaAlbaran datos)
    {
        (PedidoId, LineaPedidoId) = (datos.Origen?.PedidoId, datos.Origen?.LineaPedidoId);
        (Lotes, Plastico, SinValorar) = ([.. datos.Lotes], datos.Plastico, datos.SinValorar);
        CosteRepuesto = datos.CosteRepuesto is { } coste ? Precio(coste) : CosteRepuesto;
        PaisOrigen = datos.PaisOrigen;
    }
}

/// <summary>Lo que se factura de una línea de un albarán.</summary>
public sealed record LineaDeAlbaranAFacturar(LineaAlbaran Linea, decimal Cantidad)
{
    public decimal Importe => Linea.ImporteDe(Cantidad);
}

/// <summary>Lo que una factura de compra (registrada como gasto) facturó de una línea del albarán o de uno de sus conceptos adicionales. Si el gasto se anula, se deshace exactamente esto.</summary>
public sealed class FacturacionAlbaranCompra
{
    private FacturacionAlbaranCompra()
    {
    }

    internal FacturacionAlbaranCompra(int orden, Guid gastoId, Guid? lineaId, Guid? conceptoId, decimal cantidad, decimal? importe, bool anticipada)
    {
        Id = Guid.NewGuid();
        (Orden, GastoId, LineaId, ConceptoId, Cantidad, Importe, Anticipada) = (orden, gastoId, lineaId, conceptoId, cantidad, importe, anticipada);
    }

    public Guid Id { get; private set; }

    /// <summary>Número de orden de la factura dentro del albarán (1 = la primera); igual en todas sus líneas.</summary>
    public int Orden { get; private set; }

    /// <summary>Gasto (factura de compra) que lo facturó.</summary>
    public Guid GastoId { get; private set; }

    /// <summary>Null si es de un concepto adicional.</summary>
    public Guid? LineaId { get; private set; }

    /// <summary>Null si es de una línea.</summary>
    public Guid? ConceptoId { get; private set; }

    /// <summary>De un concepto, los kilos, unidades, bultos o palés por los que se cobró; uno si es un importe o un tanto por ciento.</summary>
    public decimal Cantidad { get; private set; }

    /// <summary>De un concepto, lo que se facturó por él en la moneda del albarán.</summary>
    public decimal? Importe { get; private set; }

    /// <summary>La factura del pedido llegó antes que la mercancía: ya la llevaba al recibirla.</summary>
    public bool Anticipada { get; private set; }
}
