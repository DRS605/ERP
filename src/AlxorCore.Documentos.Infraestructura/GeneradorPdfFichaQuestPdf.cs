using System.Globalization;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace AlxorCore.Documentos.Infraestructura;

/// <summary>
/// Genera el PDF de una <b>ficha por secciones</b> con QuestPDF (A4 vertical) y la plantilla de la empresa:
/// los datos de cabecera en dos columnas, los avisos, las cifras destacadas en recuadros y cada sección con su
/// tabla (columnas numéricas a la derecha, totales y nota). Páginas numeradas al pie. El libro de fichas
/// imprime varias seguidas (o una por página) bajo un mismo título: el detalle de un listado de terceros.
/// </summary>
internal sealed class GeneradorPdfFichaQuestPdf : IGeneradorPdfFicha
{
    private const int CifrasPorFila = 4;

    private readonly IReloj _reloj;

    public GeneradorPdfFichaQuestPdf(IReloj reloj) => _reloj = reloj;

    public byte[] Generar(FichaPdf datos, EmpresaDto emisor)
    {
        ArgumentNullException.ThrowIfNull(datos);
        ArgumentNullException.ThrowIfNull(emisor);

        var color = PlantillaImpreso.ColorMarca(emisor);
        return Documento(emisor, datos.Titulo, datos.Subtitulo, col => Cuerpo(col, datos, color)).GeneratePdf();
    }

    public byte[] GenerarLibro(LibroFichasPdf libro, EmpresaDto emisor)
    {
        ArgumentNullException.ThrowIfNull(libro);
        ArgumentNullException.ThrowIfNull(emisor);

        var color = PlantillaImpreso.ColorMarca(emisor);
        return Documento(emisor, libro.Titulo, libro.Subtitulo, col =>
        {
            if (libro.Fichas.Count == 0)
            {
                col.Item().Text(string.IsNullOrWhiteSpace(libro.SinDatos) ? "No hay nada que imprimir." : libro.SinDatos).FontColor(Colors.Grey.Darken1);
                return;
            }

            for (var i = 0; i < libro.Fichas.Count; i++)
            {
                var ficha = libro.Fichas[i];
                if (i > 0)
                {
                    if (libro.UnaPorPagina)
                    {
                        col.Item().PageBreak();
                    }
                    else
                    {
                        col.Item().PaddingVertical(4).LineHorizontal(0.8f).LineColor(Colors.Grey.Lighten1);
                    }
                }

                // La banda con el nombre no se queda sola al pie de una página: va con lo que la sigue.
                col.Item().ShowEntire().BorderBottom(1.2f).BorderColor(color).PaddingBottom(3).Row(fila =>
                {
                    fila.RelativeItem().Text(ficha.Titulo).Bold().FontSize(11.5f).FontColor(color);
                    if (!string.IsNullOrWhiteSpace(ficha.Subtitulo))
                    {
                        fila.AutoItem().AlignBottom().Text(ficha.Subtitulo).FontSize(8.5f).SemiBold();
                    }
                });

                Cuerpo(col, ficha, color);
            }
        }).GeneratePdf();
    }

    /// <summary>Página A4 vertical con la cabecera de la empresa y el título, el contenido indicado y el pie numerado.</summary>
    private Document Documento(EmpresaDto emisor, string titulo, string? subtitulo, Action<ColumnDescriptor> contenido) =>
        Document.Create(contenedor =>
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
                        col.Item().AlignRight().Text(titulo).Bold().FontSize(14).FontColor(color);
                        if (!string.IsNullOrWhiteSpace(subtitulo))
                        {
                            col.Item().AlignRight().Text(subtitulo).FontSize(9.5f).SemiBold();
                        }

                        col.Item().AlignRight().Text(string.Create(CultureInfo.InvariantCulture, $"Generado: {_reloj.Ahora:dd/MM/yyyy HH:mm}")).FontSize(8).FontColor(Colors.Grey.Darken1);
                    });
                });

                pagina.Content().PaddingVertical(12).Column(col =>
                {
                    col.Spacing(10);
                    contenido(col);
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

    /// <summary>El cuerpo de una ficha: datos de cabecera, avisos, cifras destacadas y secciones.</summary>
    private static void Cuerpo(ColumnDescriptor col, FichaPdf datos, Color color)
    {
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

        if (!string.IsNullOrWhiteSpace(datos.Texto))
        {
            col.Item().Column(texto =>
            {
                texto.Item().PaddingBottom(3).Text("Observaciones").Bold().FontSize(10).FontColor(color);
                texto.Item().Text(datos.Texto);
            });
        }

        if (datos.Firmas is { Count: > 0 } firmas)
        {
            col.Item().PaddingTop(10).ShowEntire().Row(fila =>
            {
                fila.Spacing(12);
                foreach (var firma in firmas)
                {
                    fila.RelativeItem().Border(1).BorderColor(Colors.Grey.Lighten1).Height(74).Padding(6).Text(firma).FontSize(7.5f).FontColor(Colors.Grey.Darken2);
                }
            });
        }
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
                            def.RelativeColumn(c.Peso ?? (c.Numerica ? 1.1f : 1.8f));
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
