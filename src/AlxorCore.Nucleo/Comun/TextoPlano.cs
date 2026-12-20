using System.Globalization;
using System.Text;

namespace AlxorCore.Nucleo.Comun;

/// <summary>
/// Quitar tildes y diacríticos de textos latinos (á→a, ñ→n, ç→c…) para comparar sin depender de cómo
/// se escribió. No usa la normalización Unicode (<see cref="NormalizationForm.FormD"/>): con
/// <c>InvariantGlobalization</c> no descompone los caracteres y los acentos se quedarían.
/// </summary>
public static class TextoPlano
{
    /// <summary>La letra ASCII base de un carácter acentuado latino; el resto se devuelve tal cual.</summary>
    public static char PlegarAcento(char c) => c switch
    {
        'á' or 'à' or 'ä' or 'â' or 'ã' or 'å' => 'a',
        'é' or 'è' or 'ë' or 'ê' => 'e',
        'í' or 'ì' or 'ï' or 'î' => 'i',
        'ó' or 'ò' or 'ö' or 'ô' or 'õ' => 'o',
        'ú' or 'ù' or 'ü' or 'û' => 'u',
        'ñ' => 'n',
        'ç' => 'c',
        'Á' or 'À' or 'Ä' or 'Â' or 'Ã' or 'Å' => 'A',
        'É' or 'È' or 'Ë' or 'Ê' => 'E',
        'Í' or 'Ì' or 'Ï' or 'Î' => 'I',
        'Ó' or 'Ò' or 'Ö' or 'Ô' or 'Õ' => 'O',
        'Ú' or 'Ù' or 'Ü' or 'Û' => 'U',
        'Ñ' => 'N',
        'Ç' => 'C',
        _ => c,
    };

    /// <summary>
    /// El texto sin tildes: pliega los caracteres acentuados y quita las marcas combinadas sueltas (un
    /// texto que llega ya descompuesto, «e» + tilde, como lo guardan algunos sistemas).
    /// </summary>
    public static string SinAcentos(string? texto)
    {
        if (string.IsNullOrEmpty(texto))
        {
            return string.Empty;
        }

        var sb = new StringBuilder(texto.Length);
        foreach (var c in texto)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                sb.Append(PlegarAcento(c));
            }
        }

        return sb.ToString();
    }
}
