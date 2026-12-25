using AlxorCore.Compras.Dominio;
using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Gastos.Dominio;
using AlxorCore.Nucleo.Comun;

namespace AlxorCore.Compras.Aplicacion;

/// <summary>Pasa a líneas de la factura del proveedor lo que se factura de un pedido y de sus albaranes, cada una con el documento del que viene.</summary>
internal static class LineasDeFactura
{
    /// <summary>Las de lo que se factura de una línea del pedido: una por albarán, al precio que tiene en él, y otra con lo que no se ha recibido.</summary>
    public static IReadOnlyList<LineaFacturaCompraComando> De(PedidoCompra pedido, LineaAFacturarCompra l, string codigoIva, IReadOnlyList<AlbaranCompra> albaranes)
    {
        var lineas = l.Recibido.Select(r => DeAlbaran(albaranes.First(a => a.Lineas.Any(x => x.Id == r.Linea.Id)), r, codigoIva)).ToList();
        var enAlbaranes = l.Recibido.Sum(r => r.Cantidad);
        if (l.Cantidad > enAlbaranes)
        {
            var resto = l.Cantidad - enAlbaranes;
            lineas.Add(new LineaFacturaCompraComando(l.Linea.Descripcion, resto, l.Linea.PrecioUnitario, codigoIva)
            {
                ProductoId = l.Linea.ProductoId, Unidad = l.Linea.Unidad, ReferenciaProveedor = l.Linea.ReferenciaProveedor, Descuento = l.Linea.Descuento, Descuento2 = l.Linea.Descuento2,
                Importe = l.Linea.ImporteDe(resto), Origen = new OrigenLineaGasto(null, null, pedido.Id, l.Linea.Id, null, pedido.NumeroCompleto),
                BaseReconocida = pedido.Moneda.AEuros(l.Linea.ImporteDe(Math.Max(0m, l.CantidadRecibida - enAlbaranes))),
            });
        }

        // Entre todas suman lo mismo que la cantidad entera: el céntimo que baile al partirla va en la última.
        var baile = l.Importe - lineas.Sum(x => x.Importe!.Value);
        lineas[^1] = lineas[^1] with { Importe = lineas[^1].Importe + baile };
        return lineas;
    }

    public static LineaFacturaCompraComando DeAlbaran(AlbaranCompra albaran, LineaDeAlbaranAFacturar r, string? codigoIva) =>
        new(r.Linea.Descripcion, r.Cantidad, r.Linea.PrecioUnitario, codigoIva)
        {
            ProductoId = r.Linea.ProductoId, Unidad = r.Linea.Unidad, ReferenciaProveedor = r.Linea.ReferenciaProveedor, Descuento = r.Linea.Descuento, Descuento2 = r.Linea.Descuento2,
            Importe = r.Importe, Origen = new OrigenLineaGasto(albaran.Id, r.Linea.Id, r.Linea.PedidoId, r.Linea.LineaPedidoId, null, albaran.NumeroCompleto),
            BaseReconocida = albaran.Reconocido(r.Linea, r.Cantidad),
        };

    /// <summary>La de un concepto adicional que va aparte. El de una línea va a la cuenta de su artículo, si no tiene otra.</summary>
    public static LineaFacturaCompraComando De(PedidoCompra pedido, ConceptoAFacturarCompra c, string codigoIva) =>
        new(c.Concepto.Concepto, 1m, c.Importe, codigoIva)
        {
            ProductoId = c.Concepto is { CuentaContable: null, LineaId: { } linea } ? pedido.Lineas.FirstOrDefault(l => l.Id == linea)?.ProductoId : null,
            Cuenta = c.Concepto.CuentaContable, Origen = new OrigenLineaGasto(null, null, pedido.Id, c.Concepto.LineaId, c.Concepto.Id, pedido.NumeroCompleto),
        };
}
