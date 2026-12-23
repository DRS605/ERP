using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using QuestPDF.Fluent;
using QuestPDF.Helpers;

namespace AlxorCore.Documentos.Infraestructura;

/// <summary>
/// Genera el PDF de un pedido de venta (confirmación de pedido) con QuestPDF. No es un documento fiscal:
/// muestra importes base; el IVA se liquida al facturar.
/// </summary>
internal sealed class GeneradorPdfPedidoVentaQuestPdf : IGeneradorPdfPedidoVenta
{
    public byte[] Generar(PedidoVentaDto pedido, EmpresaDto emisor)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        ArgumentNullException.ThrowIfNull(emisor);

        var documento = Document.Create(contenedor =>
        {
            contenedor.Page(pagina =>
            {
                pagina.Size(PageSizes.A4);
                pagina.Margin(40);
                pagina.DefaultTextStyle(x => PlantillaImpreso.Legible(x).FontSize(10));

                var color = PlantillaImpreso.ColorMarca(emisor);
                pagina.Header().Row(fila =>
                {
                    fila.RelativeItem().Column(col => PlantillaImpreso.EscribirEmisor(col, emisor, color));
                    fila.ConstantItem(200).AlignRight().Column(col =>
                    {
                        col.Item().Text("PEDIDO").Bold().FontSize(16).FontColor(color);
                        col.Item().Text(pedido.NumeroCompleto);
                        col.Item().Text($"Fecha: {pedido.Fecha:dd/MM/yyyy}");
                        if (PlantillaImpreso.SuReferencia(pedido.Referencia) is { } suya)
                        {
                            col.Item().Text(suya).SemiBold();
                        }

                        if (pedido.FechaEntrega is { } entrega)
                        {
                            col.Item().Text($"Entrega: {entrega:dd/MM/yyyy}").SemiBold();
                        }

                        col.Item().Text($"Estado: {pedido.Estado}").FontColor(Colors.Grey.Darken1);
                    });
                });

                pagina.Content().PaddingVertical(15).Column(col =>
                {
                    col.Item().PaddingBottom(10).Column(cliente =>
                    {
                        cliente.Item().Text("Cliente").Bold();
                        cliente.Item().Text(pedido.ClienteNombre);
                    });

                    col.Item().Table(tabla =>
                    {
                        tabla.ColumnsDefinition(columnas =>
                        {
                            columnas.RelativeColumn(4);
                            columnas.RelativeColumn(1);
                            columnas.RelativeColumn(1);
                            columnas.RelativeColumn(1);
                            columnas.RelativeColumn(1);
                        });

                        tabla.Header(encabezado =>
                        {
                            static QuestPDF.Infrastructure.IContainer Celda(QuestPDF.Infrastructure.IContainer c, QuestPDF.Infrastructure.Color color) => c.BorderBottom(1.5f).BorderColor(color).PaddingBottom(3);
                            Celda(encabezado.Cell(), color).Text("Descripción").Bold().FontColor(color);
                            Celda(encabezado.Cell(), color).AlignRight().Text("Cantidad").Bold().FontColor(color);
                            Celda(encabezado.Cell(), color).AlignRight().Text("Precio").Bold().FontColor(color);
                            Celda(encabezado.Cell(), color).AlignRight().Text("Dto.").Bold().FontColor(color);
                            Celda(encabezado.Cell(), color).AlignRight().Text("Base").Bold().FontColor(color);
                        });

                        foreach (var linea in pedido.Lineas)
                        {
                            PlantillaImpreso.EscribirDescripcion(tabla.Cell(), linea.Descripcion, linea.ReferenciaCliente, linea.Kit, linea.Cantidad);
                            tabla.Cell().AlignRight().Text(Redondeo.Formatear(linea.Cantidad));
                            tabla.Cell().AlignRight().Text(Redondeo.FormatearPrecio(linea.PrecioUnitario));
                            tabla.Cell().AlignRight().Text(linea.PorcentajeDescuento != 0m ? ContenidoLegalFactura.Porcentaje(linea.PorcentajeDescuento) : string.Empty);
                            tabla.Cell().AlignRight().Text(Redondeo.Formatear(linea.Base));
                        }
                    });

                    col.Item().AlignRight().PaddingTop(15).Column(totales =>
                    {
                        totales.Item().Text($"TOTAL (base): {Redondeo.Formatear(pedido.Total)} €").Bold().FontSize(13).FontColor(color);
                    });

                    if (!string.IsNullOrWhiteSpace(pedido.MencionPlastico))
                    {
                        col.Item().PaddingTop(12).Text(pedido.MencionPlastico).FontSize(8).Italic();
                    }

                    col.Item().PaddingTop(24).Text("Confirmación de pedido. Los importes son base imponible; el IVA se aplicará en la factura.")
                        .FontSize(8).FontColor(Colors.Grey.Darken1);
                });

                pagina.Footer().AlignCenter().Text(texto => PlantillaImpreso.EscribirPie(texto, emisor));
            });
        });

        return documento.GeneratePdf();
    }
}
