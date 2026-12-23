using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;

namespace AlxorCore.Documentos.Infraestructura;

/// <summary>
/// Genera el PDF de un <b>informe tabular genérico</b> con QuestPDF (A4 apaisado o vertical), con el aspecto común de los
/// impresos. Las columnas numéricas se alinean a la derecha y se pinta una fila de totales si viene.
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
                PlantillaImpreso.Hoja(pagina, 32, 8.5f, apaisada: !datos.Vertical);
                var color = PlantillaImpreso.ColorMarca(emisor);

                pagina.Header().Element(c => PlantillaImpreso.EscribirCabecera(c, emisor, color, new TituloImpreso(datos.Titulo)
                {
                    Notas = PlantillaImpreso.Generado(datos.Subtitulo, _reloj),
                }));

                pagina.Content().PaddingTop(12).Table(tabla =>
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
                            var celda = PlantillaImpreso.CeldaTitulo(encabezado.Cell(), 3);
                            (c.Numerica ? celda.AlignRight() : celda.AlignLeft()).Text(c.Titulo);
                        }
                    });

                    var filas = datos.Filas ?? Array.Empty<IReadOnlyList<string>>();
                    var estilos = datos.Estilos;
                    for (var f = 0; f < filas.Count; f++)
                    {
                        var r = filas[f];
                        var estilo = estilos is not null && f < estilos.Count ? estilos[f] : string.Empty;

                        if (estilo == EstiloFilaInforme.Grupo)
                        {
                            var etiqueta = r.Count > 0 ? (r[0] ?? string.Empty) : string.Empty;
                            tabla.Cell().ColumnSpan((uint)columnas.Count)
                                .BorderBottom(0.75f).BorderColor(PlantillaImpreso.Gris).PaddingTop(8).PaddingBottom(3).PaddingHorizontal(3)
                                .Text(etiqueta).Bold().FontSize(9.5f);
                            continue;
                        }

                        if (estilo == EstiloFilaInforme.Subtotal)
                        {
                            for (var i = 0; i < columnas.Count; i++)
                            {
                                var valor = i < r.Count ? (r[i] ?? string.Empty) : string.Empty;
                                var celda = tabla.Cell().EnsureSpace(AltoFila).PaddingTop(3).PaddingBottom(4).PaddingHorizontal(3);
                                (columnas[i].Numerica ? celda.AlignRight() : celda.AlignLeft()).Text(valor).Bold();
                            }

                            continue;
                        }

                        for (var i = 0; i < columnas.Count; i++)
                        {
                            var valor = i < r.Count ? (r[i] ?? string.Empty) : string.Empty;
                            var celda = tabla.Cell().EnsureSpace(AltoFila).BorderBottom(0.5f).BorderColor(PlantillaImpreso.RayaFina).PaddingVertical(2.5f).PaddingHorizontal(3);
                            (columnas[i].Numerica ? celda.AlignRight() : celda.AlignLeft()).Text(valor);
                        }
                    }

                    if (totales is { Count: > 0 })
                    {
                        for (var i = 0; i < columnas.Count; i++)
                        {
                            var valor = i < totales.Count ? (totales[i] ?? string.Empty) : string.Empty;
                            var celda = tabla.Cell().EnsureSpace(AltoFila).BorderTop(1.2f).BorderColor(color).PaddingVertical(4).PaddingHorizontal(3);
                            (columnas[i].Numerica ? celda.AlignRight() : celda.AlignLeft()).Text(valor).Bold();
                        }
                    }
                });

                pagina.Footer().Element(c => PlantillaImpreso.EscribirPie(c, emisor));
            });
        });

        return documento.GeneratePdf();
    }
}
