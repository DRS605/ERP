using AlxorCore.Recepcion.Aplicacion.Lectura;
using Microsoft.Extensions.Logging;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Actions;
using UglyToad.PdfPig.Content;

namespace AlxorCore.Recepcion.Infraestructura;

/// <summary>Extrae el texto de un PDF con PdfPig: sus palabras, juntas en líneas y en trozos por su posición.</summary>
internal sealed class LectorPdf : ILectorPdf
{
    /// <summary>Una factura con más páginas lleva sus totales al final: se leen las primeras y las últimas.</summary>
    private const int MaximoPaginas = 40;

    private const int MaximoAdjunto = 5 * 1024 * 1024;

    private readonly ILogger<LectorPdf> _log;

    public LectorPdf(ILogger<LectorPdf> log) => _log = log;

    public DocumentoPdf? Leer(byte[] contenido)
    {
        ArgumentNullException.ThrowIfNull(contenido);
#pragma warning disable CA1031 // Un PDF dañado o fuera de la norma puede fallar de muchas formas: se recibe igual, sin leer.
        try
        {
            using var pdf = PdfDocument.Open(contenido, new ParsingOptions { UseLenientParsing = true, SkipMissingFonts = true });
            var lineas = new List<LineaPdf>();
            var enlaces = new List<string>();
            var paginas = pdf.NumberOfPages <= MaximoPaginas ? Enumerable.Range(1, pdf.NumberOfPages) : Enumerable.Range(1, MaximoPaginas - 5).Concat(Enumerable.Range(pdf.NumberOfPages - 4, 5));
            foreach (var n in paginas)
            {
                var pagina = pdf.GetPage(n);
                lineas.AddRange(Lineas(pagina));
                enlaces.AddRange(Enlaces(pagina));
            }

            var xml = pdf.Advanced.TryGetEmbeddedFiles(out var dentro)
                ? dentro.Where(f => f.Name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)).Select(f => f.Memory).Where(b => b.Length <= MaximoAdjunto).Select(b => b.ToArray()).ToList() : [];
            return new DocumentoPdf(lineas, enlaces, xml);
        }
        catch (Exception ex)
        {
            _log.LogInformation(ex, "No se ha podido leer el texto de un PDF recibido.");
            return null;
        }
#pragma warning restore CA1031
    }

    private static IEnumerable<string> Enlaces(Page pagina)
    {
        foreach (var anotacion in pagina.GetAnnotations())
        {
            if (anotacion.Action is UriAction { Uri: { Length: > 0 } direccion })
            {
                yield return direccion;
            }
        }
    }

    /// <summary>Las palabras a la misma altura son una línea; en ella, las separadas por más de lo que ocupa un espacio ancho son trozos distintos.</summary>
    private static IEnumerable<LineaPdf> Lineas(Page pagina)
    {
        var palabras = pagina.GetWords().Where(p => !string.IsNullOrWhiteSpace(p.Text)).OrderByDescending(p => p.BoundingBox.Bottom).ToList();
        var linea = new List<Word>();
        foreach (var palabra in palabras)
        {
            // Compara con la primera de la línea: una palabra con «g» o «p» baja un poco más que las demás.
            if (linea.Count > 0 && linea[0].Letters[0].StartBaseLine.Y - palabra.Letters[0].StartBaseLine.Y > Math.Max(2d, Alto(palabra) * 0.5))
            {
                yield return Linea(linea);
                linea = [];
            }

            linea.Add(palabra);
        }

        if (linea.Count > 0)
        {
            yield return Linea(linea);
        }
    }

    private static double Alto(Word p) => Math.Max(1d, p.Letters.Max(l => l.PointSize));

    private static LineaPdf Linea(List<Word> palabras)
    {
        var trozos = new List<TrozoPdf>();
        foreach (var p in palabras.OrderBy(p => p.BoundingBox.Left))
        {
            var (izquierda, derecha) = (p.BoundingBox.Left, p.BoundingBox.Right);
            if (trozos.Count > 0 && izquierda - trozos[^1].Derecha < Alto(p) * 0.7)
            {
                trozos[^1] = new TrozoPdf($"{trozos[^1].Texto} {p.Text}", trozos[^1].Izquierda, Math.Max(trozos[^1].Derecha, derecha));
            }
            else
            {
                trozos.Add(new TrozoPdf(p.Text, izquierda, derecha));
            }
        }

        return new LineaPdf(trozos);
    }
}
