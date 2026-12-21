using System.Globalization;
using System.Text.RegularExpressions;

namespace AlxorCore.Catalogo.Dominio;

/// <summary>
/// Lo que dice una lectura: el código que identifica el artículo y, si es una etiqueta GS1 (GS1-128, DataMatrix, QR), el
/// lote, la caducidad, la serie, la cantidad o el peso que lleve.
/// </summary>
public sealed record LecturaCodigo(
    string Codigo,
    bool EsGs1 = false,
    string? Lote = null,
    DateOnly? Caducidad = null,
    DateOnly? ConsumoPreferente = null,
    DateOnly? Produccion = null,
    string? Serie = null,
    decimal? Cantidad = null,
    decimal? PesoNeto = null,
    string? Sscc = null);

/// <summary>
/// Interpreta lo que devuelve un lector de códigos (USB, cámara o tecleado). Un código suelto se devuelve tal cual; una
/// etiqueta GS1 se descompone por sus identificadores de aplicación: (01) artículo, (02) contenido, (10) lote, (17)
/// caducidad, (15) consumo preferente, (21) serie, (30)/(37) cantidad, (310n) peso neto…
/// </summary>
public static partial class LectorCodigos
{
    /// <summary>Separador de campos de longitud variable (FNC1 transmitido como GS).</summary>
    private const char Separador = '\u001d';

    // Identificadores de longitud fija, por sus dos primeras cifras: longitud del dato. Los demás son variables y acaban
    // en un separador o en el final de la etiqueta (Especificaciones Generales GS1, tabla de longitudes predefinidas).
    private static readonly Dictionary<string, int> Fijos = new(StringComparer.Ordinal)
    {
        ["00"] = 18, ["01"] = 14, ["02"] = 14, ["11"] = 6, ["12"] = 6, ["13"] = 6, ["15"] = 6, ["16"] = 6, ["17"] = 6, ["20"] = 2,
    };

    /// <summary>Interpreta una lectura. <paramref name="hoy"/> fija el siglo de las fechas de dos cifras.</summary>
    public static LecturaCodigo? Interpretar(string? leido, DateOnly hoy)
    {
        if (string.IsNullOrWhiteSpace(leido))
        {
            return null;
        }

        var texto = leido.Trim(' ', '\t', '\r', '\n');
        var (simbologia, resto) = QuitarSimbologia(texto);
        texto = resto.Trim(' ', '\t', '\r', '\n');
        if (texto.Length == 0)
        {
            return null;
        }

        if (ParecePorParentesis().IsMatch(texto))
        {
            return DeCampos(PorParentesis().Matches(texto).Select(m => (m.Groups[1].Value, m.Groups[2].Value.Trim())), hoy) ?? new LecturaCodigo(texto);
        }

        if (simbologia || texto.Contains(Separador, StringComparison.Ordinal) || PareceGs1(texto))
        {
            return DeCampos(Partir(texto.TrimStart(Separador)), hoy) ?? new LecturaCodigo(texto);
        }

        return new LecturaCodigo(texto);
    }

    // Los lectores pueden anteponer la simbología: ]C1 (GS1-128), ]d2 (GS1 DataMatrix), ]Q3 (GS1 QR), ]e0 (GS1 DataBar);
    // ]E0, ]E4 (EAN), ]I1 (ITF), ]C0 (Code 128)… llevan un código suelto.
    private static (bool Gs1, string Resto) QuitarSimbologia(string texto) =>
        texto.Length > 3 && texto[0] == ']' && char.IsAsciiLetter(texto[1]) && char.IsAsciiDigit(texto[2])
            ? (texto[..3] is "]C1" or "]d2" or "]Q3" or "]e0", texto[3..])
            : (false, texto);

    // Lectores que no mandan ni simbología ni separador: (01) + GTIN válido y algo detrás, o (02) + GTIN, o un SSCC.
    private static bool PareceGs1(string texto) =>
        texto.Length >= 16 && (texto.StartsWith("01", StringComparison.Ordinal) || texto.StartsWith("02", StringComparison.Ordinal)) && CodigosBarras.EsGtin(texto[2..16])
        || (texto.Length == 20 && texto.StartsWith("00", StringComparison.Ordinal) && texto.All(char.IsAsciiDigit)
            && texto[^1] == CodigosBarras.DigitoControl(texto[2..^1]));

    private static List<(string Ia, string Valor)> Partir(string texto)
    {
        var campos = new List<(string, string)>();
        var i = 0;
        while (i < texto.Length)
        {
            if (texto[i] == Separador)
            {
                i++;
                continue;
            }

            var ia = Identificador(texto, i);
            if (ia is null)
            {
                break;
            }

            i += ia.Length;
            var fijo = Fijos.TryGetValue(ia, out var n) ? n : ia.Length == 4 && ia[0] == '3' && ia[1] <= '6' ? 6 : 0;
            string valor;
            if (fijo > 0)
            {
                if (i + fijo > texto.Length)
                {
                    break;
                }

                valor = texto.Substring(i, fijo);
                i += fijo;
            }
            else
            {
                var fin = texto.IndexOf(Separador, i);
                fin = fin < 0 ? texto.Length : fin;
                valor = texto[i..fin];
                i = fin;
            }

            campos.Add((ia, valor));
        }

        return campos;
    }

