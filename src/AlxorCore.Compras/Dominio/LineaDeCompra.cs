using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Compras.Dominio;

/// <summary>
/// Una línea de un pedido o de un albarán de compra tal como ha de quedar: cantidad y precio van en <paramref name="Unidad"/>, que contiene <paramref name="Factor"/>
/// unidades base. El segundo descuento se aplica a lo que queda tras el primero.
/// </summary>
/// <param name="Precio">Ya con los conceptos adicionales que entran en él.</param>
public sealed record DatosLineaCompra(Guid? ProductoId, string Descripcion, decimal Cantidad, decimal Precio, string? Unidad = null, decimal Factor = 1m,
    decimal Descuento = 0m, decimal Descuento2 = 0m, string? ReferenciaProveedor = null)
{
    /// <summary>La que ya tenía el documento. Null = se añade.</summary>
    public Guid? LineaId { get; init; }

    /// <summary>El identificador que ha de tener si se añade, cuando ya se sabe: hay conceptos adicionales que son de ella.</summary>
    public Guid? NuevoId { get; init; }

    /// <summary>El identificador con el que queda en el documento.</summary>
    public Guid SuId => LineaId ?? NuevoId ?? Guid.Empty;

    /// <summary>Lo que pesa y abulta cada <see cref="Unidad"/>. Null si no lleva mercancía.</summary>
    public MedidasDeLinea? Medidas { get; init; }

    /// <summary>Los conceptos adicionales que han entrado en su precio o en su coste.</summary>
    public IReadOnlyList<CargoDeLinea> Conceptos { get; init; } = [];

    /// <summary>Código del tipo de IVA. Null solo en los pedidos anteriores a que se guardara.</summary>
    public string? CodigoIva { get; init; }

    /// <summary>Almacén en el que entra. Null = el del documento.</summary>
    public Guid? AlmacenId { get; init; }

    public string? AlmacenNombre { get; init; }

    /// <summary>Cuándo se espera. Null = el día del pedido entero.</summary>
    public DateOnly? FechaPrevista { get; init; }

    /// <summary>La línea de la solicitud de compra que se pide con ella. Null = la que tuviera.</summary>
    public Guid? LineaSolicitudId { get; init; }

    /// <summary>La oferta de un proveedor que se acepta con ella. Null = la que tuviera.</summary>
    public LineaDeOferta? Adjudicada { get; init; }

    /// <param name="documento">El principio de los códigos de error: «pedido» o «albaran».</param>
    internal Error? NoValida(string documento = "pedido") =>
        string.IsNullOrWhiteSpace(Descripcion) ? Error.Validacion($"{documento}.descripcion_vacia", "Cada línea necesita una descripción.")
        : Descripcion.Trim().Length > PedidoCompra.LongitudMaximaTexto ? Error.Validacion($"{documento}.descripcion_larga", $"La descripción de una línea no puede pasar de {PedidoCompra.LongitudMaximaTexto} caracteres.")
        : Cantidad <= 0m || Precio < 0m ? Error.Validacion($"{documento}.linea_invalida", "Cantidad > 0 y precio ≥ 0.")
        : Descuento is < 0m or > 100m || Descuento2 is < 0m or > 100m ? Error.Validacion($"{documento}.descuento_no_valido", $"Los descuentos de «{Descripcion}» van de 0 a 100.")
        : ReferenciaProveedor?.Trim().Length > PedidoCompra.LongitudMaximaReferencia
            ? Error.Validacion($"{documento}.referencia_larga", $"La referencia del proveedor en «{Descripcion}» no puede tener más de {PedidoCompra.LongitudMaximaReferencia} caracteres.")
        : Factor <= 0m || Unidad is { Length: > PedidoCompra.LongitudMaximaUnidad } ? Error.Validacion($"{documento}.unidad_invalida", $"La unidad de «{Descripcion}» no es válida.")
        : null;

    /// <summary>La línea para repartir en ella los conceptos adicionales. Su precio ha de estar sin ellos.</summary>
    public LineaParaCargos ParaConceptos() => new(Descripcion, Cantidad, Precio, LineaDeCompra.DescuentoConjunto(Descuento, Descuento2), Medidas) { Id = SuId };
}

/// <summary>Una línea de un pedido o de un albarán de compra: qué artículo, cuánto y a qué precio.</summary>
public abstract class LineaDeCompra
{
    private protected LineaDeCompra() => Descripcion = null!;

    private protected LineaDeCompra(int orden, DatosLineaCompra datos)
    {
        ArgumentNullException.ThrowIfNull(datos);
        Id = datos.NuevoId ?? Guid.NewGuid();
        Descripcion = null!;
        Cambiar(orden, datos);
    }

    public Guid Id { get; private set; }

    /// <summary>Puesto de la línea en el documento (1, 2, 3…): el orden en que se escribió.</summary>
    public int Orden { get; private set; }

    /// <summary>Artículo del catálogo (opcional; permite la entrada automática en inventario).</summary>
    public Guid? ProductoId { get; private set; }

    /// <summary>Código con el que el proveedor conoce el artículo.</summary>
    public string? ReferenciaProveedor { get; private set; }

    public string Descripcion { get; private set; }

    /// <summary>Cantidad de la línea, en <see cref="Unidad"/> (3 cajas).</summary>
    public decimal Cantidad { get; private set; }

