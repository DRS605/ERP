using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace AlxorCore.Documentos.Infraestructura;

/// <summary>Dibuja un parte (el cierre de una caja) con QuestPDF: en A4 con el aspecto común de los impresos, o en el papel de 80 mm del mostrador.</summary>
internal sealed class GeneradorParteQuestPdf : IGeneradorParte
{
    public byte[] Pdf(ParteImpreso parte, EmpresaDto emisor, bool enRollo)
    {
        ArgumentNullException.ThrowIfNull(parte);
        ArgumentNullException.ThrowIfNull(emisor);
        return (enRollo ? Rollo(parte, emisor) : Hoja(parte, emisor)).GeneratePdf();
    }

    public string EnRollo(ParteImpreso parte, EmpresaDto emisor)
    {
        ArgumentNullException.ThrowIfNull(parte);
        ArgumentNullException.ThrowIfNull(emisor);
        return GeneradorPdfFacturaQuestPdf.ConMedidas(Rollo(parte, emisor).GenerateSvg().First());
    }

    private static Document Hoja(ParteImpreso parte, EmpresaDto emisor) => Document.Create(contenedor => contenedor.Page(pagina =>
    {
        PlantillaImpreso.Hoja(pagina, letra: 9);
        var color = PlantillaImpreso.ColorMarca(emisor);
        pagina.Header().Element(c => PlantillaImpreso.EscribirCabecera(c, emisor, color, new TituloImpreso(parte.Titulo, parte.Numero)));
        pagina.Content().PaddingTop(12).Column(col =>
        {
            col.Spacing(12);
            PlantillaImpreso.EscribirDatos(col, color, parte.Datos.Select(d => (d.Que, (string?)d.Valor)));
            foreach (var bloque in parte.Bloques)
            {
                col.Item().EnsureSpace(60).Column(suyo =>
                {
                    suyo.Item().PaddingBottom(3).Text(bloque.Titulo).Bold().FontSize(10);
                    suyo.Item().Table(tabla => Tabla(tabla, bloque, ancho: 85, 9, enRollo: false));
                });
            }
        });
        pagina.Footer().Element(c => PlantillaImpreso.EscribirPie(c, emisor));
    }));

    private static Document Rollo(ParteImpreso parte, EmpresaDto emisor) => Document.Create(contenedor => contenedor.Page(pagina =>
    {
        pagina.ContinuousSize(72, Unit.Millimetre);
        pagina.Margin(6, Unit.Millimetre);
        // En negro y sin grises: es para una impresora térmica.
        pagina.DefaultTextStyle(x => PlantillaImpreso.Legible(x).FontSize(8).FontColor(Colors.Black));
        pagina.Content().Column(col =>
        {
            col.Spacing(2);
            col.Item().Text(t =>
            {
                t.AlignCenter();
                t.Span(emisor.RazonSocial).Bold().FontSize(9);
            });
            col.Item().Text(t =>
            {
                t.AlignCenter();
                t.Span($"{parte.Titulo} {parte.Numero}").Bold().FontSize(11);
            });
            foreach (var (que, valor) in parte.Datos)
            {
                col.Item().Row(f =>
                {
                    f.ConstantItem(58).Text(que).FontSize(7.5f);
                    f.RelativeItem().AlignRight().Text(valor).FontSize(7.5f);
                });
            }

            foreach (var bloque in parte.Bloques.Where(b => !b.SoloEnHoja))
            {
                col.Item().PaddingTop(4).PaddingBottom(1).LineHorizontal(0.5f).LineColor(Colors.Black);
                col.Item().Text(bloque.Titulo).Bold().FontSize(8.5f);
                col.Item().Table(tabla => Tabla(tabla, bloque, ancho: bloque.Columnas.Count > 3 ? 38 : 48, 7.5f, enRollo: true));
            }

            col.Item().PaddingTop(4).LineHorizontal(0.5f).LineColor(Colors.Black);
            col.Item().PaddingTop(28).Text("Firma").FontSize(7);
        });
    }));

    private static void Tabla(TableDescriptor tabla, BloqueParte bloque, float ancho, float letra, bool enRollo)
    {
        tabla.ColumnsDefinition(def =>
        {
            def.RelativeColumn();
            for (var i = 1; i < bloque.Columnas.Count; i++)
            {
                def.ConstantColumn(ancho);
            }
        });
        if (bloque.Columnas.Any(c => c.Length > 0))
        {
            // En el papel de 80 mm no hay páginas en las que repetirla.
            foreach (var (columna, i) in bloque.Columnas.Select((c, i) => (c, i)))
            {
                var celda = enRollo ? tabla.Cell().PaddingVertical(0.5f) : PlantillaImpreso.CeldaTitulo(tabla.Cell(), 3);
                (i == 0 ? celda : celda.AlignRight()).Text(columna).FontSize(enRollo ? 6.5f : 8);
            }
        }

        foreach (var fila in bloque.Filas)
        {
            for (var i = 0; i < bloque.Columnas.Count; i++)
            {
                var celda = enRollo ? tabla.Cell().PaddingVertical(0.8f) : tabla.Cell().BorderBottom(0.5f).BorderColor(PlantillaImpreso.RayaFina).PaddingVertical(2.5f).PaddingHorizontal(3);
                var texto = (i == 0 ? celda : celda.AlignRight()).Text(i < fila.Celdas.Count ? fila.Celdas[i] : string.Empty).FontSize(letra);
                if (fila.Destacada)
                {
                    texto.Bold();
                }
            }
        }
    }
}
