using System.Globalization;
using System.Text;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Informes.Aplicacion;

/// <summary>
/// Constructor de un registro de <b>ancho fijo</b> para los ficheros telemáticos de la AEAT
/// (declaraciones informativas: 190, 347, 349…). Todos los registros miden 500 posiciones, se
/// codifican en <b>ISO-8859-1</b> y se separan por CRLF.
///
/// <para>Convenciones oficiales (verificadas):</para>
/// <list type="bullet">
///   <item>Campos <b>alfanuméricos</b>: alineados a la izquierda, rellenos de blancos a la derecha,
///   en MAYÚSCULAS y sin acentos (la Ñ se conserva vía ISO-8859-1).</item>
///   <item>Campos <b>numéricos</b>: alineados a la derecha, rellenos de ceros a la izquierda.</item>
///   <item>Campos de <b>importe</b>: sin coma; los 2 últimos dígitos son los céntimos (decimales
///   implícitos). El <b>signo</b> va en un campo aparte inmediatamente anterior: «N» si es
///   negativo, espacio en blanco si es positivo o cero.</item>
/// </list>
///
/// Todas las posiciones son <b>1-indexadas e inclusivas</b> (como en los diseños de registro del BOE).
/// </summary>
public sealed class RegistroAeat
{
    /// <summary>Longitud fija de todos los registros de las declaraciones informativas.</summary>
    public const int Longitud = 500;

    private readonly char[] _buffer;

    public RegistroAeat(int longitud = Longitud)
    {
        _buffer = new char[longitud];
        Array.Fill(_buffer, ' ');
    }

    /// <summary>Escribe texto alfanumérico (izquierda, blancos a la derecha, mayúsculas sin acentos).</summary>
    public RegistroAeat Alfa(int desde, int hasta, string? valor)
    {
        var longitud = hasta - desde + 1;
        var limpio = NormalizarTexto(valor);
        if (limpio.Length > longitud)
        {
            limpio = limpio[..longitud];
        }

        Copiar(desde, limpio.PadRight(longitud));
        return this;
    }

    /// <summary>Escribe un entero (derecha, ceros a la izquierda).</summary>
    public RegistroAeat Num(int desde, int hasta, long valor)
    {
        var longitud = hasta - desde + 1;
        var texto = Math.Abs(valor).ToString(CultureInfo.InvariantCulture);
        if (texto.Length > longitud)
        {
            texto = texto[^longitud..];
        }

        Copiar(desde, texto.PadLeft(longitud, '0'));
        return this;
    }

    /// <summary>
    /// Escribe un importe con su signo en un campo aparte: <paramref name="posSigno"/> recibe «N»
    /// (negativo) o espacio; el importe ocupa [<paramref name="desde"/>..<paramref name="hasta"/>]
    /// con 2 decimales implícitos (valor × 100, ceros a la izquierda).
    /// </summary>
    public RegistroAeat Importe(int posSigno, int desde, int hasta, decimal valor)
    {
        _buffer[posSigno - 1] = valor < 0m ? 'N' : ' ';
        var centimos = (long)Math.Round(Math.Abs(valor) * 100m, MidpointRounding.AwayFromZero);
        return Num(desde, hasta, centimos);
    }

    /// <summary>
    /// Escribe el bloque común de presentación del registro de declarante (tipo 1) de las informativas:
    /// teléfono (59-67), persona con quien relacionarse (68-107), nº de justificante (108-120),
    /// marca de sustitutiva (122) y nº de la declaración sustituida (123-135).
    /// </summary>
    public RegistroAeat DatosPresentacion(DeclaranteAeat declarante, PresentacionAeat presentacion)
    {
        ArgumentNullException.ThrowIfNull(declarante);
        ArgumentNullException.ThrowIfNull(presentacion);

        var telefono = IdentificadorAeat.Telefono(declarante.Telefono);
        if (telefono is null)
        {
            Ceros(59, 67);
        }
        else
        {
            Copiar(59, telefono);
        }

        Alfa(68, 107, presentacion.Contacto ?? declarante.RazonSocial);
        Copiar(108, presentacion.Justificante);
        if (presentacion.Sustituye is { } anterior)
        {
            Car(122, PresentacionAeat.MarcaSustitutiva);
            Copiar(123, anterior);
        }
        else
        {
            Ceros(123, 135);
        }

        return this;
    }

    /// <summary>Rellena de ceros un campo numérico que no aplica (la AEAT no admite blancos en los numéricos).</summary>
    public RegistroAeat Ceros(int desde, int hasta) => Num(desde, hasta, 0);

    /// <summary>Fija un único carácter (constante) en una posición.</summary>
    public RegistroAeat Car(int posicion, char valor)
    {
        _buffer[posicion - 1] = valor;
        return this;
    }

