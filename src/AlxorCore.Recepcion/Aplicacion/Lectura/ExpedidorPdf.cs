using System.Text.RegularExpressions;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Recepcion.Dominio;

namespace AlxorCore.Recepcion.Aplicacion.Lectura;

/// <summary>
/// El nombre y el domicilio de quien expide una factura en PDF: los que están junto a su NIF. El nombre se reconoce por su forma jurídica («… SL», «… S.A.», «… Coop. V.»); el de una persona física no se
/// distingue de cualquier otro texto y no se propone.
/// </summary>
internal static partial class ExpedidorPdf
{
    /// <summary>A cuántas líneas de su NIF puede estar.</summary>
    private const int Alcance = 8;

    private static readonly string[] Destinatarios = ["cliente", "destinatario", "facturar a", "factura a", "enviar a", "a la atencion", "bill to", "ship to", "customer"];

    /// <param name="nif">El de quien la expide, compactado y sin «ES».</param>
    /// <param name="propio">El de la empresa que la recibe: lo que está más cerca de él es suyo.</param>
    public static (string? Nombre, DomicilioLeido? Domicilio) Leer(IReadOnlyList<LineaPdf> lineas, string? nif, string? propio)
    {
        var trozos = lineas.SelectMany((l, i) => l.Trozos.Select(t => (Linea: i, Trozo: t))).ToList();
        if (nif is null || Donde(nif) is not { } suyo)
        {
            return (null, null);
        }

        var nuestro = propio is null ? null : Donde(propio);
        var nombre = trozos.Select(t => (t.Linea, t.Trozo, Nombre: NombreEn(t.Trozo.Texto))).Where(t => t.Nombre is not null && EsSuyo(t.Linea, t.Trozo)).OrderBy(t => Lejos(t.Linea, t.Trozo, suyo)).Select(t => t.Nombre).FirstOrDefault();
        if (nombre is null)
        {
            return (null, null);
        }

        var cerca = trozos.Where(t => EsSuyo(t.Linea, t.Trozo) && EnColumna(t.Trozo, suyo.Trozo)).ToList();
        var localidad = cerca.Select(t => (t.Linea, t.Trozo, Es: Localidad().Match(t.Trozo.Texto))).FirstOrDefault(t => t.Es.Success);
        var calle = localidad.Trozo is null ? null : Calle(localidad.Es.Index > 0 ? localidad.Trozo.Texto[..localidad.Es.Index] : cerca.LastOrDefault(t => t.Linea < localidad.Linea).Trozo?.Texto);
        var correo = cerca.Select(t => Correo().Match(t.Trozo.Texto)).FirstOrDefault(m => m.Success)?.Value;
        var telefono = cerca.Select(t => Telefono().Match(t.Trozo.Texto)).FirstOrDefault(m => m.Success)?.Groups["n"].Value.Trim();
        return (nombre, localidad.Trozo is null && correo is null && telefono is null ? null
            : new DomicilioLeido(calle, localidad.Trozo is null ? null : localidad.Es.Groups["cp"].Value, localidad.Trozo is null ? null : localidad.Es.Groups["p"].Value.Trim(' ', ',', '.', '-'),
                localidad.Trozo is null || !localidad.Es.Groups["pr"].Success ? null : localidad.Es.Groups["pr"].Value.Trim(), null, correo, telefono));

        (int Linea, TrozoPdf Trozo)? Donde(string buscado) => trozos.Where(t => LectorFacturaPdf.Nifs(t.Trozo.Texto).Contains(buscado, StringComparer.Ordinal)).Select(t => ((int, TrozoPdf)?)t).FirstOrDefault();

        // Junto a su NIF, y más cerca de él que del nuestro.
        bool EsSuyo(int linea, TrozoPdf trozo) =>
            Math.Abs(linea - suyo.Linea) <= Alcance && !EsDeDestinatario(trozo.Texto) && (nuestro is not { } n || Lejos(linea, trozo, suyo) < Lejos(linea, trozo, n));
    }

    private static int Lejos(int linea, TrozoPdf trozo, (int Linea, TrozoPdf Trozo) de) => Math.Abs(linea - de.Linea) + (EnColumna(trozo, de.Trozo) ? 0 : Alcance);

    private static bool EnColumna(TrozoPdf a, TrozoPdf b) => a.Izquierda < b.Derecha && a.Derecha > b.Izquierda;

    private static bool EsDeDestinatario(string texto) => TextoPlano.SinAcentos(texto).TrimStart() is var t && Array.Exists(Destinatarios, d => t.StartsWith(d, StringComparison.OrdinalIgnoreCase));

    private static string? NombreEn(string texto) =>
        ConFormaJuridica().Match(texto) is { Success: true } m && m.Groups["n"].Value.Trim(' ', ',', '-', '·') is { Length: >= 5 and <= 120 } nombre && nombre.Any(char.IsLetter) ? nombre : null;

    /// <summary>La línea de encima de la población, si parece un domicilio: tiene letras y no es el nombre ni el NIF.</summary>
    private static string? Calle(string? texto)
    {
        var limpio = texto?.Trim(' ', ',', '-', '·', '|');
        return limpio is { Length: >= 5 and <= 200 } && limpio.Count(char.IsLetter) >= 3 && NombreEn(limpio) is null && LectorFacturaPdf.Nifs(limpio).Count == 0 && !Correo().IsMatch(limpio) ? limpio : null;
    }

    [GeneratedRegex(@"^(?:(?:proveedor|emisor|expedidor|raz[oó]n social|nombre)\s*:\s*)?(?<n>[\p{L}\d][\p{L}\d\s&.,'’·\-]*?[\s,]+(?:S\.?\s?L\.?\s?(?:U|P|L)?\.?|S\.?\s?A\.?\s?(?:U|T)?\.?|S\.?\s?C\.?\s?P?\.?|C\.\s?B\.?|CB|S\.?\s?Coop\.?(?:\s?(?:V|And|Mad|C)\.?)?|Coop\.?\s?V\.?|GmbH|S\.?\s?A\.?\s?R\.?\s?L\.?|S\.?\s?A\.?\s?S\.?|Lda\.?|Ltd\.?|Limited|B\.?V\.?|S\.?r\.?l\.?|S\.?p\.?A\.?|Inc\.?|Sociedad Limitada|Sociedad An[oó]nima))(?![\p{L}\d])", RegexOptions.IgnoreCase)]
    private static partial Regex ConFormaJuridica();

    [GeneratedRegex(@"(?<!\d)(?<cp>(?:0[1-9]|[1-4]\d|5[0-2])\d{3})\s*[-–,·]?\s+(?<p>\p{L}[\p{L}\s'’.\-/]{1,60}?)\s*(?:[(,·]\s*(?<pr>\p{L}[\p{L}\s]{2,40}?)\s*\)?)?\s*$")]
    private static partial Regex Localidad();

    [GeneratedRegex(@"[A-Z0-9._%+\-]+@[A-Z0-9.\-]+\.[A-Z]{2,}", RegexOptions.IgnoreCase)]
    private static partial Regex Correo();

    [GeneratedRegex(@"(?:tel[eé]?f?(?:ono|\.)?|tfno\.?|m[oó]vil)\s*[:.]?\s*(?<n>\+?[\d][\d\s.\-]{7,17}\d)", RegexOptions.IgnoreCase)]
    private static partial Regex Telefono();
}
