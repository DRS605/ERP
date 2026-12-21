using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Nucleo.Comun;

/// <summary>A qué documentos o avisos se envía un email de un tercero.</summary>
public enum UsoCorreo
{
    /// <summary>Email general: se usa cuando no hay uno específico para el documento.</summary>
    General = 1,

    /// <summary>Facturas y abonos.</summary>
    Facturas = 2,

    /// <summary>Presupuestos y ofertas.</summary>
    Presupuestos = 3,

    /// <summary>Pedidos (de venta al cliente, de compra al proveedor).</summary>
    Pedidos = 4,

    /// <summary>Albaranes y avisos de expedición.</summary>
    Albaranes = 5,

    /// <summary>Recibos, remesas, avisos de pago y transferencias.</summary>
    Pagos = 6,
}

/// <summary>Validación y normalización de direcciones de correo electrónico.</summary>
public static class CorreoElectronico
{
    /// <summary>Longitud máxima de una dirección (RFC 5321).</summary>
    public const int LongitudMaxima = 254;

    private static readonly Regex Local = new(@"^[\p{L}\p{N}!#$%&'*+/=?^_`{|}~-]+(\.[\p{L}\p{N}!#$%&'*+/=?^_`{|}~-]+)*$", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200));
    private static readonly Regex Etiqueta = new(@"^[\p{L}\p{N}]([\p{L}\p{N}-]{0,61}[\p{L}\p{N}])?$", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200));

    /// <summary>Quita espacios alrededor y pasa el dominio a minúsculas. Null si está vacío.</summary>
    public static string? Normalizar(string? email)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            return null;
        }

        var limpio = email.Trim();
        var arroba = limpio.LastIndexOf('@');
        return arroba <= 0 ? limpio : limpio[..arroba] + "@" + limpio[(arroba + 1)..].ToLowerInvariant();
    }

    /// <summary>¿Es una dirección de correo bien formada (usuario@dominio.tld)?</summary>
    public static bool EsValido(string? email)
    {
        var e = Normalizar(email);
        if (e is null || e.Length > LongitudMaxima || e.Any(char.IsWhiteSpace))
        {
            return false;
        }

        var arroba = e.LastIndexOf('@');
        if (arroba <= 0 || arroba > 64 || arroba == e.Length - 1 || e.IndexOf('@') != arroba)
        {
            return false;
        }

        if (!Local.IsMatch(e[..arroba]))
        {
            return false;
        }

        var etiquetas = e[(arroba + 1)..].Split('.');
        return etiquetas.Length >= 2
            && etiquetas.All(Etiqueta.IsMatch)
            && etiquetas[^1].Length >= 2
            && etiquetas[^1].All(char.IsLetter);
    }

    /// <summary>Normaliza y valida un email opcional: vacío es correcto (null); mal formado, error con el campo.</summary>
    public static Resultado<string?> Revisar(string? email, string campo = "El email")
    {
        var e = Normalizar(email);
        if (e is null)
        {
            return Resultado.Ok<string?>(null);
        }

        return EsValido(e)
            ? Resultado.Ok<string?>(e)
            : Resultado.Fallo<string?>(Error.Validacion("contacto.email_invalido", $"{campo} «{e}» no es válido: debe ser del tipo nombre@dominio.es."));
    }
}

/// <summary>Validación y normalización de números de teléfono (fijo, móvil o fax).</summary>
public static class Telefono
{
    /// <summary>Longitud máxima guardada.</summary>
    public const int LongitudMaxima = 30;

    private static readonly Regex Forma = new(
        @"^(?<numero>[0-9 ()./+-]+?)(\s*(ext\.?|extensión|extension|x)\s*(?<ext>[0-9]{1,6}))?$",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, TimeSpan.FromMilliseconds(200));

    /// <summary>Quita espacios sobrantes. Null si está vacío.</summary>
    public static string? Normalizar(string? telefono)
    {
        if (string.IsNullOrWhiteSpace(telefono))
        {
            return null;
        }

        var sb = new StringBuilder();
        foreach (var c in telefono.Trim())
        {
            if (char.IsWhiteSpace(c))
            {
                if (sb.Length > 0 && sb[^1] != ' ')
                {
                    sb.Append(' ');
                }
            }
            else
            {
                sb.Append(c);
            }
        }

        return sb.ToString();
    }

    /// <summary>
    /// ¿Es un teléfono plausible? Cifras con separadores (espacio, guion, punto, barra, paréntesis), el
    /// prefijo internacional «+» al principio y, opcionalmente, una extensión («ext. 12»). Entre 6 y 15
    /// cifras (máximo de la numeración internacional E.164).
    /// </summary>
    public static bool EsValido(string? telefono)
    {
        var t = Normalizar(telefono);
        if (t is null || t.Length > LongitudMaxima)
        {
            return false;
        }

        var m = Forma.Match(t);
        if (!m.Success)
        {
            return false;
        }

        // El «+» del prefijo internacional, como mucho uno y al principio (se admite «(+34)»).
        var numero = m.Groups["numero"].Value;
        var mas = numero.IndexOf('+');
        if (mas >= 0 && (numero.LastIndexOf('+') != mas || numero[..mas].TrimStart('(').Length > 0))
        {
            return false;
        }

        var cifras = numero.Count(char.IsAsciiDigit);
        return cifras is >= 6 and <= 15;
    }