    public override string ToString() => new(_buffer);

    private void Copiar(int desde, string texto)
    {
        for (var i = 0; i < texto.Length; i++)
        {
            _buffer[desde - 1 + i] = texto[i];
        }
    }

    /// <summary>
    /// Mayúsculas, sin vocales acentuadas (la Ñ se conserva), solo caracteres válidos en los ficheros
    /// AEAT. Usa un mapeo explícito de acentos (no depende de la normalización Unicode, que en modo
    /// «globalization-invariant» no descompone).
    /// </summary>
    internal static string NormalizarTexto(string? valor)
    {
        if (string.IsNullOrWhiteSpace(valor))
        {
            return string.Empty;
        }

        var mayus = valor.Trim().ToUpperInvariant();
        var sb = new StringBuilder(mayus.Length);
        foreach (var c in mayus)
        {
            var s = Desacentuar(c);
            if (s == 'Ñ' || (s >= 'A' && s <= 'Z') || (s >= '0' && s <= '9') || s is ' ' or '-' or '.' or '/' or ',' or '&')
            {
                sb.Append(s);
            }
            // cualquier otro carácter (símbolos raros) se descarta
        }

        return sb.ToString();
    }

    private static char Desacentuar(char c) => c switch
    {
        'Á' or 'À' or 'Ä' or 'Â' or 'Ã' or 'Å' => 'A',
        'É' or 'È' or 'Ë' or 'Ê' => 'E',
        'Í' or 'Ì' or 'Ï' or 'Î' => 'I',
        'Ó' or 'Ò' or 'Ö' or 'Ô' or 'Õ' => 'O',
        'Ú' or 'Ù' or 'Ü' or 'Û' => 'U',
        'Ç' => 'C',
        _ => c,
    };

    /// <summary>Codifica en ISO-8859-1 el fichero completo (une los registros con CRLF).</summary>
    public static byte[] AFichero(IEnumerable<RegistroAeat> registros)
    {
        ArgumentNullException.ThrowIfNull(registros);
        var texto = string.Join("\r\n", registros.Select(r => r.ToString()));
        return Encoding.Latin1.GetBytes(texto);
    }
}

/// <summary>
/// Códigos INE de provincia (2 dígitos) para los ficheros de la AEAT, resueltos desde el nombre de
/// la provincia (sin distinguir acentos ni mayúsculas). «99» = no residente / desconocido.
/// </summary>
public static class ProvinciasAeat
{
    public const string NoResidenteODesconocida = "99";

    private static readonly Dictionary<string, string> PorNombre = Construir();

    /// <summary>
    /// Código de provincia de un domicilio en España: las dos primeras cifras del código postal (01–52)
    /// y, si no hay un código postal válido, el nombre de la provincia. «99» si no se puede resolver.
    /// </summary>
    public static string Resolver(string? codigoPostal, string? provincia)
    {
        var cp = (codigoPostal ?? string.Empty).Trim();
        if (cp.Length == 5 && cp.All(char.IsAsciiDigit))
        {
            var prefijo = int.Parse(cp[..2], CultureInfo.InvariantCulture);
            if (prefijo is >= 1 and <= 52)
            {
                return cp[..2];
            }
        }

        return Codigo(provincia);
    }

    /// <summary>Devuelve el código INE de la provincia, o «99» si no se reconoce.</summary>
    public static string Codigo(string? provincia)
    {
        if (string.IsNullOrWhiteSpace(provincia))
        {
            return NoResidenteODesconocida;
        }

        var clave = RegistroAeat.NormalizarTexto(provincia);
        return PorNombre.TryGetValue(clave, out var codigo) ? codigo : NoResidenteODesconocida;
    }

