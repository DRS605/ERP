using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace AlxorCore.Documentos.Infraestructura;

/// <summary>
/// Genera el catálogo con QuestPDF: en fichas de dos en dos o de tres en tres, o uno por línea, con la foto, los datos y el precio, los
/// colores y el pie de la empresa y, si se quiere, una portada.
/// </summary>
internal sealed class GeneradorPdfCatalogoQuestPdf : IGeneradorPdfCatalogo
{
    private const float Margen = 32f;
    private const float Separacion = 10f;

    public byte[] Generar(CatalogoPdf catalogo, EmpresaDto emisor)
    {
        ArgumentNullException.ThrowIfNull(catalogo);
        ArgumentNullException.ThrowIfNull(emisor);
        var color = PlantillaImpreso.ColorMarca(emisor);
        return Document.Create(contenedor =>
        {
            if (catalogo.Portada)
            {
                contenedor.Page(pagina => Portada(pagina, catalogo, emisor, color));
            }

            // Cada familia, en su página si se pide; si no, seguidas en la misma.
            var tandas = catalogo.PaginaPorGrupo ? catalogo.Grupos.Select(g => (IReadOnlyList<GrupoCatalogoPdf>)[g]).ToList() : [catalogo.Grupos];
            foreach (var grupos in tandas)
            {
                contenedor.Page(pagina =>
                {
                    pagina.Size(PageSizes.A4);
                    pagina.Margin(Margen);
                    pagina.DefaultTextStyle(x => PlantillaImpreso.Legible(x).FontSize(9f));
                    pagina.Header().PaddingBottom(10).BorderBottom(1.2f).BorderColor(color).PaddingBottom(5).Row(fila =>
                    {
                        fila.RelativeItem().AlignBottom().Column(c =>
                        {
                            c.Item().Text(catalogo.Titulo).Bold().FontSize(13).FontColor(color);
                            if (!string.IsNullOrWhiteSpace(catalogo.Subtitulo))
                            {
                                c.Item().Text(catalogo.Subtitulo).FontSize(8).FontColor(Colors.Grey.Darken1);
                            }
                        });
                        if (emisor.LogoPng is { Length: > 0 } logo)
                        {
                            fila.ConstantItem(120).Height(30).AlignRight().Image(logo).FitArea();
                        }
                        else
                        {
                            fila.AutoItem().AlignBottom().Text(emisor.RazonSocial).SemiBold().FontSize(10);
                        }
                    });
                    pagina.Content().Column(col =>
                    {
                        col.Spacing(Separacion);
                        foreach (var g in grupos)
                        {
                            Grupo(col, g, catalogo.Formato, color);
                        }
                    });
                    pagina.Footer().PaddingTop(6).Row(fila =>
                    {
                        fila.RelativeItem().Text(t =>
                        {
                            t.DefaultTextStyle(x => x.FontSize(7.5f));
                            PlantillaImpreso.EscribirPie(t, emisor);
                        });
                        fila.ConstantItem(60).AlignRight().Text(t =>
                        {
                            t.DefaultTextStyle(x => x.FontSize(8).FontColor(Colors.Grey.Darken1));
                            t.CurrentPageNumber();
                        });
                    });
                });
            }
        }).GeneratePdf();
    }

    private static void Portada(PageDescriptor pagina, CatalogoPdf catalogo, EmpresaDto emisor, Color color)
    {
        pagina.Size(PageSizes.A4);
        pagina.Margin(0);
        pagina.DefaultTextStyle(x => PlantillaImpreso.Legible(x).FontSize(11f));
        pagina.Content().Column(col =>
        {
            col.Item().Height(26).Background(color);
            col.Item().PaddingHorizontal(60).PaddingTop(150).Column(c =>
            {
                if (emisor.LogoPng is { Length: > 0 } logo)
                {
                    c.Item().Height(110).AlignLeft().Image(logo).FitArea();
                }
                else
                {
                    c.Item().Text(emisor.RazonSocial).SemiBold().FontSize(20);
                }

                c.Item().PaddingTop(60).Text(catalogo.Titulo).Bold().FontSize(40).FontColor(color).LineHeight(1.05f);
                if (!string.IsNullOrWhiteSpace(catalogo.Subtitulo))
                {
                    c.Item().PaddingTop(12).Text(catalogo.Subtitulo).FontSize(13).FontColor(Colors.Grey.Darken2);
                }

                var familias = catalogo.Grupos.Where(g => g.Nombre.Length > 0).Select(g => g.Nombre).ToList();
                if (familias.Count > 1)
                {
                    // El índice, mientras quepa en la portada.
                    c.Item().PaddingTop(40).Column(i =>
                    {
                        i.Spacing(3);
                        foreach (var nombre in familias.Take(14))
                        {
                            i.Item().Text(nombre).FontSize(11).FontColor(Colors.Grey.Darken2);
                        }

                        if (familias.Count > 14)
                        {
                            i.Item().Text($"y {familias.Count - 14} familias más").FontSize(11).FontColor(Colors.Grey.Darken1);
                        }
                    });
                }
            });
        });
        pagina.Footer().PaddingHorizontal(60).PaddingBottom(50).Column(c =>
        {
            c.Item().Text(emisor.RazonSocial).SemiBold();
            foreach (var linea in new[] { PlantillaImpreso.LineaDireccion(emisor), PlantillaImpreso.LineaContacto(emisor) }.OfType<string>())
            {
                c.Item().Text(linea).FontSize(10).FontColor(Colors.Grey.Darken1);
            }
        });
    }

