using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Compras.Dominio;

/// <summary>
/// Una línea de un pedido de compra tal como ha de quedar: cantidad y precio van en <paramref name="Unidad"/>, que contiene <paramref name="Factor"/>
/// unidades base. El segundo descuento se aplica a lo que queda tras el primero.
/// </summary>
/// <param name="Precio">Ya con los conceptos adicionales que entran en él.</param>
public sealed record DatosLineaPedidoCompra(Guid? ProductoId, string Descripcion, decimal Cantidad, decimal Precio, string? Unidad = null, decimal Factor = 1m,
    decimal Descuento = 0m, decimal Descuento2 = 0m, string? ReferenciaProveedor = null)
{
    /// <summary>La que ya tenía el pedido. Null = se añade.</summary>
    public Guid? LineaId { get; init; }

    /// <summary>El identificador que ha de tener si se añade, cuando ya se sabe: hay conceptos adicionales que son de ella.</summary>
    public Guid? NuevoId { get; init; }

    /// <summary>El identificador con el que queda en el pedido.</summary>
    public Guid SuId => LineaId ?? NuevoId ?? Guid.Empty;

    /// <summary>Lo que pesa y abulta cada <see cref="Unidad"/>. Null si no lleva mercancía.</summary>
    public MedidasDeLinea? Medidas { get; init; }

    /// <summary>Los conceptos adicionales que han entrado en su precio o en su coste.</summary>
    public IReadOnlyList<CargoDeLinea> Conceptos { get; init; } = [];

    /// <summary>Código del tipo de IVA. Null solo en los pedidos anteriores a que se guardara.</summary>
    public string? CodigoIva { get; init; }

    /// <summary>Almacén en el que ha de entrar. Null = el del pedido.</summary>
    public Guid? AlmacenId { get; init; }

    public string? AlmacenNombre { get; init; }

    /// <summary>Cuándo se espera. Null = el día del pedido entero.</summary>
    public DateOnly? FechaPrevista { get; init; }

    internal Error? NoValida() =>
        string.IsNullOrWhiteSpace(Descripcion) ? Error.Validacion("pedido.descripcion_vacia", "Cada línea necesita una descripción.")
        : Descripcion.Trim().Length > PedidoCompra.LongitudMaximaTexto ? Error.Validacion("pedido.descripcion_larga", $"La descripción de una línea no puede pasar de {PedidoCompra.LongitudMaximaTexto} caracteres.")
        : Cantidad <= 0m || Precio < 0m ? Error.Validacion("pedido.linea_invalida", "Cantidad > 0 y precio ≥ 0.")
        : Descuento is < 0m or > 100m || Descuento2 is < 0m or > 100m ? Error.Validacion("pedido.descuento_no_valido", $"Los descuentos de «{Descripcion}» van de 0 a 100.")
        : ReferenciaProveedor?.Trim().Length > PedidoCompra.LongitudMaximaReferencia
            ? Error.Validacion("pedido.referencia_larga", $"La referencia del proveedor en «{Descripcion}» no puede tener más de {PedidoCompra.LongitudMaximaReferencia} caracteres.")
        : Factor <= 0m || Unidad is { Length: > PedidoCompra.LongitudMaximaUnidad } ? Error.Validacion("pedido.unidad_invalida", $"La unidad de «{Descripcion}» no es válida.")
        : null;

    /// <summary>La línea para repartir en ella los conceptos adicionales. Su precio ha de estar sin ellos.</summary>
    public LineaParaCargos ParaConceptos() => new(Descripcion, Cantidad, Precio, LineaPedido.DescuentoConjunto(Descuento, Descuento2), Medidas) { Id = SuId };
}

/// <summary>Línea de un pedido de compra, con seguimiento de lo recibido y lo facturado.</summary>
public sealed class LineaPedido
{
    private LineaPedido() { Descripcion = null!; }

    internal LineaPedido(int orden, DatosLineaPedidoCompra datos)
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

    /// <summary>Cantidad pedida, en <see cref="Unidad"/> (3 cajas).</summary>
    public decimal Cantidad { get; private set; }