    private static Dictionary<string, string> Construir()
    {
        // Nombres ya normalizados (mayúsculas, sin acentos) para casar con RegistroAeat.NormalizarTexto.
        var pares = new (string Nombre, string Codigo)[]
        {
            ("ARABA", "01"), ("ALAVA", "01"), ("ALBACETE", "02"), ("ALICANTE", "03"), ("ALACANT", "03"),
            ("ALMERIA", "04"), ("AVILA", "05"), ("BADAJOZ", "06"), ("ILLES BALEARS", "07"), ("BALEARES", "07"),
            ("BARCELONA", "08"), ("BURGOS", "09"), ("CACERES", "10"), ("CADIZ", "11"), ("CASTELLON", "12"),
            ("CASTELLO", "12"), ("CIUDAD REAL", "13"), ("CORDOBA", "14"), ("A CORUNA", "15"), ("LA CORUNA", "15"),
            ("CUENCA", "16"), ("GIRONA", "17"), ("GERONA", "17"), ("GRANADA", "18"), ("GUADALAJARA", "19"),
            ("GIPUZKOA", "20"), ("GUIPUZCOA", "20"), ("HUELVA", "21"), ("HUESCA", "22"), ("JAEN", "23"),
            ("LEON", "24"), ("LLEIDA", "25"), ("LERIDA", "25"), ("LA RIOJA", "26"), ("RIOJA", "26"),
            ("LUGO", "27"), ("MADRID", "28"), ("MALAGA", "29"), ("MURCIA", "30"), ("NAVARRA", "31"),
            ("NAFARROA", "31"), ("OURENSE", "32"), ("ORENSE", "32"), ("ASTURIAS", "33"), ("PALENCIA", "34"),
            ("LAS PALMAS", "35"), ("PONTEVEDRA", "36"), ("SALAMANCA", "37"), ("SANTA CRUZ DE TENERIFE", "38"),
            ("TENERIFE", "38"), ("CANTABRIA", "39"), ("SEGOVIA", "40"), ("SEVILLA", "41"), ("SORIA", "42"),
            ("TARRAGONA", "43"), ("TERUEL", "44"), ("TOLEDO", "45"), ("VALENCIA", "46"), ("VALENCIA/VALENCIA", "46"),
            ("VALLADOLID", "47"), ("BIZKAIA", "48"), ("VIZCAYA", "48"), ("ZAMORA", "49"), ("ZARAGOZA", "50"),
            ("CEUTA", "51"), ("MELILLA", "52"),
        };

        var mapa = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (nombre, codigo) in pares)
        {
            mapa[nombre] = codigo;
        }

        return mapa;
    }
}

/// <summary>
/// Datos identificativos del declarante para el registro tipo 1 de los ficheros AEAT. El teléfono (de
/// la ficha de la empresa) va en el bloque de contacto.
/// </summary>
public sealed record DeclaranteAeat(string Nif, string RazonSocial, string? Telefono = null)
{
    /// <summary>Declarante a partir de la ficha de la empresa (NIF normalizado, razón social y teléfono).</summary>
    public static DeclaranteAeat Desde(string nif, string razonSocial, string? telefono) =>
        new(IdentificadorAeat.Nif(nif), razonSocial, telefono);
}

/// <summary>
/// Normalización de identificadores y datos de contacto para los ficheros de la AEAT: NIF español,
/// NIF-IVA intracomunitario, país y teléfono.
/// </summary>
public static class IdentificadorAeat
{
    /// <summary>Prefijos de país de los NIF-IVA de la Unión Europea (VIES). Grecia usa «EL»; Irlanda del Norte «XI».</summary>
    private static readonly HashSet<string> PaisesUe = new(StringComparer.Ordinal)
    {
        "AT", "BE", "BG", "CY", "CZ", "DE", "DK", "EE", "EL", "ES", "FI", "FR", "HR", "HU", "IE", "IT",
        "LT", "LU", "LV", "MT", "NL", "PL", "PT", "RO", "SE", "SI", "SK", "XI",
    };

    /// <summary>
    /// NIF español para los campos de 9 posiciones: mayúsculas, sin espacios, guiones ni puntos, y sin
    /// el prefijo «ES» del NIF-IVA (ESB12345674 → B12345674).
    /// </summary>
    public static string Nif(string? nif)
    {
        var limpio = Compactar(nif);
        return limpio.Length == 11 && limpio.StartsWith("ES", StringComparison.Ordinal) ? limpio[2..] : limpio;
    }

    /// <summary>¿El país (código ISO o nombre) es España? Vacío cuenta como España (el país por defecto de las fichas).</summary>
    public static bool EsEspana(string? pais)
    {
        var p = RegistroAeat.NormalizarTexto(pais);
        return p.Length == 0 || p is "ES" or "ESP" or "ESPAÑA" or "ESPANA" or "SPAIN";
    }

    /// <summary>
    /// NIF-IVA de un operador intracomunitario, como lo pide el 349: código de país (2) + número, sin
    /// separadores. El país sale del prefijo del NIF-IVA o, si se escribió sin él, del país de la ficha.
    /// Devuelve null si no hay NIF-IVA o si el operador no es de otro Estado miembro (España o fuera de la UE).
    /// </summary>
    public static string? OperadorIntracomunitario(string? nifIva, string? paisFicha)
    {
        var limpio = Compactar(nifIva);
        if (limpio.Length < 3)
        {
            return null;
        }

        string pais;
        string numero;
        if (char.IsAsciiLetter(limpio[0]) && char.IsAsciiLetter(limpio[1]))
        {
            pais = limpio[..2];
            numero = limpio[2..];
        }
        else
        {
            pais = RegistroAeat.NormalizarTexto(paisFicha);
            numero = limpio;
        }

        if (pais == "GR")
        {
            pais = "EL"; // el VIES identifica a Grecia con «EL»
        }

        return pais != "ES" && PaisesUe.Contains(pais) && numero.Length > 0 ? pais + numero : null;
    }

