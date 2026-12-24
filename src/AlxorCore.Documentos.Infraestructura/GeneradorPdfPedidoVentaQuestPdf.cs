using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;

namespace AlxorCore.Documentos.Infraestructura;

/// <summary>
/// Genera el PDF de un pedido de venta (confirmación de pedido) con QuestPDF, con su total con IVA: lo que el cliente va a pagar. No es una factura.
/// </summary>
internal sealed class GeneradorPdfPedidoVentaQuestPdf : IGeneradorPdfPedidoVenta
{
    public byte[] Generar(IReadOnlyList<PedidoImpreso> pedidos, EmpresaDto emisor)
    {
        ArgumentNullException.ThrowIfNull(pedidos);
        ArgumentNullException.ThrowIfNull(emisor);
        return pedidos.Count == 1
            ? Documento(pedidos[0], emisor).GeneratePdf()
            : Document.Merge(pedidos.Select(p => Documento(p, emisor))).UseOriginalPageNumbers().GeneratePdf();
    }

    private static Document Documento(PedidoImpreso impreso, EmpresaDto emisor)
    {
        var (pedido, cliente, facturarA, _) = impreso;
        var t = TextosImpreso.De(impreso.Idioma);
        var color = PlantillaImpreso.ColorMarca(emisor);
        var hayDescuentos = pedido.Lineas.Any(l => l.PorcentajeDescuento != 0m);
        var totales = pedido.Totales;
        var porcentajes = totales?.Desglose.GroupBy(d => d.CodigoIva, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First().Porcentaje, StringComparer.OrdinalIgnoreCase) ?? [];
        var impuesto = t[pedido.Lineas.Any(l => Impuesto.EsIgic(l.CodigoIva)) ? "IGIC" : "IVA"];
        return Document.Create(contenedor => contenedor.Page(pagina =>
        {
            PlantillaImpreso.Hoja(pagina);
            pagina.Header().Element(c => PlantillaImpreso.EscribirCabecera(c, emisor, color, new TituloImpreso(t["Pedido"], pedido.NumeroCompleto, t.Dia(pedido.Fecha))
            {
                Anulado = pedido.Estado == nameof(EstadoPedidoVenta.Cancelado) ? t["Cancelado"] : null,
                Notas = pedido.Estado == nameof(EstadoPedidoVenta.Borrador) ? [t["Borrador, sin confirmar"]] : [],
            }, textos: t));

            pagina.Content().PaddingTop(16).Column(col =>
            {
                col.Spacing(14);
                PlantillaImpreso.EscribirCliente(col, t, cliente, pedido.DireccionEnvio, facturarA);
                PlantillaImpreso.EscribirDatos(col, color,
                [
                    (t["Entrega"], t.Dia(pedido.FechaEntrega)),
                    (t["Su referencia"], pedido.Referencia),
                    (t["Pedido por"], pedido.SolicitadoPor),
                    (t["Forma de pago"], pedido.FormaPagoNombre ?? pedido.FormaPagoCliente),
                    (t["Comercial"], pedido.ComercialNombre),
                    (t["Almacén"], pedido.AlmacenNombre),
                    (t["Transportista"], pedido.TransportistaNombre),
                    (t["Incoterm"], pedido.Incoterm),
                    (t["Portes"], PlantillaImpreso.EscribirPortes(t, pedido.Portes)),
                    (t["Moneda"], t.Moneda(pedido.Divisa)),
                ]);

                LineasImpreso.Escribir(col.Item(), t,
                    [new(t["Cantidad"], 60), new(t["Precio"], 70), .. hayDescuentos ? [new ColumnaImpresa(t["Dto."], 44)] : Array.Empty<ColumnaImpresa>(), new(impuesto, 46), new(t["Base"], 76)],
                    pedido.Lineas.Select(l => new LineaImpresa(
                        c => Descripcion(c, t, l),
                        [
                            t.Cantidad(l.Cantidad - l.CantidadAnulada), t.Precio(l.PrecioUnitario),
                            .. hayDescuentos ? [PlantillaImpreso.Descuento(t, l.PorcentajeDescuento)] : Array.Empty<string>(),
                            porcentajes.TryGetValue(l.CodigoIva, out var iva) ? t.Porcentaje(iva) : string.Empty,
                            t.Numero(l.Base),
                        ])
                    {
                        Conceptos = PlantillaImpreso.ConceptosDe(t, l.Id, pedido.Cargos, hayDescuentos ? 5 : 4, iva => porcentajes.TryGetValue(iva, out var tipo) ? tipo : null),
                    }));

                // Cada concepto de todo el pedido, con lo que suma o resta: sin ellos, el total no sale de las líneas.
                var suma = PlantillaImpreso.SumaConCargos(t, pedido.Total - pedido.TotalCargos, pedido.Cargos);
                if (totales is null)
                {
                    PlantillaImpreso.EscribirCierre(col, t, color, null, suma, t["Total sin IVA"], pedido.Total, pedido.Divisa);
                }
                else
                {
                    PlantillaImpreso.EscribirCierre(col, t, color,
                        totales.Desglose.Select(d => new LineaCuadroImpuestos(d.Porcentaje, d.Base, d.Cuota, d.PorcentajeRecargo, d.Recargo, Impuesto.EsIgic(d.CodigoIva))).ToList(),
                        [
                            .. suma,
                            (t["Base imponible"], totales.Base),
                            (impuesto, totales.Iva),
                            .. totales.Recargo != 0m ? [(t["Recargo de equivalencia"], totales.Recargo)] : Array.Empty<(string, decimal)>(),
                            .. PlantillaImpreso.Suplidos(t, pedido.Cargos),
                        ],
                        t["Total"], totales.Total, pedido.Divisa);
                }

                PlantillaImpreso.EscribirNota(col, t["Observaciones"], pedido.Observaciones);
                PlantillaImpreso.EscribirMencion(col, pedido.MencionPlastico);
                PlantillaImpreso.EscribirMencion(col, pedido.Estado == nameof(EstadoPedidoVenta.Borrador) ? t["No tiene carácter de factura."] : t["Confirmación de pedido. No tiene carácter de factura."]);
            });

            pagina.Footer().Element(c => PlantillaImpreso.EscribirPie(c, emisor, textos: t));
        }));
    }

    /// <summary>La descripción y, si no se va a entregar entera, cuánto se pidió.</summary>
    private static void Descripcion(IContainer celda, TextosImpreso t, LineaPedidoVentaDto linea) =>
        celda.Column(col =>
        {
            PlantillaImpreso.EscribirDescripcion(col.Item(), t, linea.Descripcion, linea.ReferenciaCliente, linea.Kit, linea.Cantidad - linea.CantidadAnulada);
            if (linea.CantidadAnulada > 0m)
            {
                col.Item().Text(t.Con("Cantidad pedida: {0}. Cantidad cancelada: {1}.", t.Cantidad(linea.Cantidad), t.Cantidad(linea.CantidadAnulada))).FontSize(8).FontColor(PlantillaImpreso.Gris);
            }
        });
}
