using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using QuestPDF.Fluent;
using QuestPDF.Helpers;

namespace AlxorCore.Documentos.Infraestructura;

/// <summary>
/// Genera el PDF de un albarán de venta (nota de entrega) con QuestPDF. Es un documento de entrega: lista
/// los artículos y cantidades servidas, sin importes. No es una factura.
/// </summary>
internal sealed class GeneradorPdfAlbaranVentaQuestPdf : IGeneradorPdfAlbaranVenta
{
    public byte[] Generar(AlbaranVentaDto albaran, string clienteNombre, EmpresaDto emisor)
    {
        ArgumentNullException.ThrowIfNull(albaran);
        ArgumentNullException.ThrowIfNull(emisor);

        var documento = Document.Create(contenedor =>
        {
            contenedor.Page(pagina =>
            {
                pagina.Size(PageSizes.A4);
                pagina.Margin(40);
                pagina.DefaultTextStyle(x => x.FontSize(10));

                var color = PlantillaImpreso.ColorMarca(emisor);
                pagina.Header().Row(fila =>
                {
                    fila.RelativeItem().Column(col => PlantillaImpreso.EscribirEmisor(col, emisor, color));
                    fila.ConstantItem(200).AlignRight().Column(col =>
                    {
                        col.Item().Text("ALBARÁN").Bold().FontSize(16).FontColor(color);
                        col.Item().Text(albaran.NumeroCompleto);
                        col.Item().Text($"Fecha: {albaran.Fecha:dd/MM/yyyy}");
                        if (!string.IsNullOrWhiteSpace(albaran.Referencia))
                        {
                            col.Item().Text($"Ref.: {albaran.Referencia}").FontColor(Colors.Grey.Darken1);
                        }
                    });
                });

                pagina.Content().PaddingVertical(15).Column(col =>
                {
                    col.Item().PaddingBottom(10).Column(cliente =>
                    {
                        cliente.Item().Text("Cliente").Bold();
                        cliente.Item().Text(clienteNombre);
                    });

                    col.Item().Table(tabla =>
                    {
                        tabla.ColumnsDefinition(columnas =>
                        {
                            columnas.RelativeColumn(5);
                            columnas.RelativeColumn(1);
                        });

                        tabla.Header(encabezado =>
                        {
                            static QuestPDF.Infrastructure.IContainer Celda(QuestPDF.Infrastructure.IContainer c, QuestPDF.Infrastructure.Color color) => c.BorderBottom(1.5f).BorderColor(color).PaddingBottom(3);
                            Celda(encabezado.Cell(), color).Text("Descripción").Bold().FontColor(color);
                            Celda(encabezado.Cell(), color).AlignRight().Text("Cantidad").Bold().FontColor(color);
                        });

                        foreach (var linea in albaran.Lineas)
                        {
                            tabla.Cell().Text(linea.Descripcion);
                            tabla.Cell().AlignRight().Text(Redondeo.Formatear(linea.Cantidad));
                        }
                    });

                    col.Item().PaddingTop(28).Row(firma =>
                    {
                        firma.RelativeItem().Text("Recibí conforme:").FontColor(Colors.Grey.Darken1);
                        firma.ConstantItem(200).BorderBottom(1).BorderColor(Colors.Grey.Medium).Height(24);
                    });

                    col.Item().PaddingTop(16).Text("Albarán de entrega de mercancía. No tiene carácter de factura.")
                        .FontSize(8).FontColor(Colors.Grey.Darken1);
                });

                pagina.Footer().AlignCenter().Text(texto => PlantillaImpreso.EscribirPie(texto, emisor));
            });
        });

        return documento.GeneratePdf();
    }
}
