using AlxorCore.Documentos.Aplicacion;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;

namespace AlxorCore.Documentos.Infraestructura;

/// <summary>
/// Genera las hojas de etiquetas con QuestPDF: A4 sin márgenes de página y cada etiqueta en su hueco exacto de
/// la hoja adhesiva (márgenes y separaciones del formato, en milímetros). Las posiciones anteriores a la inicial
/// quedan en blanco. El texto va centrado en vertical, con la primera línea en negrita, y se reduce si no cabe.
/// </summary>
internal sealed class GeneradorPdfEtiquetasQuestPdf : IGeneradorPdfEtiquetas
{
    // Margen interior de cada etiqueta: la impresora no llega al borde y el texto no debe rozar el corte.
    private const float MargenInteriorHorizontal = 4f;
    private const float MargenInteriorVertical = 2.5f;

    // Holgura que se quita a cada etiqueta y se suma a la separación: las posiciones no cambian, pero una hoja que
    // ocupa justo el A4 (3 × 70 mm = 210 mm) ya no se pasa por el redondeo de milímetros a puntos.
    private const float Holgura = 0.05f;

    public byte[] Generar(HojasEtiquetasPdf hojas)
    {
        ArgumentNullException.ThrowIfNull(hojas);

        var formato = hojas.Formato;
        // Huecos de todas las hojas: los primeros, vacíos hasta la posición inicial.
        var huecos = Enumerable.Repeat<IReadOnlyList<string>?>(null, hojas.Posicion - 1).Concat(hojas.Etiquetas).ToList();
        var porHoja = formato.PorHoja;
        var paginas = Math.Max(1, (int)Math.Ceiling(huecos.Count / (double)porHoja));
        // Letra a la medida de la etiqueta: más pequeña en las bajas.
        var tamano = formato.Alto < 30f ? 8f : formato.Alto < 50f ? 9f : 10.5f;

        return Document.Create(contenedor =>
        {
            for (var p = 0; p < paginas; p++)
            {
                var desde = p * porHoja;
                contenedor.Page(pagina =>
                {
                    // A4 exacto en milímetros: PageSizes.A4 lo redondea a 595 × 842 puntos y 210 mm son 595,28.
                    pagina.Size(210, 297, Unit.Millimetre);
                    pagina.Margin(0);
                    pagina.DefaultTextStyle(x => PlantillaImpreso.Legible(x).FontSize(tamano).LineHeight(1.15f));
                    pagina.Content()
                        .PaddingTop(formato.MargenSuperior, Unit.Millimetre)
                        .PaddingLeft(formato.MargenIzquierdo, Unit.Millimetre)
                        .Column(columna =>
                        {
                            columna.Spacing(formato.SeparacionVertical + Holgura, Unit.Millimetre);
                            for (var f = 0; f < formato.Filas; f++)
                            {
                                var fila = f;
                                columna.Item().Height(formato.Alto - Holgura, Unit.Millimetre).Row(r =>
                                {
                                    r.Spacing(formato.SeparacionHorizontal + Holgura, Unit.Millimetre);
                                    for (var c = 0; c < formato.Columnas; c++)
                                    {
                                        var indice = desde + (fila * formato.Columnas) + c;
                                        var lineas = indice < huecos.Count ? huecos[indice] : null;
                                        Etiqueta(r.ConstantItem(formato.Ancho - Holgura, Unit.Millimetre), lineas);
                                    }
                                });
                            }
                        });
                });
            }
        }).GeneratePdf();
    }

    private static void Etiqueta(IContainer hueco, IReadOnlyList<string>? lineas)
    {
        if (lineas is null)
        {
            return;
        }

        hueco
            .PaddingHorizontal(MargenInteriorHorizontal, Unit.Millimetre)
            .PaddingVertical(MargenInteriorVertical, Unit.Millimetre)
            .AlignMiddle()
            .ScaleToFit()
            .Column(col =>
            {
                var primera = true;
                foreach (var linea in lineas.Where(l => !string.IsNullOrWhiteSpace(l)))
                {
                    var texto = col.Item().Text(linea.Trim()).ClampLines(2);
                    if (primera)
                    {
                        texto.Bold();
                        primera = false;
                    }
                }
            });
    }
}