    // Longitud del identificador según sus dos primeras cifras: 2 (00-22, 30, 37, 90-99), 3 (24x, 25x, 40x-42x) o 4 (31xx-36xx, 39xx, 43xx, 7xxx, 8xxx).
    private static string? Identificador(string texto, int i)
    {
        if (i + 2 > texto.Length || !char.IsAsciiDigit(texto[i]) || !char.IsAsciiDigit(texto[i + 1]))
        {
            return null;
        }

        var dos = texto.Substring(i, 2);
        var largo = dos switch
        {
            "23" or "24" or "25" or "40" or "41" or "42" => 3,
            "31" or "32" or "33" or "34" or "35" or "36" or "39" or "43" => 4,
            _ when dos[0] is '7' or '8' => 4,
            _ => 2,
        };
        return i + largo > texto.Length || !texto.AsSpan(i, largo).ToString().All(char.IsAsciiDigit) ? null : texto.Substring(i, largo);
    }

    private static LecturaCodigo? DeCampos(IEnumerable<(string Ia, string Valor)> campos, DateOnly hoy)
    {
        string? articulo = null, contenido = null, sscc = null, lote = null, serie = null;
        DateOnly? caducidad = null, preferente = null, produccion = null;
        decimal? cantidad = null, peso = null;
        foreach (var (ia, valor) in campos)
        {
            switch (ia)
            {
                case "00": sscc ??= valor; break;
                case "01": articulo ??= valor; break;
                case "02": contenido ??= valor; break;
                case "10": lote ??= Texto(valor); break;
                case "11": produccion ??= Fecha(valor, hoy); break;
                case "15" or "16": preferente ??= Fecha(valor, hoy); break;
                case "17": caducidad ??= Fecha(valor, hoy); break;
                case "21": serie ??= Texto(valor); break;
                case "30" or "37": cantidad ??= Numero(valor, 0); break;
                case { Length: 4 } when ia.StartsWith("310", StringComparison.Ordinal): peso ??= Numero(valor, ia[3] - '0'); break;
            }
        }

        var codigo = articulo ?? contenido;
        return codigo is null && sscc is null ? null
            : new LecturaCodigo(SinCeros(codigo ?? sscc!, codigo is not null), true, lote, caducidad, preferente, produccion, serie, cantidad, peso, codigo is null ? sscc : null);
    }

    // El (01) va a 14 cifras: 08412345678905 es el EAN-13 8412345678905.
    private static string SinCeros(string gtin, bool esGtin) =>
        esGtin && gtin.Length == 14 && gtin[0] == '0' ? gtin.StartsWith("000000", StringComparison.Ordinal) ? gtin[6..] : gtin[1..] : gtin;

    private static string? Texto(string valor) => string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();

    private static decimal? Numero(string valor, int decimales)
    {
        if (valor.Length is 0 or > 15 || !valor.All(char.IsAsciiDigit) || decimales is < 0 or > 6)
        {
            return null;
        }

        var n = decimal.Parse(valor, CultureInfo.InvariantCulture);
        for (var i = 0; i < decimales; i++)
        {
            n /= 10m;
        }

        return n > 0m ? n : null;
    }

    // AAMMDD con el siglo más cercano (regla GS1: de 49 años atrás a 50 adelante); DD = 00 es el último día del mes.
    private static DateOnly? Fecha(string valor, DateOnly hoy)
    {
        if (valor.Length != 6 || !valor.All(char.IsAsciiDigit))
        {
            return null;
        }

        var aa = int.Parse(valor.AsSpan(0, 2), CultureInfo.InvariantCulture);
        var mes = int.Parse(valor.AsSpan(2, 2), CultureInfo.InvariantCulture);
        var dia = int.Parse(valor.AsSpan(4, 2), CultureInfo.InvariantCulture);
        var siglo = hoy.Year / 100 * 100;
        var diferencia = aa - (hoy.Year % 100);
        var ano = diferencia >= 51 ? siglo - 100 + aa : diferencia <= -50 ? siglo + 100 + aa : siglo + aa;
        if (mes is < 1 or > 12)
        {
            return null;
        }

        var ultimo = DateTime.DaysInMonth(ano, mes);
        return dia == 0 ? new DateOnly(ano, mes, ultimo) : dia <= ultimo ? new DateOnly(ano, mes, dia) : null;
    }

    [GeneratedRegex(@"^\(\d{2,4}\)")]
    private static partial Regex ParecePorParentesis();

    [GeneratedRegex(@"\((\d{2,4})\)([^(]*)")]
    private static partial Regex PorParentesis();
}