    /// <summary>Unidad en la que se compra y se factura (la de compra del artículo u otra de las suyas). Null = sin indicar.</summary>
    public string? Unidad { get; private set; }

    /// <summary>
    /// Unidades base del artículo que hay en una <see cref="Unidad"/>, tal como era al hacer el pedido: si después cambia
    /// el envase en la ficha, lo que se reciba de ese pedido entra con el que se pidió.
    /// </summary>
    public decimal FactorUnidad { get; private set; } = 1m;

    /// <summary>Precio de una <see cref="Unidad"/>, antes de los descuentos y en la moneda del documento. Con los conceptos adicionales que entran en él.</summary>
    public decimal PrecioUnitario { get; private set; }

    /// <summary>Los conceptos adicionales que han entrado en su precio o en su coste, por <see cref="Unidad"/>.</summary>
    public IReadOnlyList<CargoDeLinea> Conceptos { get; private set; } = [];

    /// <summary>Lo que pesa y abulta cada <see cref="Unidad"/> según la ficha del artículo al pedirlo o recibirlo. Null si no lleva mercancía.</summary>
    public MedidasDeLinea? Medidas { get; private set; }

    /// <summary>El precio sin los conceptos adicionales de este documento.</summary>
    public decimal PrecioSinConceptos => PrecioUnitario - CalculoCargos.EnElPrecio(Conceptos, propios: true);

    /// <summary>Descuento en %.</summary>
    public decimal Descuento { get; private set; }

    /// <summary>Segundo descuento en %, sobre lo que queda tras el primero (40 + 5).</summary>
    public decimal Descuento2 { get; private set; }

    /// <summary>Código del tipo de IVA. Null en los pedidos anteriores a que se guardara: se decide al facturar.</summary>
    public string? CodigoIva { get; private set; }

    /// <summary>Almacén en el que entra, si no es el del documento.</summary>
    public Guid? AlmacenId { get; private set; }

    public string? AlmacenNombre { get; private set; }

    /// <summary>Lo que cuesta una <see cref="Unidad"/> con los descuentos, sin redondear y en la moneda del documento.</summary>
    public decimal PrecioNeto => PrecioUnitario * (1m - (Descuento / 100m)) * (1m - (Descuento2 / 100m));

    /// <summary>Lo que cuesta de verdad una <see cref="Unidad"/>, en la moneda del documento: con los portes y demás conceptos que son parte de su coste. Con él entra en el almacén.</summary>
    public decimal CosteUnitario => PrecioNeto + CalculoCargos.EnElCoste(Conceptos);

    /// <summary>Lo que suma a cada <see cref="Unidad"/> uno de los conceptos adicionales que entran en su precio, ya con los descuentos, o en su coste.</summary>
    public decimal DeUnConcepto(ConceptoDeCompra concepto)
    {
        ArgumentNullException.ThrowIfNull(concepto);
        return CalculoCargos.DeUnCargo(Conceptos, concepto.Orden) * (concepto.Destino == DestinoCargo.EnElPrecio ? 1m - (DescuentoConjunto(Descuento, Descuento2) / 100m) : 1m);
    }

    /// <summary>Lo que valen, con los descuentos y en la moneda del documento, <paramref name="cantidad"/> unidades de la línea.</summary>
    public decimal ImporteDe(decimal cantidad) => Redondeo.Dos(cantidad * PrecioNeto);

    /// <summary>Los dos descuentos, uno sobre lo que deja el otro, como uno solo.</summary>
    internal static decimal DescuentoConjunto(decimal primero, decimal segundo) => 100m - ((100m - primero) * (100m - segundo) / 100m);

    /// <summary>Una cantidad de la línea, con su precio definitivo, para calcular sobre ella los conceptos adicionales que van aparte.</summary>
    internal LineaParaCargos ParaConceptos(decimal cantidad) => new(Descripcion, cantidad, PrecioUnitario, DescuentoConjunto(Descuento, Descuento2), Medidas) { Id = Id };

    private protected void Cambiar(int orden, DatosLineaCompra datos)
    {
        Orden = orden;
        ProductoId = datos.ProductoId;
        ReferenciaProveedor = Vacio(datos.ReferenciaProveedor);
        Descripcion = datos.Descripcion.Trim();
        Cantidad = datos.Cantidad;
        Unidad = Vacio(datos.Unidad);
        FactorUnidad = datos.Factor;
        PrecioUnitario = Precio(datos.Precio);
        Descuento = Redondeo.Dos(datos.Descuento);
        Descuento2 = Redondeo.Dos(datos.Descuento2);
        CodigoIva = Vacio(datos.CodigoIva)?.ToUpperInvariant();
        (AlmacenId, AlmacenNombre) = datos.AlmacenId is { } a && a != Guid.Empty ? ((Guid?)a, Vacio(datos.AlmacenNombre)) : (null, null);
        (Medidas, Conceptos) = (datos.Medidas is { } m ? m with { } : null, [.. datos.Conceptos]);
    }

    private protected static decimal Precio(decimal precio) => Math.Round(precio, PedidoCompra.DecimalesPrecio, MidpointRounding.AwayFromZero);

    private protected static string? Vacio(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

    private protected static decimal Medida(decimal cantidad) => Math.Round(cantidad, 3, MidpointRounding.AwayFromZero);
}
