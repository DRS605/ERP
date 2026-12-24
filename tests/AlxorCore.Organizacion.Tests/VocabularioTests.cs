using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Organizacion.Tests;

/// <summary>
/// Los mensajes, avisos, informes e impresos usan términos de gestión. Los títulos son nombres («Destino», «Pendiente»), no preguntas ni
/// frases («A dónde va», «Lo que falta»), y los avisos dicen qué ocurre y qué hacer. Es la misma lista que la de las pantallas
/// (<c>frontend/src/vocabulario.test.ts</c>).
/// </summary>
public partial class VocabularioTests
{
    [GeneratedRegex("""
        ^(A\ quién|A\ dónde|De\ dónde|Dónde|Quién|Qué|Cuánto|Cuánta|Cuántos|Cuántas|Cuándo|Cómo|Por\ qué|Para\ qué|Con\ qué|Desde\ cuándo)\b[^¿?]*$
        |^(Lo|Los|Las)\ que\b
        |\b[Cc]argos?\ (y|o)\ abonos?\b
        |\b([Aa]ún|[Tt]odavía)\ no\ (hay|tiene|se\ ha|has)\b
        |\ba\ mano\b
        |(^|[.:;,]\ )([Ee]lige|[Ee]scribe|[Pp]on|[Pp]onlo|[Pp]onla|[Hh]az|[Qq]uítalo|[Qq]uítala)\b
        |\b[Ss]e\ les?\ (paga|pagan|debe|deben|compra|vende|factura|manda|dice)\b
        |\b(cajón|no\ lo\ ven?|al\ revés|está\ bien\ copiado|no\ cuadran?)\b
        """, RegexOptions.IgnorePatternWhitespace)]
    private static partial Regex Retirado();

    [GeneratedRegex(@"""((?:[^""\\]|\\.)*)""")]
    private static partial Regex Cadena();

    [Fact]
    public void Los_textos_del_servidor_usan_terminos_de_gestion()
    {
        var src = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(EsteFichero())!, "..", "..", "src"));
        Directory.Exists(src).Should().BeTrue();
        var separador = Path.DirectorySeparatorChar;
        var malos = Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories)
            .Where(f => !new[] { "obj", "bin", "Migraciones" }.Any(d => f.Contains($"{separador}{d}{separador}", StringComparison.Ordinal)))
            .SelectMany(f => Textos(File.ReadAllLines(f)).Select(x => (Donde: $"{Path.GetRelativePath(src, f)}:{x.Linea}", x.Texto)))
            .Where(x => Retirado().IsMatch(x.Texto))
            .Select(x => $"{x.Donde} {x.Texto}")
            .ToList();
        malos.Should().BeEmpty();
    }

    /// <summary>Las cadenas del código, sin comentarios ni las descripciones de la documentación de la API.</summary>
    private static IEnumerable<(int Linea, string Texto)> Textos(string[] lineas)
    {
        for (var i = 0; i < lineas.Length; i++)
        {
            var linea = lineas[i].TrimStart();
            if (linea.StartsWith("//", StringComparison.Ordinal) || EsDescripcion(linea) || (i > 0 && EsDescripcion(lineas[i - 1]) && lineas[i - 1].TrimEnd().EndsWith('(')))
            {
                continue;
            }

            foreach (Match m in Cadena().Matches(linea))
            {
                yield return (i + 1, m.Groups[1].Value);
            }
        }
    }

    private static bool EsDescripcion(string linea) =>
        linea.Contains("WithSummary(", StringComparison.Ordinal) || linea.Contains("WithDescription(", StringComparison.Ordinal);

    private static string EsteFichero([CallerFilePath] string ruta = "") => ruta;
}
