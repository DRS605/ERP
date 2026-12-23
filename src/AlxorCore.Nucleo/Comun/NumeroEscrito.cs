using System.Globalization;
using System.Text.RegularExpressions;

namespace AlxorCore.Nucleo.Comun;

/// <summary>Un número como lo escribe una persona o lo guarda una hoja de cálculo: «1.234,56», «1234.56», «12,50 €», «21 %».</summary>
public static partial class NumeroEscrito
{
    /// <summary>¿Lleva coma decimal? Si alguno de un texto la lleva, sus puntos son de millares.</summary>
    public static bool ConComaDecimal(string? texto) => texto is not null && ComaDecimal().IsMatch(texto);

    /// <summary>
    /// Lee un número con coma o con punto decimal y con la moneda o el tanto por ciento pegados. Un solo punto es decimal («0.80»), salvo que se
    /// sepa que el texto los usa para los millares (<paramref name="puntoDeMillares"/>): entonces «1.234» son mil doscientos treinta y cuatro.
    /// </summary>
    public static bool TryLeer(string? texto, out decimal numero, bool puntoDeMillares = false)
    {
        numero = 0m;
        var limpio = texto is null ? "" : Simbolos().Replace(texto, "");
        if (limpio.Length == 0)
        {
            return false;
        }

        if (puntoDeMillares && Miles().IsMatch(limpio))
        {
            limpio = limpio.Replace(".", "", StringComparison.Ordinal);
        }

        // No se puede suponer que el punto es siempre separador de millares, o un coste de 0.80 € se leería como 80.
        var puntos = limpio.Count(c => c == '.');
        var comas = limpio.Count(c => c == ',');
        if (puntos > 0 && comas > 0)
        {
            // Mixto: el último separador que aparece es el decimal; el otro, de millares.
            limpio = limpio.LastIndexOf(',') > limpio.LastIndexOf('.')
                ? limpio.Replace(".", "", StringComparison.Ordinal).Replace(",", ".", StringComparison.Ordinal)
                : limpio.Replace(",", "", StringComparison.Ordinal);
        }
        else if (comas > 0)
        {
            // Una sola coma es decimal; varias, separadores de millares.
            limpio = limpio.Replace(",", comas == 1 ? "." : "", StringComparison.Ordinal);
        }
        else if (puntos > 1)
        {
            limpio = limpio.Replace(".", "", StringComparison.Ordinal);
        }

        return decimal.TryParse(limpio, NumberStyles.Any, CultureInfo.InvariantCulture, out numero);
    }

    // Moneda y porcentaje pegados al número («12,50 €», «EUR 3»). \x80 es el euro de Windows leído como Latin-1.
    [GeneratedRegex(@"[\s€$£%\x80\xA0]|EUR|USD", RegexOptions.IgnoreCase)]
    private static partial Regex Simbolos();

    [GeneratedRegex(@"^\D{0,4}[\d.]*\d,\d+\D{0,4}$")]
    private static partial Regex ComaDecimal();

    [GeneratedRegex(@"^-?[1-9]\d{0,2}(\.\d{3})+(,\d+)?$")]
    private static partial Regex Miles();
}