    /// <summary>Unidad en la que se pide y se factura (la de compra del artículo u otra de las suyas). Null = sin indicar.</summary>
    public string? Unidad { get; private set; }

    /// <summary>
    /// Unidades base del artículo que hay en una <see cref="Unidad"/>, tal como era al hacer el pedido: si después cambia
    /// el envase en la ficha, lo que se reciba de este pedido entra con el que se pidió.
    /// </summary>
    public decimal FactorUnidad { get; private set; } = 1m;

    /// <summary>Precio de una <see cref="Unidad"/>, antes de los descuentos y en la moneda del pedido. Con los conceptos adicionales que entran en él.</summary>
    public decimal PrecioUnitario { get; private set; }

    /// <summary>Los conceptos adicionales del pedido que han entrado en su precio o en su coste, por <see cref="Unidad"/>.</summary>
    public IReadOnlyList<CargoDeLinea> Conceptos { get; private set; } = [];

    /// <summary>Lo que pesa y abulta cada <see cref="Unidad"/> según la ficha del artículo al pedirlo. Null si no lleva mercancía.</summary>
    public MedidasDeLinea? Medidas { get; private set; }

    /// <summary>El precio que da el proveedor, sin los conceptos adicionales.</summary>
    public decimal PrecioSinConceptos => PrecioUnitario - CalculoCargos.EnElPrecio(Conceptos);

    /// <summary>Descuento en %.</summary>
    public decimal Descuento { get; private set; }

    /// <summary>Segundo descuento en %, sobre lo que queda tras el primero (40 + 5).</summary>
    public decimal Descuento2 { get; private set; }

    /// <summary>Código del tipo de IVA. Null en los pedidos anteriores a que se guardara: se decide al facturar.</summary>
    public string? CodigoIva { get; private set; }

    /// <summary>Almacén en el que ha de entrar, si no es el del pedido.</summary>
    public Guid? AlmacenId { get; private set; }

    public string? AlmacenNombre { get; private set; }

    /// <summary>Cuándo se espera, si no es el día del pedido entero.</summary>
    public DateOnly? FechaPrevista { get; private set; }

    /// <summary>Lo que cuesta una <see cref="Unidad"/> con los descuentos, sin redondear y en la moneda del pedido.</summary>
    public decimal PrecioNeto => PrecioUnitario * (1m - (Descuento / 100m)) * (1m - (Descuento2 / 100m));

    /// <summary>Lo que cuesta de verdad una <see cref="Unidad"/>, en la moneda del pedido: con los portes y demás conceptos que son parte de su coste. Con él entra en el almacén.</summary>
    public decimal CosteUnitario => PrecioNeto + CalculoCargos.EnElCoste(Conceptos);

    /// <summary>Lo que suma a cada <see cref="Unidad"/> uno de los conceptos adicionales que entran en su precio, ya con los descuentos, o en su coste.</summary>
    public decimal DeUnConcepto(ConceptoDePedido concepto)
    {
        ArgumentNullException.ThrowIfNull(concepto);
        return CalculoCargos.DeUnCargo(Conceptos, concepto.Orden) * (concepto.Destino == DestinoCargo.EnElPrecio ? 1m - (DescuentoConjunto(Descuento, Descuento2) / 100m) : 1m);
    }

    /// <summary>Los dos descuentos, uno sobre lo que deja el otro, como uno solo.</summary>
    internal static decimal DescuentoConjunto(decimal primero, decimal segundo) => 100m - ((100m - primero) * (100m - segundo) / 100m);

    public decimal CantidadRecibida { get; private set; }

    public decimal CantidadFacturada { get; private set; }

    /// <summary>Lo que ya no se va a recibir: el proveedor no lo sirve o ya no se quiere.</summary>
    public decimal CantidadAnulada { get; private set; }

    /// <summary>Por qué se cerró. Null si no se ha dicho o sigue abierta.</summary>
    public string? MotivoAnulada { get; private set; }

    /// <summary>Lo que se le sigue pidiendo al proveedor: todo menos lo que se ha cerrado.</summary>
    public decimal CantidadEnPie => Cantidad - CantidadAnulada;

