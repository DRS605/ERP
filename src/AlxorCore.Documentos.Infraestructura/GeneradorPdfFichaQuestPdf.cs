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
        return Documento(emisor, datos.Titulo, datos.Subtitulo, col => Cuerpo(col, datos, color), datos.Idioma).GeneratePdf();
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
                col.Item().Text(string.IsNullOrWhiteSpace(libro.SinDatos) ? "Sin datos que imprimir." : libro.SinDatos).FontColor(PlantillaImpreso.Gris);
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
                        col.Item().PaddingVertical(4).LineHorizontal(0.75f).LineColor(PlantillaImpreso.Raya);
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
    private Document Documento(EmpresaDto emisor, string titulo, string? subtitulo, Action<ColumnDescriptor> contenido, string? idioma = null) =>
        Document.Create(contenedor =>
        {
            contenedor.Page(pagina =>
            {
                PlantillaImpreso.Hoja(pagina, 34, 8.5f);
                pagina.Header().Element(c => PlantillaImpreso.EscribirCabecera(c, emisor, PlantillaImpreso.ColorMarca(emisor), new TituloImpreso(titulo)
                {
                    Notas = idioma is null ? PlantillaImpreso.Generado(subtitulo, _reloj) : string.IsNullOrWhiteSpace(subtitulo) ? [] : [subtitulo],
                }, textos: TextosImpreso.De(idioma)));

                pagina.Content().PaddingTop(12).Column(col =>
                {
                    col.Spacing(10);
                    contenido(col);
                });

                pagina.Footer().Element(c => PlantillaImpreso.EscribirPie(c, emisor, textos: TextosImpreso.De(idioma)));
            });
        });

    /// <summary>El cuerpo de una ficha: datos de cabecera, avisos, cifras destacadas y secciones.</summary>
    private static void Cuerpo(ColumnDescriptor col, FichaPdf datos, Color color)
    {
        if (datos.Datos.Count > 0)
        {
            col.Item().BorderTop(1.2f).BorderColor(color).PaddingTop(6).Table(tabla =>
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
                    tabla.Cell().PaddingVertical(1.5f).Text(d.Etiqueta).FontColor(PlantillaImpreso.Gris);
                    tabla.Cell().PaddingVertical(1.5f).PaddingRight(8).Text(d.Valor).SemiBold();
                }
            });
        }

        foreach (var aviso in datos.Avisos ?? [])
        {
            var tono = ColorTono(aviso.Tono, color);
            col.Item().BorderLeft(2.5f).BorderColor(tono).PaddingVertical(2).PaddingLeft(8)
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
                    var tono = ColorTono(c.Tono, PlantillaImpreso.Tinta);
                    fila.RelativeItem().Border(0.75f).BorderColor(c.Tono == TonoFichaPdf.Normal ? PlantillaImpreso.Raya : tono)
                        .Padding(6).Column(caja =>
                        {
                            caja.Item().Text(c.Etiqueta).FontSize(7.5f).FontColor(PlantillaImpreso.Gris);
                            caja.Item().Text(c.Valor).Bold().FontSize(12).FontColor(tono);
                            if (!string.IsNullOrWhiteSpace(c.Nota))
                            {
                                caja.Item().Text(c.Nota).FontSize(7.5f).FontColor(PlantillaImpreso.Gris);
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
                texto.Item().PaddingBottom(3).Text("Observaciones").Bold().FontSize(10);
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
                    fila.RelativeItem().Border(0.75f).BorderColor(PlantillaImpreso.Raya).Height(74).Padding(6).Text(firma).FontSize(7.5f).FontColor(PlantillaImpreso.Gris);
                }
            });
        }
    }

    private static void Seccion(IContainer contenedor, FichaPdfSeccion s, Color color)
    {
        contenedor.Column(col =>
        {
            col.Item().PaddingBottom(4).Text(s.Titulo).Bold().FontSize(10);
            var filas = s.Filas ?? [];
            if (filas.Count == 0)
            {
                col.Item().Text(string.IsNullOrWhiteSpace(s.SinDatos) ? "Sin importes pendientes." : s.SinDatos).FontColor(PlantillaImpreso.Gris);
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
                            var celda = PlantillaImpreso.CeldaTitulo(encabezado.Cell(), 3);
                            (c.Numerica ? celda.AlignRight() : celda.AlignLeft()).Text(c.Titulo).FontSize(8);
                        }
                    });

                    for (var f = 0; f < filas.Count; f++)
                    {
                        var r = filas[f];
                        for (var i = 0; i < s.Columnas.Count; i++)
                        {
                            var valor = i < r.Count ? (r[i] ?? string.Empty) : string.Empty;
                            var celda = tabla.Cell().BorderBottom(0.5f).BorderColor(PlantillaImpreso.RayaFina).PaddingVertical(2.5f).PaddingHorizontal(3);
                            (s.Columnas[i].Numerica ? celda.AlignRight() : celda.AlignLeft()).Text(valor);
                        }
                    }

                    if (s.Totales is { Count: > 0 } totales)
                    {
                        for (var i = 0; i < s.Columnas.Count; i++)
                        {
                            var valor = i < totales.Count ? (totales[i] ?? string.Empty) : string.Empty;
                            var celda = tabla.Cell().BorderTop(1).BorderColor(color).PaddingVertical(3).PaddingHorizontal(3);
                            (s.Columnas[i].Numerica ? celda.AlignRight() : celda.AlignLeft()).Text(valor).Bold();
                        }
                    }
                });
            }

            if (!string.IsNullOrWhiteSpace(s.Nota))
            {
                col.Item().PaddingTop(2).Text(s.Nota).FontSize(7.5f).FontColor(PlantillaImpreso.Gris);
            }
        });
    }

    private static Color ColorTono(string? tono, Color porDefecto) => tono switch
    {
        TonoFichaPdf.Bien => Colors.Green.Darken3,
        TonoFichaPdf.Aviso => Colors.Orange.Darken3,
        TonoFichaPdf.Alerta => PlantillaImpreso.Rojo,
        _ => porDefecto,
    };
}
