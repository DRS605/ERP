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
    public byte[] Generar(PedidoVentaDto pedido, DestinatarioImpreso cliente, DestinatarioImpreso? facturarA, EmpresaDto emisor)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        ArgumentNullException.ThrowIfNull(cliente);
        ArgumentNullException.ThrowIfNull(emisor);

        var color = PlantillaImpreso.ColorMarca(emisor);
        var hayDescuentos = pedido.Lineas.Any(l => l.PorcentajeDescuento != 0m);
        var totales = pedido.Totales;
        var porcentajes = totales?.Desglose.GroupBy(d => d.CodigoIva, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First().Porcentaje, StringComparer.OrdinalIgnoreCase) ?? [];
        var impuesto = pedido.Lineas.Any(l => Impuesto.EsIgic(l.CodigoIva)) ? "IGIC" : "IVA";
        return Document.Create(contenedor => contenedor.Page(pagina =>
        {
            PlantillaImpreso.Hoja(pagina);
            pagina.Header().Element(c => PlantillaImpreso.EscribirCabecera(c, emisor, color, new TituloImpreso("Pedido", pedido.NumeroCompleto, $"{pedido.Fecha:dd/MM/yyyy}")
            {
                Anulado = pedido.Estado == nameof(EstadoPedidoVenta.Cancelado) ? "Cancelado" : null,
                Notas = pedido.Estado == nameof(EstadoPedidoVenta.Borrador) ? ["Borrador, sin confirmar"] : [],
            }));

            pagina.Content().PaddingTop(16).Column(col =>
            {
                col.Spacing(14);
                PlantillaImpreso.EscribirCliente(col, cliente, pedido.DireccionEnvio, facturarA);
                PlantillaImpreso.EscribirDatos(col, color,
                [
                    ("Entrega", PlantillaImpreso.Dia(pedido.FechaEntrega)),
                    ("Su referencia", pedido.Referencia),
                    ("Pedido por", pedido.SolicitadoPor),
                    ("Forma de pago", pedido.FormaPagoNombre ?? pedido.FormaPagoCliente),
                    ("Comercial", pedido.ComercialNombre),
                    ("Almacén", pedido.AlmacenNombre),
                    ("Transportista", pedido.TransportistaNombre),
                    ("Incoterm", pedido.Incoterm),
                    ("Portes", PlantillaImpreso.EscribirPortes(pedido.Portes)),
                    ("Moneda", PlantillaImpreso.Moneda(pedido.Divisa)),
                ]);

                LineasImpreso.Escribir(col.Item(),
                    [new("Cantidad", 60), new("Precio", 70), .. hayDescuentos ? [new ColumnaImpresa("Dto.", 44)] : Array.Empty<ColumnaImpresa>(), new(impuesto, 46), new("Base", 76)],
                    pedido.Lineas.Select(l => new LineaImpresa(
                        c => Descripcion(c, l),
                        [
                            (l.Cantidad - l.CantidadAnulada).EnEspanol(), Redondeo.FormatearPrecio(l.PrecioUnitario),
                            .. hayDescuentos ? [PlantillaImpreso.Descuento(l.PorcentajeDescuento)] : Array.Empty<string>(),
                            porcentajes.TryGetValue(l.CodigoIva, out var iva) ? ContenidoLegalFactura.Porcentaje(iva) : string.Empty,
                            Redondeo.Formatear(l.Base),
                        ])));

                // Cada cargo y abono, con lo que suma o resta: sin ellos, el total no sale de las líneas.
                var suma = PlantillaImpreso.SumaConCargos(pedido.Total - pedido.TotalCargos, pedido.Cargos);
                if (totales is null)
                {
                    PlantillaImpreso.EscribirCierre(col, color, null, suma, "Total sin IVA", pedido.Total, pedido.Divisa);
                }
                else
                {
                    PlantillaImpreso.EscribirCierre(col, color,
                        totales.Desglose.Select(d => new LineaCuadroImpuestos(d.Porcentaje, d.Base, d.Cuota, d.PorcentajeRecargo, d.Recargo, Impuesto.EsIgic(d.CodigoIva))).ToList(),
                        [
                            .. suma,
                            ("Base imponible", totales.Base),
                            (impuesto, totales.Iva),
                            .. totales.Recargo != 0m ? [("Recargo de equivalencia", totales.Recargo)] : Array.Empty<(string, decimal)>(),
                        ],
                        "Total", totales.Total, pedido.Divisa);
                }

                PlantillaImpreso.EscribirNota(col, "Observaciones", pedido.Observaciones);
                PlantillaImpreso.EscribirMencion(col, pedido.MencionPlastico);
                PlantillaImpreso.EscribirMencion(col, pedido.Estado == nameof(EstadoPedidoVenta.Borrador) ? "No tiene carácter de factura." : "Confirmación de pedido. No tiene carácter de factura.");
            });

            pagina.Footer().Element(c => PlantillaImpreso.EscribirPie(c, emisor));
        })).GeneratePdf();
    }

    /// <summary>La descripción y, si no se va a entregar entera, cuánto se pidió.</summary>
    private static void Descripcion(IContainer celda, LineaPedidoVentaDto linea) =>
        celda.Column(col =>
        {
            PlantillaImpreso.EscribirDescripcion(col.Item(), linea.Descripcion, linea.ReferenciaCliente, linea.Kit, linea.Cantidad - linea.CantidadAnulada);
            if (linea.CantidadAnulada > 0m)
            {
                col.Item().Text($"De {linea.Cantidad.EnEspanol()} que se pidieron, ya no se entregan {linea.CantidadAnulada.EnEspanol()}.").FontSize(8).FontColor(PlantillaImpreso.Gris);
            }
        });
}