    public decimal Importe => ImporteDe(CantidadEnPie);

    public decimal PendienteRecibir => Math.Max(0m, Cantidad - CantidadAnulada - CantidadRecibida);

    /// <summary>Lo que falta por facturar de la línea.</summary>
    public decimal PendienteFacturar => Math.Max(0m, Cantidad - CantidadAnulada - CantidadFacturada);

    /// <summary>¿Se ha recibido, facturado o cerrado algo de ella? Entonces ya no cambian el artículo, la unidad, el precio ni el IVA.</summary>
    public bool ConMovimiento => CantidadRecibida > 0m || CantidadFacturada > 0m || CantidadAnulada > 0m;

    /// <summary>Lo que valen, con los descuentos y en la moneda del pedido, <paramref name="cantidad"/> unidades de la línea.</summary>
    public decimal ImporteDe(decimal cantidad) => Redondeo.Dos(cantidad * PrecioNeto);

    /// <summary>Una cantidad de la línea, con su precio definitivo, para calcular sobre ella los conceptos adicionales que van aparte.</summary>
    internal LineaParaCargos ParaConceptos(decimal cantidad) => new(Descripcion, cantidad, PrecioUnitario, DescuentoConjunto(Descuento, Descuento2), Medidas) { Id = Id };

    internal void Cambiar(int orden, DatosLineaPedidoCompra datos)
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
        FechaPrevista = datos.FechaPrevista;
        (Medidas, Conceptos) = (datos.Medidas is { } m ? m with { } : null, [.. datos.Conceptos]);
    }

    internal Error? NoVaConLoRecibido(DatosLineaPedidoCompra l)
    {
        if (!ConMovimiento)
        {
            return null;
        }

        if (l.ProductoId != ProductoId || Precio(l.Precio) != PrecioUnitario || Redondeo.Dos(l.Descuento) != Descuento || Redondeo.Dos(l.Descuento2) != Descuento2 || Vacio(l.Unidad) != Unidad
            || (CodigoIva is not null && Vacio(l.CodigoIva) is { } iva && !string.Equals(iva, CodigoIva, StringComparison.OrdinalIgnoreCase)))
        {
            return Error.Conflicto("pedido.linea_recibida",
                $"«{Descripcion}» tiene cantidades recibidas o facturadas: no se pueden cambiar el artículo, la unidad, el precio ni el IVA. Para el resto, reduce su cantidad y añade otra línea.");
        }

        if (l.Cantidad != Cantidad && CantidadAnulada > 0m)
        {
            return Error.Conflicto("pedido.linea_cerrada", $"«{Descripcion}» tiene su pendiente cerrado: vuelve a abrirlo para modificar la cantidad.");
        }

        var minimo = Math.Max(CantidadRecibida, CantidadFacturada);
        return l.Cantidad < minimo ? Error.Validacion("pedido.menos_que_lo_recibido", $"De «{Descripcion}» ya hay {minimo.EnEspanol()} recibidas o facturadas: no se pueden pedir menos.") : null;
    }

    internal void Cerrar(string? motivo) => (CantidadAnulada, MotivoAnulada) = (CantidadAnulada + PendienteRecibir, motivo);

    /// <summary>Lo que no se iba a recibir vuelve a esperarse.</summary>
    internal void Reabrir() => (CantidadAnulada, MotivoAnulada) = (0m, null);

    internal void Recibir(decimal cantidad) => CantidadRecibida = Math.Round(CantidadRecibida + cantidad, 3, MidpointRounding.AwayFromZero);

    internal void Facturar(decimal cantidad) => CantidadFacturada = Math.Round(CantidadFacturada + cantidad, 3, MidpointRounding.AwayFromZero);

    internal void Desfacturar(decimal cantidad) => CantidadFacturada = Math.Max(0m, Math.Round(CantidadFacturada - cantidad, 3, MidpointRounding.AwayFromZero));

    private static decimal Precio(decimal precio) => Math.Round(precio, PedidoCompra.DecimalesPrecio, MidpointRounding.AwayFromZero);

    private static string? Vacio(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();
}
