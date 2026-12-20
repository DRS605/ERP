using System.Globalization;
using System.Numerics;
using System.Text;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Nucleo.Comun;

/// <summary>
/// <b>Identificador de acreedor SEPA</b> (Creditor Identifier, «AT-02»): lo asigna el banco a quien cobra por
/// domiciliación y va en cada remesa y en cada mandato. Formato: país (2) + dígitos de control (2) + código
/// comercial o sufijo (3, no entra en el cálculo) + identificador nacional. En España el identificador
/// nacional es el NIF, así que tiene 16 caracteres: <c>ES97000B12345678</c>. Los dígitos de control se
/// calculan como los del IBAN (ISO 7064 mod 97-10) sobre identificador nacional + país + «00».
/// </summary>
public static class IdentificadorAcreedorSepa
{
    public const int LongitudMaxima = 35;

    /// <summary>Sufijo por defecto (el que asigna el banco si la empresa tiene un solo contrato de adeudos).</summary>
    public const string SufijoPorDefecto = "000";

    /// <summary>Quita espacios y guiones y pasa a mayúsculas; null si queda vacío.</summary>
    public static string? Normalizar(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return null;
        }

        var limpio = new StringBuilder(texto.Length);
        foreach (var c in texto)
        {
            if (!char.IsWhiteSpace(c) && c != '-' && c != '.')
            {
                limpio.Append(char.ToUpperInvariant(c));
            }
        }

        return limpio.Length == 0 ? null : limpio.ToString();
    }

    public static bool EsValido(string? texto) => Normalizar(texto) is { } id && Motivo(id) is null;

    /// <summary>Normaliza y comprueba el identificador; vacío es válido (null).</summary>
    public static Resultado<string?> Revisar(string? texto)
    {
        var id = Normalizar(texto);
        if (id is null)
        {
            return Resultado.Ok<string?>(null);
        }

        var motivo = Motivo(id);
        return motivo is null
            ? Resultado.Ok<string?>(id)
            : Resultado.Fallo<string?>(Error.Validacion("acreedor.identificador_invalido", $"El identificador de acreedor «{id}» no es válido: {motivo}"));
    }

    /// <summary>
    /// Calcula el identificador de acreedor de un NIF (con el sufijo que haya dado el banco). Devuelve null si
    /// el NIF está vacío o tiene caracteres que no sean letras y números.
    /// </summary>
    public static string? Calcular(string? nif, string? sufijo = SufijoPorDefecto, string pais = "ES")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pais);
        var nacional = Normalizar(nif);
        if (nacional is null)
        {
            return null;
        }

        var codigoPais = pais.Trim().ToUpperInvariant();
        if (codigoPais == "ES" && nacional.Length == 11 && nacional.StartsWith("ES", StringComparison.Ordinal))
        {
            nacional = nacional[2..];
        }

        var negocio = Normalizar(sufijo) ?? SufijoPorDefecto;
        if (negocio.Length != 3 || !negocio.All(char.IsAsciiLetterOrDigit) || !nacional.All(char.IsAsciiLetterOrDigit) || codigoPais.Length != 2)
        {
            return null;
        }

        return codigoPais + Digitos(codigoPais, nacional) + negocio + nacional;
    }

    /// <summary>Identificador nacional (en España, el NIF) de un identificador de acreedor válido.</summary>
    public static string? Nacional(string? identificador) => Normalizar(identificador) is { Length: > 7 } id ? id[7..] : null;

    /// <summary>Código comercial o sufijo (posiciones 5 a 7).</summary>
    public static string? Sufijo(string? identificador) => Normalizar(identificador) is { Length: > 7 } id ? id[4..7] : null;

    private static string? Motivo(string id)
    {
        if (id.Length < 8 || id.Length > LongitudMaxima)
        {
            return "debe tener entre 8 y 35 caracteres (en España, 16: ES + 2 dígitos + sufijo de 3 + NIF).";
        }

        if (!id.All(char.IsAsciiLetterOrDigit))
        {
            return "solo puede tener letras y números.";
        }

        var pais = id[..2];
        if (!pais.All(char.IsAsciiLetterUpper) || !char.IsAsciiDigit(id[2]) || !char.IsAsciiDigit(id[3]))
        {
            return "empieza por el código del país y dos dígitos de control (p. ej. ES97…).";
        }

        if (pais == "ES" && id.Length != 16)
        {
            return "en España tiene 16 caracteres: ES + 2 dígitos de control + sufijo de 3 + NIF.";
        }

        return Digitos(pais, id[7..]) == id[2..4] ? null : "los dígitos de control no cuadran con el NIF. Revisa que esté bien copiado.";
    }

    private static string Digitos(string pais, string nacional)
    {
        var numero = new StringBuilder((nacional.Length + 4) * 2);
        foreach (var c in nacional + pais + "00")
        {
            numero.Append(char.IsAsciiDigit(c) ? c.ToString() : (c - 'A' + 10).ToString(CultureInfo.InvariantCulture));
        }

        var resto = (int)(BigInteger.Parse(numero.ToString(), CultureInfo.InvariantCulture) % 97);
        return (98 - resto).ToString("D2", CultureInfo.InvariantCulture);
    }
}
