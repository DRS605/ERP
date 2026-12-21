using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace AlxorCore.Documentos.Infraestructura;

/// <summary>
/// Genera el PDF de una <b>ficha por secciones</b> con QuestPDF (A4 vertical) y la plantilla de la empresa:
/// los datos de cabecera en dos columnas, los avisos, las cifras destacadas en recuadros y cada sección con su
/// tabla (columnas numéricas a la derecha, totales y nota). Páginas numeradas al pie.
/// </summary>
internal sealed class GeneradorPdfFichaQuestPdf : IGeneradorPdfFicha
{
    private const int CifrasPorFila = 4;

    public byte[] Generar(FichaPdf datos, EmpresaDto emisor)
    {
        ArgumentNullException.ThrowIfNull(datos);
        ArgumentNullException.ThrowIfNull(emisor);

        var documento = Document.Create(contenedor =>
        {
            contenedor.Page(pagina =>
            {
                pagina.Size(PageSizes.A4);
                pagina.Margin(34);
                pagina.DefaultTextStyle(x => PlantillaImpreso.Legible(x).FontSize(8.5f));

                var color = PlantillaImpreso.ColorMarca(emisor);

                pagina.Header().Row(fila =>
                {
                    fila.RelativeItem().Column(col => PlantillaImpreso.EscribirEmisor(col, emisor, color));
                    fila.ConstantItem(250).AlignRight().Column(col =>
                    {
                        col.Item().AlignRight().Text(datos.Titulo).Bold().FontSize(14).FontColor(color);
                        if (!string.IsNullOrWhiteSpace(datos.Subtitulo))
                        {
                            col.Item().AlignRight().Text(datos.Subtitulo).FontSize(9.5f).SemiBold();
                        }

                        col.Item().AlignRight().Text($"Generado: {DateTime.Now:dd/MM/yyyy HH:mm}").FontSize(8).FontColor(Colors.Grey.Darken1);
                    });
                });

                pagina.Content().PaddingVertical(12).Column(col =>
                {
                    col.Spacing(10);

                    if (datos.Datos.Count > 0)
                    {
                        col.Item().Border(1).BorderColor(Colors.Grey.Lighten2).Padding(8).Table(tabla =>
                        {
                            tabla.ColumnsDefinition(def =>
                            {
                                def.ConstantColumn(78);
                                def.RelativeColumn();
                                def.ConstantColumn(78);
                                def.RelativeColumn();
                            });

                            foreach (var d in datos.Datos)
                            {
                                tabla.Cell().PaddingVertical(1.5f).Text(d.Etiqueta).FontColor(Colors.Grey.Darken2);
                                tabla.Cell().PaddingVertical(1.5f).PaddingRight(8).Text(d.Valor).SemiBold();
                            }
                        });
                    }

                    foreach (var aviso in datos.Avisos ?? [])
                    {
                        var tono = ColorTono(aviso.Tono, color);
                        col.Item().BorderLeft(3).BorderColor(tono).Background(Colors.Grey.Lighten4).PaddingVertical(4).PaddingHorizontal(8)
                            .Text(aviso.Texto).FontColor(tono).SemiBold();
                    }

                    for (var i = 0; i < datos.Cifras.Count; i += CifrasPorFila)
                    {
                        var grupo = datos.Cifras.Skip(i).Take(CifrasPorFila).ToList();
                        col.Item().Row(fila =>
                        {
                            fila.Spacing(8);
                            foreach (var c in grupo)
                            {
                                var tono = ColorTono(c.Tono, Colors.Black);
                                fila.RelativeItem().Border(1).BorderColor(c.Tono == TonoFichaPdf.Normal ? Colors.Grey.Lighten2 : tono)
                                    .Padding(6).Column(caja =>
                                    {
                                        caja.Item().Text(c.Etiqueta).FontSize(7.5f).FontColor(Colors.Grey.Darken2);
                                        caja.Item().Text(c.Valor).Bold().FontSize(12).FontColor(tono);
                                        if (!string.IsNullOrWhiteSpace(c.Nota))
                                        {
                                            caja.Item().Text(c.Nota).FontSize(7.5f).FontColor(Colors.Grey.Darken1);
                                        }
                                    });
                            }

                            for (var vacio = grupo.Count; vacio < CifrasPorFila; vacio++)
                            {
                                fila.RelativeItem();
                            }
                        });
                    }

                    foreach (var s in datos.Secciones)
                    {
                        col.Item().Element(e => Seccion(e, s, color));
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

    private static void Seccion(IContainer contenedor, FichaPdfSeccion s, Color color)
    {
        contenedor.Column(col =>
        {
            col.Item().PaddingBottom(3).Text(s.Titulo).Bold().FontSize(10).FontColor(color);
            var filas = s.Filas ?? [];
            if (filas.Count == 0)
            {
                col.Item().Text(string.IsNullOrWhiteSpace(s.SinDatos) ? "Nada pendiente." : s.SinDatos).FontColor(Colors.Grey.Darken1);
            }
            else
            {
                col.Item().Table(tabla =>
                {
                    tabla.ColumnsDefinition(def =>
                    {
                        foreach (var c in s.Columnas)
                        {
                            def.RelativeColumn(c.Numerica ? 1.1f : 1.8f);
                        }
                    });

                    tabla.Header(encabezado =>
                    {
                        foreach (var c in s.Columnas)
                        {
                            var celda = encabezado.Cell().BorderBottom(1.2f).BorderColor(color).PaddingVertical(2.5f).PaddingHorizontal(2);
                            (c.Numerica ? celda.AlignRight() : celda.AlignLeft()).Text(c.Titulo).Bold().FontSize(8).FontColor(color);
                        }
                    });

                    for (var f = 0; f < filas.Count; f++)
                    {
                        var r = filas[f];
                        var fondo = f % 2 == 1 ? Colors.Grey.Lighten4 : Colors.White;
                        for (var i = 0; i < s.Columnas.Count; i++)
                        {
                            var valor = i < r.Count ? (r[i] ?? string.Empty) : string.Empty;
                            var celda = tabla.Cell().Background(fondo).PaddingVertical(2).PaddingHorizontal(2);
                            (s.Columnas[i].Numerica ? celda.AlignRight() : celda.AlignLeft()).Text(valor);
                        }
                    }

                    if (s.Totales is { Count: > 0 } totales)
                    {
                        for (var i = 0; i < s.Columnas.Count; i++)
                        {
                            var valor = i < totales.Count ? (totales[i] ?? string.Empty) : string.Empty;
                            var celda = tabla.Cell().BorderTop(1.2f).BorderColor(color).PaddingVertical(2.5f).PaddingHorizontal(2);
                            (s.Columnas[i].Numerica ? celda.AlignRight() : celda.AlignLeft()).Text(valor).Bold();
                        }
                    }
                });
            }

            if (!string.IsNullOrWhiteSpace(s.Nota))
            {
                col.Item().PaddingTop(2).Text(s.Nota).FontSize(7.5f).FontColor(Colors.Grey.Darken1);
            }
        });
    }

    private static Color ColorTono(string? tono, Color porDefecto) => tono switch
    {
        TonoFichaPdf.Bien => Colors.Green.Darken3,
        TonoFichaPdf.Aviso => Colors.Orange.Darken3,
        TonoFichaPdf.Alerta => Colors.Red.Darken2,
        _ => porDefecto,
    };
}