    private static void Grupo(ColumnDescriptor col, GrupoCatalogoPdf g, FormatoCatalogo formato, Color color)
    {
        var columnas = formato switch { FormatoCatalogo.DosColumnas => 2, FormatoCatalogo.TresColumnas => 3, _ => 1 };
        var filas = g.Articulos.Chunk(columnas).ToList();
        for (var i = 0; i < filas.Count; i++)
        {
            // El nombre de la familia va con sus primeros artículos: nunca solo al pie de una página.
            var (articulos, conTitulo) = (filas[i], i == 0 && g.Nombre.Length > 0);
            col.Item().ShowEntire().Column(fila =>
            {
                if (conTitulo)
                {
                    fila.Item().PaddingBottom(8).Background(color).PaddingVertical(4).PaddingHorizontal(8).Text(g.Nombre).Bold().FontSize(11).FontColor(Colors.White);
                }

                if (columnas == 1)
                {
                    Linea(fila.Item(), articulos[0], color);
                    return;
                }

                fila.Item().Row(r =>
                {
                    r.Spacing(Separacion);
                    for (var c = 0; c < columnas; c++)
                    {
                        var hueco = r.RelativeItem();
                        if (c < articulos.Length)
                        {
                            Ficha(hueco, articulos[c], columnas == 2 ? 150f : 105f, color);
                        }
                    }
                });
            });
        }
    }

    private static void Ficha(IContainer hueco, ArticuloCatalogoPdf a, float altoFoto, Color color) =>
        hueco.Border(0.7f).BorderColor(Colors.Grey.Lighten1).Padding(8).Column(col =>
        {
            Foto(col.Item().Height(altoFoto), a.Foto);
            col.Item().PaddingTop(6).Element(c => Textos(c, a, 10.5f));
            Precios(col.Item().PaddingTop(5).AlignRight(), a, color, 15f);
            Barras(col.Item(), a.Barras);
        });

    private static void Linea(IContainer hueco, ArticuloCatalogoPdf a, Color color) =>
        hueco.BorderBottom(0.7f).BorderColor(Colors.Grey.Lighten1).PaddingBottom(8).Row(fila =>
        {
            fila.Spacing(12);
            Foto(fila.ConstantItem(78).Height(64), a.Foto);
            fila.RelativeItem().Element(c => Textos(c, a, 10.5f));
            fila.ConstantItem(150).Column(col =>
            {
                Precios(col.Item().AlignRight(), a, color, 13f);
                Barras(col.Item(), a.Barras);
            });
        });

    // Sin foto queda el hueco: las fichas de la fila siguen alineadas.
    private static void Foto(IContainer hueco, byte[]? foto)
    {
        if (foto is { Length: > 0 })
        {
            hueco.AlignCenter().AlignMiddle().Image(foto).FitArea();
        }
        else
        {
            hueco.Background(Colors.Grey.Lighten4);
        }
    }

    private static void Textos(IContainer hueco, ArticuloCatalogoPdf a, float letra) =>
        hueco.Column(col =>
        {
            col.Spacing(1.5f);
            if (a.Marca is { Length: > 0 } marca)
            {
                col.Item().Text(marca).FontSize(8).FontColor(Colors.Grey.Darken1);
            }

            col.Item().Text(a.Nombre).SemiBold().FontSize(letra);
            if (a.Codigo is { Length: > 0 } codigo)
            {
                col.Item().Text(codigo).FontSize(8).FontColor(Colors.Grey.Darken2);
            }

            if (a.Descripcion is { Length: > 0 } descripcion)
            {
                col.Item().PaddingTop(2).Text(descripcion).FontSize(8.5f).ClampLines(4);
            }

            foreach (var dato in a.Datos)
            {
                col.Item().Text(dato).FontSize(8).FontColor(Colors.Grey.Darken2);
            }
        });

    private static void Precios(IContainer hueco, ArticuloCatalogoPdf a, Color color, float letra)
    {
        if (a.Precios.Count == 0)
        {
            return;
        }

        hueco.Column(col =>
        {
            for (var i = 0; i < a.Precios.Count; i++)
            {
                var (p, grande) = (a.Precios[i], i == 0);
                col.Item().AlignRight().Text(t =>
                {
                    if (p.Desde is { Length: > 0 } desde)
                    {
                        t.Span(desde + "  ").FontSize(8).FontColor(Colors.Grey.Darken2);
                    }

                    var precio = t.Span(p.Precio).Bold().FontSize(grande ? letra : 10f);
                    if (grande)
                    {
                        precio.FontColor(color);
                    }

                    if (p.Por is { Length: > 0 } por)
                    {
                        t.Span(" " + por).FontSize(8).FontColor(Colors.Grey.Darken2);
                    }
                });
            }

            if (a.Oferta is { Length: > 0 } oferta)
            {
                col.Item().AlignRight().Text(oferta).FontSize(8).SemiBold().FontColor(color);
            }
        });
    }

    private static void Barras(IContainer hueco, CodigoDeBarrasPdf? codigo)
    {
        if (codigo is not null)
        {
            hueco.PaddingTop(6).AlignCenter().Column(col => EtiquetaDeArticulo.PintarBarras(col, codigo, 50f, 9f, 7f));
        }
    }
}
