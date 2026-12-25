using AlxorCore.Compras.Aplicacion;
using AlxorCore.Compras.Dominio;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Documentos.Disenos;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Organizacion.Aplicacion.Modelos;

namespace AlxorCore.Documentos.Infraestructura.Impresos;

internal static partial class VistasDeDocumentos
{
    /// <summary>El pedido que se le hace a un proveedor.</summary>
    public static DocumentoVisto De(PedidoCompraImpreso impreso, EmpresaDto emisor)
    {
        var p = impreso.Pedido;
        var (t, apoyo, entrega) = (TextosImpreso.De(impreso.Idioma), Apoyo(impreso.Ajuste), impreso.Entrega);
        var impuesto = t[Impuesto.NombreDe((p.Totales?.Desglose.Select(d => (string?)d.CodigoIva) ?? []).Concat(p.Lineas.Select(l => l.CodigoIva)))];
        var (borrador, pendiente) = (p.Estado == nameof(EstadoPedido.Borrador), p.Estado == nameof(EstadoPedido.PendienteAprobacion));
        var cancelado = p.Estado == nameof(EstadoPedido.Cancelado);
        var titulo = new TituloImpreso(t["Pedido de compra"], p.NumeroCompleto, t.Dia(p.Fecha))
        {
            Anulado = cancelado ? t["Cancelado"] : null,
            Notas = borrador ? [t["Borrador, sin confirmar"]] : pendiente ? [t["Pendiente de aprobación"]]
                : !cancelado && impreso.SustituyeAlDel is { } antes ? [t.Con("Sustituye al enviado el {0}", t.Dia(antes))] : [],
        };
        var totales = p.Totales is { } suma
            ? new TotalesVenta(suma.Base, suma.Iva, suma.Recargo, suma.Total, suma.Desglose.Select(d => new IvaDeTotal(d.CodigoIva, d.Porcentaje, d.Base, d.Cuota, d.PorcentajeRecargo, d.Recargo)).ToList()) : null;
        var conceptos = p.Conceptos.Select(c => new CargoVentaDto(c.Id, c.Concepto, c.Valor, c.CodigoIva, c.Calculo == CalculoCargo.Porcentaje, c.EsAbono, c.Calculo, c.Destino, c.Reparto, c.Base, c.PorDefecto)
        {
            Cantidad = c.Cantidad, Importe = c.Importe, LineaId = c.LineaId,
        }).ToList();
        var (porcentajes, ficha, varias) = (Porcentajes(totales), apoyo.Proveedor, impreso.OtrasEntregas.Count > 0);
        var valores = DeTodos(t, emisor, titulo, p.Fecha);
        Importes(valores, t, totales, p.NetoLineas, conceptos, p.Divisa, p.Cambio, impuesto, p.Lineas.Any(l => l.Descuento != 0m || l.Descuento2 != 0m));
        valores.Remove("Suplidos");
        Poner(valores,
            ("Proveedor.Nombre", impreso.Proveedor.Nombre), ("Proveedor.Nif", impreso.Proveedor.Nif), ("Proveedor.Domicilio", string.Join('\n', impreso.Proveedor.Domicilio)), ("Proveedor.Codigo", ficha?.Codigo),
            ("Proveedor.NombreComercial", ficha?.NombreComercial), ("Proveedor.Calle", ficha?.Calle), ("Proveedor.CodigoPostal", ficha?.CodigoPostal), ("Proveedor.Poblacion", ficha?.Poblacion),
            ("Proveedor.Provincia", ficha?.Provincia), ("Proveedor.Pais", Pais(t, ficha?.Pais)), ("Proveedor.Email", ficha?.Email), ("Proveedor.Tipo", ficha?.Tipo),
            ("Referencia", p.Referencia), ("Observaciones", p.Observaciones), ("AtencionDe", p.AtencionDe), ("FechaEntrega", p.FechaPrevista), ("Comprador", p.CompradorNombre),
            ("EsBorrador", borrador), ("PendienteAprobacion", pendiente), ("SustituyeAlDel", impreso.SustituyeAlDel), ("VariasEntregas", varias),
            ("HayReferencias", p.Lineas.Any(l => !string.IsNullOrWhiteSpace(l.ReferenciaProveedor))),
            ("Almacen", p.AlmacenNombre), ("Transportista", p.TransportistaNombre), ("Incoterm", p.Incoterm), ("Portes", PlantillaImpreso.EscribirPortes(t, (PortesFactura)(int)p.Portes)),
            ("FormaPago", p.FormaPagoNombre ?? p.FormaPagoProveedor), ("Entrega.Nombre", entrega.Nombre), ("Entrega.Domicilio", Domicilio(t, entrega.Domicilio)));
        DelTercero(valores, apoyo, "proveedor", ficha?.Id);

        var visto = new DocumentoVisto(TipoImpreso.PedidoCompra, t, emisor, titulo, impreso.Proveedor, valores)
        {
            EtiquetaCliente = t["Proveedor"], EtiquetaEnvio = t["Entregar en"], Recibe = entrega.Nombre, Envio = entrega.Domicilio, Impuesto = impuesto, Divisa = p.Divisa, Cuadro = Cuadro(totales),
            Total = totales?.Total ?? p.Total, EtiquetaTotal = t[totales is null ? "Total sin IVA" : "Total"], Sumas = totales is null ? PlantillaImpreso.SumaConCargos(t, p.NetoLineas, conceptos) : Sumas(t, totales, p.NetoLineas, conceptos, impuesto),
        };
        visto.Poner(CamposDeImpreso.Linea, p.Lineas.SelectMany(l =>
        {
            var suya = varias ? l.AlmacenId is { } otro && impreso.OtrasEntregas.TryGetValue(otro, out var distinta) ? distinta : entrega : null;
            return ConConceptos(t, apoyo, new LineaVista(l.Descripcion, l.Cantidad - l.CantidadAnulada, l.ProductoId)
            {
                Precio = l.PrecioUnitario, Descuento = l.Descuento, CodigoIva = l.CodigoIva, PorcentajeIva = l.CodigoIva is { } codigo && porcentajes.TryGetValue(codigo, out var iva) ? iva : null, Base = l.Importe,
                Detalles = new[]
                {
                    l.FechaPrevista is { } dia && dia != p.FechaPrevista ? t.Con("Entregar el {0}", t.Dia(dia)) : null,
                    l.CantidadAnulada > 0m ? t.Con("Cantidad pedida: {0}. Cantidad cancelada: {1}.", t.Cantidad(l.Cantidad), t.Cantidad(l.CantidadAnulada)) : null,
                }.OfType<string>().ToList(),
                Otros =
                [
                    ("Linea.Descuento2", l.Descuento2 != 0m ? l.Descuento2 : null), ("Linea.PrecioNeto", l.PrecioUnitario * (1m - (l.Descuento / 100m)) * (1m - (l.Descuento2 / 100m))),
                    ("Linea.Referencia", l.ReferenciaProveedor), ("Linea.Unidad", l.Unidad), ("Linea.Contenido", l.FactorUnidad != 1m ? l.FactorUnidad : null), ("Linea.FechaEntrega", l.FechaPrevista ?? p.FechaPrevista),
                    ("Linea.Almacen", l.AlmacenNombre ?? p.AlmacenNombre), ("Linea.CantidadPedida", l.Cantidad), ("Linea.CantidadCancelada", l.CantidadAnulada), ("Linea.CantidadRecibida", l.CantidadRecibida),
                    (LugarDeEntrega, suya is null ? null : t.Con("Entregar en: {0}", string.Join(" · ", new[] { suya.Nombre }.Concat(t.Domicilio(suya.Domicilio)).Where(x => !string.IsNullOrWhiteSpace(x))))),
                ],
            }, l.Id, conceptos, porcentajes);
        }));
        visto.Poner(CamposDeImpreso.Impuesto, FilasDeImpuestos(t, visto.Cuadro));
        return visto;
    }
}
