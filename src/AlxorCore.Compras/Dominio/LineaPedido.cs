using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Compras.Dominio;

/// <summary>De qué línea de una petición de oferta sale una línea de un pedido, y con la oferta de qué proveedor.</summary>
public sealed record LineaDeOferta(Guid LineaPeticionId, Guid OfertaId);

/// <summary>Línea de un pedido de compra, con seguimiento de lo recibido y lo facturado.</summary>
public sealed class LineaPedido : LineaDeCompra
{
    private LineaPedido()
    {
    }

    internal LineaPedido(int orden, DatosLineaCompra datos)
        : base(orden, datos) => (FechaPrevista, LineaSolicitudId, LineaPeticionId, OfertaId) = (datos.FechaPrevista, datos.LineaSolicitudId, datos.Adjudicada?.LineaPeticionId, datos.Adjudicada?.OfertaId);

    /// <summary>Cuándo se espera, si no es el día del pedido entero.</summary>
    public DateOnly? FechaPrevista { get; private set; }

    /// <summary>La línea de la solicitud de compra que se pide con ella.</summary>
    public Guid? LineaSolicitudId { get; private set; }

    /// <summary>La línea de la petición de oferta de la que sale.</summary>
    public Guid? LineaPeticionId { get; private set; }

    /// <summary>La oferta que se aceptó con ella.</summary>
    public Guid? OfertaId { get; private set; }

    /// <summary>Lo que ha entrado de ella. Puede ser más de lo pedido, si se ha admitido el exceso.</summary>
    public decimal CantidadRecibida { get; private set; }

    public decimal CantidadFacturada { get; private set; }

    /// <summary>Lo recibido en albaranes que se han cerrado sin factura: el proveedor no lo va a cobrar.</summary>
    public decimal CantidadSinFactura { get; private set; }

    /// <summary>Lo que ya no se va a recibir: el proveedor no lo sirve o ya no se quiere.</summary>
    public decimal CantidadAnulada { get; private set; }

    /// <summary>Por qué se cerró. Null si no se ha dicho o sigue abierta.</summary>
    public string? MotivoAnulada { get; private set; }

    /// <summary>Lo que se le sigue pidiendo al proveedor: todo menos lo que se ha cerrado.</summary>
    public decimal CantidadEnPie => Cantidad - CantidadAnulada;

    public decimal Importe => ImporteDe(CantidadEnPie);

    public decimal PendienteRecibir => Math.Max(0m, CantidadEnPie - CantidadRecibida);

    /// <summary>Lo que falta por facturar de la línea: de lo pedido o, si ha llegado más, de lo recibido.</summary>
    public decimal PendienteFacturar => Math.Max(0m, Math.Max(CantidadEnPie, CantidadRecibida) - CantidadFacturada - CantidadSinFactura);

    /// <summary>Lo que ha entrado y aún no está en ninguna factura.</summary>
    public decimal RecibidoSinFacturar => Math.Max(0m, CantidadRecibida - CantidadFacturada - CantidadSinFactura);

    /// <summary>¿Se ha recibido, facturado o cerrado algo de ella? Entonces ya no cambian el artículo, la unidad, el precio ni el IVA.</summary>
    public bool ConMovimiento => CantidadRecibida > 0m || CantidadFacturada > 0m || CantidadAnulada > 0m;

    internal new void Cambiar(int orden, DatosLineaCompra datos)
    {
        base.Cambiar(orden, datos);
        FechaPrevista = datos.FechaPrevista;
        LineaSolicitudId = datos.LineaSolicitudId ?? LineaSolicitudId;
    }

    internal Error? NoVaConLoRecibido(DatosLineaCompra l)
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

        if (l.Cantidad == Cantidad)
        {
            return null;
        }

        if (CantidadAnulada > 0m)
        {
            return Error.Conflicto("pedido.linea_cerrada", $"«{Descripcion}» tiene su pendiente cerrado: vuelve a abrirlo para modificar la cantidad.");
        }

        var minimo = Math.Max(CantidadRecibida, CantidadFacturada);
        return l.Cantidad < minimo ? Error.Validacion("pedido.menos_que_lo_recibido", $"De «{Descripcion}» ya hay {minimo.EnEspanol()} recibidas o facturadas: no se pueden pedir menos.") : null;
    }

    internal void Cerrar(string? motivo) => (CantidadAnulada, MotivoAnulada) = (CantidadAnulada + PendienteRecibir, motivo);

    /// <summary>Lo que no se iba a recibir vuelve a esperarse.</summary>
    internal void Reabrir() => (CantidadAnulada, MotivoAnulada) = (0m, null);

    internal void Recibir(decimal cantidad) => CantidadRecibida = Medida(CantidadRecibida + cantidad);

    /// <summary>Lo que se había recibido vuelve a esperarse. Si su pendiente se cerró, sigue cerrado lo que se cerró.</summary>
    internal void Desrecibir(decimal cantidad) => CantidadRecibida = Math.Max(0m, Medida(CantidadRecibida - cantidad));

    internal void Facturar(decimal cantidad) => CantidadFacturada = Medida(CantidadFacturada + cantidad);

    internal void Desfacturar(decimal cantidad) => CantidadFacturada = Math.Max(0m, Medida(CantidadFacturada - cantidad));

    /// <param name="cantidad">Negativa si se vuelve a abrir el albarán.</param>
    internal void AnotarSinFactura(decimal cantidad) => CantidadSinFactura = Math.Max(0m, Medida(CantidadSinFactura + cantidad));
}
