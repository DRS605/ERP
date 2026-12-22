using System.Globalization;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace AlxorCore.Documentos.Infraestructura;

/// <summary>
/// Genera el PDF de un <b>informe tabular genérico</b> con QuestPDF (A4 apaisado o vertical), reutilizando la
/// plantilla de la empresa (logotipo, color, dirección y pie). Las columnas numéricas se alinean a la
/// derecha; se pinta una fila de totales si viene, y cada página numerada al pie.
/// </summary>
internal sealed class GeneradorPdfInformeQuestPdf : IGeneradorPdfInforme
{
    // Una fila de varias líneas que no cabe al pie de la página pasa entera a la siguiente. Las que ocupan más que esto se parten.
    private const float AltoFila = 60f;

    private readonly IReloj _reloj;

    public GeneradorPdfInformeQuestPdf(IReloj reloj) => _reloj = reloj;

    public byte[] Generar(InformePdf datos, EmpresaDto emisor)
    {
        ArgumentNullException.ThrowIfNull(datos);
        ArgumentNullException.ThrowIfNull(emisor);

        var columnas = datos.Columnas;
        var totales = datos.Totales;

        var documento = Document.Create(contenedor =>
        {
            contenedor.Page(pagina =>
            {
                pagina.Size(datos.Vertical ? PageSizes.A4 : PageSizes.A4.Landscape());
                pagina.Margin(32);
                pagina.DefaultTextStyle(x => PlantillaImpreso.Legible(x).FontSize(8.5f));

                var color = PlantillaImpreso.ColorMarca(emisor);

                pagina.Header().Row(fila =>
                {
                    fila.RelativeItem().Column(col => PlantillaImpreso.EscribirEmisor(col, emisor, color));
                    fila.ConstantItem(260).AlignRight().Column(col =>
                    {
                        col.Item().Text(datos.Titulo).Bold().FontSize(15).FontColor(color);
                        if (!string.IsNullOrWhiteSpace(datos.Subtitulo))
                        {
                            col.Item().Text(datos.Subtitulo).FontSize(9).FontColor(Colors.Grey.Darken1);
                        }

                        col.Item().Text(string.Create(CultureInfo.InvariantCulture, $"Generado: {_reloj.Ahora:dd/MM/yyyy HH:mm}")).FontSize(8).FontColor(Colors.Grey.Darken1);
                    });
                });

                pagina.Content().PaddingVertical(12).Table(tabla =>
                {
                    tabla.ColumnsDefinition(def =>
                    {
                        foreach (var c in columnas)
                        {
                            // Las columnas de texto ocupan algo más que las numéricas, salvo que el informe diga su anchura.
                            def.RelativeColumn(c.Peso is > 0f ? c.Peso.Value : c.Numerica ? 1.1f : 2f);
                        }
                    });

                    tabla.Header(encabezado =>
                    {
                        for (var i = 0; i < columnas.Count; i++)
                        {
                            var c = columnas[i];
                            var celda = encabezado.Cell().BorderBottom(1.3f).BorderColor(color).PaddingVertical(3).PaddingHorizontal(2);
                            (c.Numerica ? celda.AlignRight() : celda.AlignLeft()).Text(c.Titulo).Bold().FontColor(color);
                        }
                    });

                    var filas = datos.Filas ?? Array.Empty<IReadOnlyList<string>>();
                    var estilos = datos.Estilos;
                    var cebra = 0;
                    for (var f = 0; f < filas.Count; f++)
                    {
                        var r = filas[f];
                        var estilo = estilos is not null && f < estilos.Count ? estilos[f] : string.Empty;

                        if (estilo == EstiloFilaInforme.Grupo)
                        {
                            cebra = 0;
                            var etiqueta = r.Count > 0 ? (r[0] ?? string.Empty) : string.Empty;
                            tabla.Cell().ColumnSpan((uint)columnas.Count)
                                .Background(color).PaddingVertical(3).PaddingHorizontal(2)
                                .Text(etiqueta).Bold().FontColor(Colors.White);
                            continue;
                        }

                        if (estilo == EstiloFilaInforme.Subtotal)
                        {
                            for (var i = 0; i < columnas.Count; i++)
                            {
                                var valor = i < r.Count ? (r[i] ?? string.Empty) : string.Empty;
                                var celda = tabla.Cell().EnsureSpace(AltoFila).BorderTop(1).BorderColor(color).PaddingVertical(2.5f).PaddingHorizontal(2);
                                (columnas[i].Numerica ? celda.AlignRight() : celda.AlignLeft()).Text(valor).SemiBold();
                            }

                            continue;
                        }

                        var fondo = (cebra++ % 2 == 1) ? Colors.Grey.Lighten4 : Colors.White;
                        for (var i = 0; i < columnas.Count; i++)
                        {
                            var valor = i < r.Count ? (r[i] ?? string.Empty) : string.Empty;
                            var celda = tabla.Cell().EnsureSpace(AltoFila).Background(fondo).PaddingVertical(2.5f).PaddingHorizontal(2);
                            (columnas[i].Numerica ? celda.AlignRight() : celda.AlignLeft()).Text(valor);
                        }
                    }

                    if (totales is { Count: > 0 })
                    {
                        for (var i = 0; i < columnas.Count; i++)
                        {
                            var valor = i < totales.Count ? (totales[i] ?? string.Empty) : string.Empty;
                            var celda = tabla.Cell().EnsureSpace(AltoFila).BorderTop(1.3f).BorderColor(color).PaddingVertical(3).PaddingHorizontal(2);
                            (columnas[i].Numerica ? celda.AlignRight() : celda.AlignLeft()).Text(valor).Bold();
                        }
                    }
                });

                pagina.Footer().Row(fila =>
                {
                    fila.RelativeItem().Text(texto => PlantillaImpreso.EscribirPie(texto, emisor));
                    fila.ConstantItem(90).AlignRight().Text(texto =>
                    {
                        texto.DefaultTextStyle(x => x.FontSize(8).FontColor(Colors.Grey.Darken1));
                        texto.Span("Pág. ");
                        texto.CurrentPageNumber();
                        texto.Span(" / ");
                        texto.TotalPages();
                    });
                });
            });
        });

        return documento.GeneratePdf();
    }
}