    /// <summary>Normaliza y valida un teléfono opcional: vacío es correcto (null); mal formado, error con el campo.</summary>
    public static Resultado<string?> Revisar(string? telefono, string campo = "El teléfono")
    {
        var t = Normalizar(telefono);
        if (t is null)
        {
            return Resultado.Ok<string?>(null);
        }

        return EsValido(t)
            ? Resultado.Ok<string?>(t)
            : Resultado.Fallo<string?>(Error.Validacion("contacto.telefono_invalido", $"{campo} «{t}» no es válido: usa cifras (de 6 a 15), con el prefijo +34 si es de otro país."));
    }
}

/// <summary>Validación y normalización de la página web de un tercero.</summary>
public static class PaginaWeb
{
    /// <summary>Longitud máxima guardada.</summary>
    public const int LongitudMaxima = 200;

    /// <summary>
    /// Normaliza y valida una web opcional. Admite «www.dominio.es» (se guarda con https://) y direcciones
    /// http/https completas. Vacía es correcta (null).
    /// </summary>
    public static Resultado<string?> Revisar(string? web)
    {
        if (string.IsNullOrWhiteSpace(web))
        {
            return Resultado.Ok<string?>(null);
        }

        var w = web.Trim();
        if (!w.Contains("://", StringComparison.Ordinal))
        {
            w = "https://" + w;
        }

        var valida = w.Length <= LongitudMaxima
            && !w.Any(char.IsWhiteSpace)
            && Uri.TryCreate(w, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
            && uri.Host.Contains('.', StringComparison.Ordinal)
            && !uri.Host.StartsWith('.')
            && !uri.Host.EndsWith('.');
        return valida
            ? Resultado.Ok<string?>(w)
            : Resultado.Fallo<string?>(Error.Validacion("contacto.web_invalida", $"La web «{web.Trim()}» no es válida: escribe una dirección como www.empresa.es."));
    }
}

/// <summary>Códigos postales españoles: validación y provincia que les corresponde.</summary>
public static class CodigosPostales
{
    // Las dos primeras cifras del código postal son el código INE de la provincia (01 a 52).
    private static readonly string[] Provincias =
    [
        "Araba/Álava", "Albacete", "Alicante/Alacant", "Almería", "Ávila", "Badajoz", "Illes Balears", "Barcelona", "Burgos", "Cáceres",
        "Cádiz", "Castellón/Castelló", "Ciudad Real", "Córdoba", "A Coruña", "Cuenca", "Girona", "Granada", "Guadalajara", "Gipuzkoa",
        "Huelva", "Huesca", "Jaén", "León", "Lleida", "La Rioja", "Lugo", "Madrid", "Málaga", "Murcia",
        "Navarra", "Ourense", "Asturias", "Palencia", "Las Palmas", "Pontevedra", "Salamanca", "Santa Cruz de Tenerife", "Cantabria", "Segovia",
        "Sevilla", "Soria", "Tarragona", "Teruel", "Toledo", "Valencia/València", "Valladolid", "Bizkaia", "Zamora", "Zaragoza",
        "Ceuta", "Melilla",
    ];

    /// <summary>Quita espacios del código postal.</summary>
    public static string Compactar(string? cp) => new((cp ?? string.Empty).Where(c => !char.IsWhiteSpace(c)).ToArray());

    /// <summary>¿Es un código postal español válido? 5 cifras y provincia 01–52.</summary>
    public static bool EsValidoEspana(string? cp)
    {
        var c = Compactar(cp);
        return c.Length == 5 && c.All(char.IsAsciiDigit)
            && int.Parse(c.AsSpan(0, 2), NumberStyles.None, CultureInfo.InvariantCulture) is >= 1 and <= 52;
    }

    /// <summary>
    /// Nombre oficial de una provincia española escrita en cualquiera de sus lenguas («Valencia» y «València» son
    /// «Valencia/València»); si no es una provincia española, el texto tal cual. Null si está en blanco.
    /// </summary>
    public static string? NombreOficial(string? provincia)
    {
        if (string.IsNullOrWhiteSpace(provincia))
        {
            return null;
        }

        var p = provincia.Trim();
        return Array.Find(Provincias, o => string.Equals(o, p, StringComparison.OrdinalIgnoreCase)
            || o.Split('/').Any(n => string.Equals(n, p, StringComparison.OrdinalIgnoreCase))) ?? p;
    }

    /// <summary>Provincia de un código postal español, o null si no es válido.</summary>
    public static string? ProvinciaDe(string? cp) =>
        EsValidoEspana(cp) ? Provincias[int.Parse(Compactar(cp).AsSpan(0, 2), NumberStyles.None, CultureInfo.InvariantCulture) - 1] : null;
}