    /// <summary>Teléfono de 9 cifras para el campo numérico de contacto (sin prefijo 34); null si no lo es.</summary>
    public static string? Telefono(string? telefono)
    {
        if (string.IsNullOrWhiteSpace(telefono))
        {
            return null;
        }

        var cifras = new string(telefono.Where(char.IsAsciiDigit).ToArray());
        if (cifras.StartsWith("0034", StringComparison.Ordinal))
        {
            cifras = cifras[4..];
        }
        else if (cifras.Length == 11 && cifras.StartsWith("34", StringComparison.Ordinal))
        {
            cifras = cifras[2..];
        }

        return cifras.Length == 9 ? cifras : null;
    }

    private static string Compactar(string? valor) =>
        string.IsNullOrWhiteSpace(valor)
            ? string.Empty
            : new string(valor.Trim().ToUpperInvariant().Where(c => c is not (' ' or '-' or '.' or '/')).ToArray());
}

/// <summary>
/// Datos de la presentación que van en el registro de declarante (tipo 1) de las informativas
/// (347, 349, 190): el <b>número identificativo de la declaración</b> (13 cifras que empiezan por el
/// código del modelo), si es una declaración <b>sustitutiva</b> el número de la que sustituye, y la
/// persona con quien relacionarse.
///
/// <para>Solo se admite la sustitutiva: una complementaria lleva únicamente los registros omitidos
/// en la anterior, y el fichero se genera siempre completo.</para>
/// </summary>
public sealed record PresentacionAeat(string Justificante, string? Sustituye = null, string? Contacto = null)
{
    /// <summary>Marca de declaración sustitutiva (posición 122 del registro de declarante).</summary>
    public const char MarcaSustitutiva = 'S';

    /// <summary>
    /// Nº de justificante por defecto: modelo (3) + ejercicio (4) + periodo (2: 00 anual, 01–04
    /// trimestre) + «0001». Es estable: regenerar el fichero da el mismo número.
    /// </summary>
    public static string JustificantePorDefecto(string modelo, int ejercicio, int periodo) =>
        string.Create(CultureInfo.InvariantCulture, $"{modelo}{ejercicio:D4}{periodo:D2}0001");

    /// <summary>
    /// Valida los datos de presentación que llegan de la petición. Sin justificante se usa el de por
    /// defecto o, en una sustitutiva, el siguiente al de la declaración sustituida.
    /// </summary>
    public static Resultado<PresentacionAeat> Crear(
        string modelo, int ejercicio, int periodo, string? justificante, string? sustituye, string? contacto)
    {
        string? anterior = null;
        if (!string.IsNullOrWhiteSpace(sustituye))
        {
            anterior = sustituye.Trim();
            if (!EsJustificante(modelo, anterior))
            {
                return Resultado.Fallo<PresentacionAeat>(Error.Validacion("aeat.sustituye_invalido",
                    $"El nº de la declaración que se sustituye debe tener 13 cifras y empezar por {modelo}."));
            }
        }

        string numero;
        if (!string.IsNullOrWhiteSpace(justificante))
        {
            numero = justificante.Trim();
            if (!EsJustificante(modelo, numero))
            {
                return Resultado.Fallo<PresentacionAeat>(Error.Validacion("aeat.justificante_invalido",
                    $"El nº de justificante debe tener 13 cifras y empezar por {modelo}."));
            }
        }
        else
        {
            numero = anterior is null ? JustificantePorDefecto(modelo, ejercicio, periodo) : Siguiente(anterior);
        }

        if (anterior is not null && numero == anterior)
        {
            return Resultado.Fallo<PresentacionAeat>(Error.Validacion("aeat.justificante_repetido",
                "La declaración sustitutiva necesita un nº de justificante distinto del de la declaración que sustituye."));
        }

        var persona = string.IsNullOrWhiteSpace(contacto) ? null : contacto.Trim();
        return Resultado.Ok(new PresentacionAeat(numero, anterior, persona));
    }

    private static bool EsJustificante(string modelo, string valor) =>
        valor.Length == 13 && valor.All(char.IsAsciiDigit) && valor.StartsWith(modelo, StringComparison.Ordinal);

    /// <summary>El número siguiente conservando el código del modelo (las 10 últimas cifras + 1, cíclico).</summary>
    private static string Siguiente(string anterior)
    {
        var resto = long.Parse(anterior[3..], CultureInfo.InvariantCulture);
        var siguiente = (resto + 1) % 10_000_000_000L;
        return anterior[..3] + siguiente.ToString("D10", CultureInfo.InvariantCulture);
    }
}
