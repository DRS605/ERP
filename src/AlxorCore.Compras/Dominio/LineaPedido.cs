using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Compras.Dominio;

/// <summary>
/// Una línea de un pedido de compra tal como ha de quedar: cantidad y precio van en <paramref name="Unidad"/>, que contiene <paramref name="Factor"/>
/// unidades base. El segundo descuento se aplica a lo que queda tras el primero.
/// </summary>
public sealed record DatosLineaPedidoCompra(Guid? ProductoId, string Descripcion, decimal Cantidad, decimal Precio, string? Unidad = null, decimal Factor = 1m,
    decimal Descuento = 0m, decimal Descuento2 = 0m, string? ReferenciaProveedor = null)
{
    /// <summary>La que ya tenía el pedido. Null = se añade.</summary>
    public Guid? LineaId { get; init; }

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
}

/// <summary>Línea de un pedido de compra, con seguimiento de lo recibido y lo facturado.</summary>
public sealed class LineaPedido
{
    private LineaPedido() { Descripcion = null!; }

    internal LineaPedido(int orden, DatosLineaPedidoCompra datos)
    {
        Id = Guid.NewGuid();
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

    /// <summary>Precio de una <see cref="Unidad"/>, antes de los descuentos y en la moneda del pedido.</summary>
    public decimal PrecioUnitario { get; private set; }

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
