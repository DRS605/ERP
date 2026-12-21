using System.Globalization;
using System.Numerics;
using System.Text;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Nucleo.Comun;

/// <summary>
/// Validación y formato del <b>IBAN</b> (ISO 13616): letras y números, longitud fija por país, dígitos
/// de control mod-97 y, en las cuentas españolas, además los dígitos de control del antiguo CCC
/// (posiciones 13 y 14). Es la única regla de IBAN del sistema: la usan las cuentas de los terceros,
/// las de la empresa y los datos de cobro.
/// </summary>
public static class CuentaIban
{
    /// <summary>Longitud máxima de un IBAN (sin espacios).</summary>
    public const int LongitudMaxima = 34;

    /// <summary>Longitud del IBAN de cada país que lo usa (registro SWIFT de IBAN).</summary>
    private static readonly Dictionary<string, int> Longitudes = new Dictionary<string, int>(StringComparer.Ordinal)
    {
        ["AD"] = 24, ["AE"] = 23, ["AL"] = 28, ["AT"] = 20, ["AZ"] = 28, ["BA"] = 20, ["BE"] = 16, ["BG"] = 22, ["BH"] = 22, ["BR"] = 29,
        ["BY"] = 28, ["CH"] = 21, ["CR"] = 22, ["CY"] = 28, ["CZ"] = 24, ["DE"] = 22, ["DK"] = 18, ["DO"] = 28, ["EE"] = 20, ["EG"] = 29,
        ["ES"] = 24, ["FI"] = 18, ["FO"] = 18, ["FR"] = 27, ["GB"] = 22, ["GE"] = 22, ["GI"] = 23, ["GL"] = 18, ["GR"] = 27, ["GT"] = 28,
        ["HR"] = 21, ["HU"] = 28, ["IE"] = 22, ["IL"] = 23, ["IQ"] = 23, ["IS"] = 26, ["IT"] = 27, ["JO"] = 30, ["KW"] = 30, ["KZ"] = 20,
        ["LB"] = 28, ["LC"] = 32, ["LI"] = 21, ["LT"] = 20, ["LU"] = 20, ["LV"] = 21, ["MC"] = 27, ["MD"] = 24, ["ME"] = 22, ["MK"] = 19,
        ["MR"] = 27, ["MT"] = 31, ["MU"] = 30, ["NL"] = 18, ["NO"] = 15, ["PK"] = 24, ["PL"] = 28, ["PS"] = 29, ["PT"] = 25, ["QA"] = 29,
        ["RO"] = 24, ["RS"] = 22, ["SA"] = 24, ["SC"] = 31, ["SE"] = 24, ["SI"] = 19, ["SK"] = 24, ["SM"] = 27, ["ST"] = 25, ["SV"] = 28,
        ["TL"] = 23, ["TN"] = 24, ["TR"] = 26, ["UA"] = 29, ["VA"] = 22, ["VG"] = 24, ["XK"] = 20,
    };

    /// <summary>Países de la zona SEPA (adeudos y transferencias SEPA en euros).</summary>
    private static readonly HashSet<string> PaisesSepa = new(StringComparer.Ordinal)
    {
        "AD", "AL", "AT", "BE", "BG", "CH", "CY", "CZ", "DE", "DK", "EE", "ES", "FI", "FR", "GB", "GI", "GR", "HR", "HU", "IE",
        "IS", "IT", "LI", "LT", "LU", "LV", "MC", "MD", "ME", "MK", "MT", "NL", "NO", "PL", "PT", "RO", "SE", "SI", "SK", "SM", "VA",
    };

    /// <summary>
    /// Dónde va el código de la entidad en el IBAN de los países en que tiene posición fija: desde qué carácter (contando
    /// desde 0, con el país y los dígitos de control), cuántos caracteres y si son letras (o cifras).
    /// </summary>
    private static readonly Dictionary<string, (int Desde, int Longitud, bool Letras)> CodigosEntidad = new(StringComparer.Ordinal)
    {
        ["ES"] = (4, 4, false), ["PT"] = (4, 4, false), ["AD"] = (4, 4, false),
        ["FR"] = (4, 5, false), ["MC"] = (4, 5, false),
        ["IT"] = (5, 5, false), ["SM"] = (5, 5, false),
        ["DE"] = (4, 8, false), ["AT"] = (4, 5, false), ["CH"] = (4, 5, false), ["LI"] = (4, 5, false),
        ["BE"] = (4, 3, false), ["LU"] = (4, 3, false),
        ["NL"] = (4, 4, true), ["GB"] = (4, 4, true), ["IE"] = (4, 4, true),
    };

    private static readonly int[] PesosCcc = [1, 2, 4, 8, 5, 10, 9, 7, 3, 6];

    /// <summary>Quita espacios, guiones y puntos y pasa a mayúsculas. Null si está vacío.</summary>
    public static string? Normalizar(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return null;
        }

        var limpio = new StringBuilder(texto.Length);
        foreach (var c in texto)
        {
            if (!char.IsWhiteSpace(c) && c is not '-' and not '.')
            {
                limpio.Append(char.ToUpperInvariant(c));
            }
        }

        var r = limpio.ToString();
        return r.StartsWith("IBAN", StringComparison.Ordinal) && r.Length > 4 && char.IsLetter(r[4]) ? r[4..] : r;
    }

    /// <summary>¿Es un IBAN correcto (formato, longitud del país y dígitos de control)?</summary>
    public static bool EsValido(string? iban) => Motivo(Normalizar(iban)) is null;

    /// <summary>
    /// Normaliza y valida un IBAN opcional: vacío es correcto (null); si no es válido, devuelve un error
    /// <c>cuenta.iban_invalido</c> que dice qué falla.
    /// </summary>
    public static Resultado<string?> Revisar(string? texto)
    {
        var iban = Normalizar(texto);
        if (iban is null)
        {
            return Resultado.Ok<string?>(null);
        }

        var motivo = Motivo(iban);
        return motivo is null
            ? Resultado.Ok<string?>(iban)
            : Resultado.Fallo<string?>(Error.Validacion("cuenta.iban_invalido", $"El IBAN «{Formatear(iban)}» no es válido: {motivo}"));
    }

    /// <summary>Como <see cref="Revisar"/>, pero el IBAN es obligatorio.</summary>
    public static Resultado<string> Exigir(string? texto)
    {
        var r = Revisar(texto);
        if (r.EsFallo)
        {
            return Resultado.Fallo<string>(r.Error);
        }

        return r.Valor is null
            ? Resultado.Fallo<string>(Error.Validacion("cuenta.iban_vacio", "Escribe el IBAN de la cuenta."))
            : Resultado.Ok(r.Valor);
    }

    /// <summary>IBAN en grupos de cuatro, como se imprime («ES91 2100 0418 …»).</summary>
    public static string Formatear(string? iban)
    {
        var n = Normalizar(iban) ?? string.Empty;
        var sb = new StringBuilder(n.Length + (n.Length / 4));
        for (var i = 0; i < n.Length; i++)
        {
            if (i > 0 && i % 4 == 0)
            {
                sb.Append(' ');
            }

            sb.Append(n[i]);
        }

        return sb.ToString();
    }

    /// <summary>Código de país del IBAN (sus dos primeras letras).</summary>
    public static string? Pais(string? iban)
    {
        var n = Normalizar(iban);
        return n is { Length: >= 2 } ? n[..2] : null;
    }

    /// <summary>¿El IBAN es de un país de la zona SEPA?</summary>
    public static bool EsSepa(string? iban) => Pais(iban) is { } p && PaisesSepa.Contains(p);

    /// <summary>Código de la entidad en un IBAN español (posiciones 5 a 8); null en los demás países.</summary>
    public static string? CodigoEntidadEspanola(string? iban)
    {
        var n = Normalizar(iban);
        return n is { Length: 24 } && n.StartsWith("ES", StringComparison.Ordinal) ? n.Substring(4, 4) : null;
    }

    /// <summary>
    /// País y código de la entidad de un IBAN, en los países en que el código tiene posición fija (España, Portugal,
    /// Andorra, Francia, Mónaco, Italia, San Marino, Alemania, Austria, Suiza, Liechtenstein, Bélgica, Luxemburgo, Países
    /// Bajos, Reino Unido e Irlanda). Null en los demás o si el IBAN es demasiado corto.
    /// </summary>
    public static (string Pais, string Codigo)? Entidad(string? iban)
    {
        var n = Normalizar(iban);
        if (n is not { Length: > 4 } || !CodigosEntidad.TryGetValue(n[..2], out var e) || n.Length < e.Desde + e.Longitud)
        {
            return null;
        }

        var codigo = n.Substring(e.Desde, e.Longitud);
        return codigo.All(c => e.Letras ? c is >= 'A' and <= 'Z' : c is >= '0' and <= '9') ? (n[..2], codigo) : null;
    }

    /// <summary>¿En los IBAN de ese país se sabe dónde va el código de la entidad?</summary>
    public static bool CodigoEntidadConocido(string? pais) => pais is not null && CodigosEntidad.ContainsKey(pais.Trim().ToUpperInvariant());

    /// <summary>
    /// Normaliza y valida el código de una entidad de ese país. En los países de <see cref="Entidad"/> es obligatorio y
    /// tiene su longitud y forma («0049» en España, «30004» en Francia, «ABNA» en Países Bajos); en los demás es
    /// opcional, de hasta 11 letras o cifras.
    /// </summary>
    public static Resultado<string?> RevisarCodigoEntidad(string pais, string? texto)
    {
        ArgumentNullException.ThrowIfNull(pais);
        var codigo = string.IsNullOrWhiteSpace(texto)
            ? null
            : new string(texto.Where(c => !char.IsWhiteSpace(c)).Select(char.ToUpperInvariant).ToArray());
        if (!CodigosEntidad.TryGetValue(pais, out var e))
        {
            return codigo is null || (codigo.Length <= 11 && codigo.All(char.IsAsciiLetterOrDigit))
                ? Resultado.Ok(codigo)
                : Resultado.Fallo<string?>(Error.Validacion("entidad_bancaria.codigo_invalido", "El código de la entidad admite hasta 11 letras o cifras."));
        }

        var forma = e.Letras ? $"{e.Longitud} letras" : $"{e.Longitud} cifras";
        var donde = $"las posiciones {e.Desde + 1} a {e.Desde + e.Longitud} del IBAN";
        if (codigo is null)
        {
            return Resultado.Fallo<string?>(Error.Validacion("entidad_bancaria.codigo_requerido",
                $"Falta el código de la entidad: en {NombrePais(pais)} son {forma}, {donde}."));
        }

        return codigo.Length == e.Longitud && codigo.All(c => e.Letras ? c is >= 'A' and <= 'Z' : c is >= '0' and <= '9')
            ? Resultado.Ok<string?>(codigo)
            : Resultado.Fallo<string?>(Error.Validacion("entidad_bancaria.codigo_invalido",
                $"El código «{codigo}» no vale: en {NombrePais(pais)} el de la entidad son {forma}, {donde}."));
    }

    /// <summary>
    /// ¿Dos IBAN son de la misma entidad? En España se compara el código de entidad; en el resto, el
    /// código de banco que va tras los dígitos de control (las cuatro primeras posiciones). Sirve para
    /// saber si un cambio de cuenta es dentro del mismo banco.
    /// </summary>
    public static bool MismaEntidad(string? a, string? b)
    {
        var x = Normalizar(a);
        var y = Normalizar(b);
        if (x is null || y is null || x.Length < 8 || y.Length < 8 || !string.Equals(x[..2], y[..2], StringComparison.Ordinal))
        {
            return false;
        }

        return string.Equals(x.Substring(4, 4), y.Substring(4, 4), StringComparison.Ordinal);
    }

    private static string? Motivo(string? iban)
    {
        if (iban is null)
        {
            return "está vacío.";
        }

        if (iban.Any(c => !(c is >= 'A' and <= 'Z' or >= '0' and <= '9')))
        {
            return "solo puede llevar letras y números.";
        }

        if (iban.Length < 5 || !char.IsLetter(iban[0]) || !char.IsLetter(iban[1]) || !char.IsDigit(iban[2]) || !char.IsDigit(iban[3]))
        {
            return "debe empezar por el código del país (dos letras) y dos dígitos de control, como ES91.";
        }

        var pais = iban[..2];
        if (!Longitudes.TryGetValue(pais, out var longitud))
        {
            return $"empieza por «{pais}», que no es un país con IBAN.";
        }

        if (iban.Length != longitud)
        {
            return string.Create(CultureInfo.InvariantCulture, $"un IBAN de {NombrePais(pais)} tiene {longitud} caracteres y este tiene {iban.Length}.");
        }

        if (Mod97(iban) != 1)
        {
            return "los dígitos de control no cuadran. Revisa que esté bien copiado.";
        }

        if (pais == "ES" && !CccCorrecto(iban))
        {
            return "los dígitos de control de la cuenta (posiciones 13 y 14) no cuadran. Revisa que esté bien copiado.";
        }

        return null;
    }

    private static int Mod97(string iban)
    {
        var reordenado = iban[4..] + iban[..4];
        var numero = new StringBuilder(reordenado.Length * 2);
        foreach (var c in reordenado)
        {
            numero.Append(char.IsDigit(c) ? c.ToString() : (c - 'A' + 10).ToString(CultureInfo.InvariantCulture));
        }

        return (int)(BigInteger.Parse(numero.ToString(), CultureInfo.InvariantCulture) % 97);
    }

    // CCC español: EEEE OOOO DD NNNNNNNNNN. El primer dígito se calcula sobre «00» + entidad + oficina y
    // el segundo sobre el número de cuenta, con los pesos 1-2-4-8-5-10-9-7-3-6 y módulo 11.
    private static bool CccCorrecto(string iban)
    {
        var entidadOficina = string.Concat("00", iban.AsSpan(4, 8));
        var cuenta = iban.Substring(14, 10);
        return iban[12] - '0' == DigitoCcc(entidadOficina) && iban[13] - '0' == DigitoCcc(cuenta);
    }

    private static int DigitoCcc(string diez)
    {
        var suma = 0;
        for (var i = 0; i < 10; i++)
        {
            suma += (diez[i] - '0') * PesosCcc[i];
        }

        var r = 11 - (suma % 11);
        return r == 11 ? 0 : r == 10 ? 1 : r;
    }

    /// <summary>Nombre en español de los países más habituales en las cuentas; el código en los demás.</summary>
    public static string NombrePais(string pais) => pais switch
    {
        "ES" => "España",
        "PT" => "Portugal",
        "FR" => "Francia",
        "DE" => "Alemania",
        "IT" => "Italia",
        "NL" => "Países Bajos",
        "BE" => "Bélgica",
        "GB" => "Reino Unido",
        "IE" => "Irlanda",
        "AD" => "Andorra",
        "AT" => "Austria",
        "CH" => "Suiza",
        "LU" => "Luxemburgo",
        "MC" => "Mónaco",
        "SM" => "San Marino",
        "LI" => "Liechtenstein",
        _ => pais,
    };
}

/// <summary>Validación del código <b>BIC</b> (SWIFT): 8 u 11 caracteres, banco (4 letras), país (2 letras), plaza (2) y oficina (3, opcional).</summary>
public static class CodigoBic
{
    /// <summary>Quita espacios y pasa a mayúsculas. Null si está vacío.</summary>
    public static string? Normalizar(string? texto) =>
        string.IsNullOrWhiteSpace(texto) ? null : new string(texto.Where(c => !char.IsWhiteSpace(c)).Select(char.ToUpperInvariant).ToArray());

    /// <summary>¿Es un BIC bien formado?</summary>
    public static bool EsValido(string? bic)
    {
        var b = Normalizar(bic);
        if (b is null || b.Length is not (8 or 11))
        {
            return false;
        }

        return b.Take(6).All(c => c is >= 'A' and <= 'Z')
            && b.Skip(6).All(c => c is >= 'A' and <= 'Z' or >= '0' and <= '9');
    }

    /// <summary>Normaliza y valida un BIC opcional: vacío es correcto (null).</summary>
    public static Resultado<string?> Revisar(string? texto)
    {
        var bic = Normalizar(texto);
        if (bic is null)
        {
            return Resultado.Ok<string?>(null);
        }

        return EsValido(bic)
            ? Resultado.Ok<string?>(bic)
            : Resultado.Fallo<string?>(Error.Validacion("cuenta.bic_invalido",
                $"El BIC «{bic}» no es válido: tiene 8 u 11 caracteres (banco, país, plaza y, si acaso, oficina), como CAIXESBBXXX."));
    }
}

/// <summary>
/// Una entidad bancaria tal como se propone en una cuenta: su código en el IBAN (en España, las posiciones 5 a 8),
/// nombre, BIC y país.
/// </summary>
public sealed record EntidadBancariaConocida(string Codigo, string Nombre, string? Bic, string Pais = "ES");

/// <summary>
/// Dónde se busca la entidad de un IBAN para mostrar el banco y proponer su BIC: la lista estándar
/// (<see cref="EntidadesBancarias.Estandar"/>) o el maestro de entidades bancarias del grupo.
/// </summary>
public interface IDirectorioEntidadesBancarias
{
    /// <summary>La entidad del IBAN; null si no se conoce o está dada de baja en el maestro.</summary>
    EntidadBancariaConocida? DeIban(string? iban);
}

/// <summary>
/// Lista estándar de las entidades bancarias españolas más habituales: con ella se siembra el maestro de entidades
/// bancarias de cada grupo, y es la que se usa mientras el grupo no lo tiene. Si la entidad no está, el banco y el BIC
/// se escriben a mano (el BIC no es obligatorio en SEPA) o se da de alta en el maestro.
/// </summary>
public static class EntidadesBancarias
{
    private static readonly Dictionary<string, EntidadBancariaConocida> Espana = new EntidadBancariaConocida[]
    {
        new("0019", "Deutsche Bank", "DEUTESBBXXX"),
        new("0030", "Banesto (hoy Banco Santander)", "ESPCESMMXXX"),
        new("0031", "Banco Etcheverría", "ETCHES2GXXX"),
        new("0049", "Banco Santander", "BSCHESMMXXX"),
        new("0061", "Banca March", "BMARES2MXXX"),
        new("0065", "Barclays Bank", "BARCESMMXXX"),
        new("0073", "Openbank", "OPENESMMXXX"),
        new("0075", "Banco Popular (hoy Banco Santander)", "POPUESMMXXX"),
        new("0078", "Banca Pueyo", "BAPUES22XXX"),
        new("0081", "Banco Sabadell", "BSABESBBXXX"),
        new("0083", "Renta 4 Banco", "RENBESMMXXX"),
        new("0125", "Bancofar", "BAOFESM1XXX"),
        new("0128", "Bankinter", "BKBKESMMXXX"),
        new("0131", "Novo Banco", "BESMESMMXXX"),
        new("0138", "Bankoa", "BKOAES22XXX"),
        new("0182", "BBVA", "BBVAESMMXXX"),
        new("0186", "Banco Mediolanum", "BFIVESBBXXX"),
        new("0198", "Banco Cooperativo Español", "BCOEESMMXXX"),
        new("0216", "Targobank", "CMCIESMMXXX"),
        new("0232", "Banco Inversis", "INVLESMMXXX"),
        new("0234", "Banco Caminos", "CCOCESMMXXX"),
        new("0237", "Cajasur", "CSURES2CXXX"),
        new("0239", "EVO Banco", "EVOBESMMXXX"),
        new("0487", "Banco Mare Nostrum (hoy CaixaBank)", "GBMNESMMXXX"),
        new("1465", "ING", "INGDESMMXXX"),
        new("1474", "Citibank Europe", "CITIESMXXXX"),
        new("1491", "Triodos Bank", "TRIOESMMXXX"),
        new("1583", "Revolut Bank", "REVOESM2XXX"),
        new("2038", "Bankia (hoy CaixaBank)", "CAHMESMMXXX"),
        new("2048", "Liberbank (hoy Unicaja)", "CECAESMM048"),
        new("2080", "Abanca", "CAGLESMMXXX"),
        new("2085", "Ibercaja", "CAZRES2ZXXX"),
        new("2095", "Kutxabank", "BASKES2BXXX"),
        new("2100", "CaixaBank", "CAIXESBBXXX"),
        new("2103", "Unicaja", "UCJAES2MXXX"),
        new("3008", "Caja Rural de Navarra", "BCOEESMM008"),
        new("3009", "Caja Rural de Extremadura", "BCOEESMM009"),
        new("3017", "Caja Rural de Soria", "BCOEESMM017"),
        new("3018", "Caja Rural Regional San Agustín", "BCOEESMM018"),
        new("3023", "Caja Rural de Granada", "BCOEESMM023"),
        new("3025", "Caixa d'Enginyers", "CDENESBBXXX"),
        new("3035", "Laboral Kutxa", "CLPEES2MXXX"),
        new("3058", "Cajamar Caja Rural", "CCRIES2AXXX"),
        new("3059", "Caja Rural de Asturias", "BCOEESMM059"),
        new("3076", "Cajasiete", "BCOEESMM076"),
        new("3080", "Caja Rural de Teruel", "BCOEESMM080"),
        new("3081", "Eurocaja Rural", "BCOEESMM081"),
        new("3085", "Caja Rural de Zamora", "BCOEESMM085"),
        new("3159", "Caixa Popular", "BCOEESMM159"),
        new("3183", "Arquia Bank", "CASDESBBXXX"),
        new("3187", "Caja Rural del Sur", "BCOEESMM187"),
        new("3190", "Globalcaja", "BCOEESMM190"),
    }.ToDictionary(e => e.Codigo, StringComparer.Ordinal);

    /// <summary>La lista estándar como directorio.</summary>
    public static IDirectorioEntidadesBancarias Estandar { get; } = new DirectorioEstandar();

    /// <summary>Las entidades de la lista estándar, por código.</summary>
    public static IReadOnlyList<EntidadBancariaConocida> Lista { get; } = Espana.Values.OrderBy(e => e.Codigo, StringComparer.Ordinal).ToList();

    /// <summary>Entidad de un IBAN español de la lista estándar (null si el IBAN no es español o la entidad no está en la lista).</summary>
    public static EntidadBancariaConocida? DeIban(string? iban) =>
        CuentaIban.CodigoEntidadEspanola(iban) is { } codigo && Espana.TryGetValue(codigo, out var e) ? e : null;

    /// <summary>La entidad estándar de ese país y código (null si no está en la lista).</summary>
    public static EntidadBancariaConocida? Buscar(string pais, string? codigo) =>
        pais == "ES" && codigo is not null && Espana.TryGetValue(codigo, out var e) ? e : null;

    private sealed class DirectorioEstandar : IDirectorioEntidadesBancarias
    {
        public EntidadBancariaConocida? DeIban(string? iban) => EntidadesBancarias.DeIban(iban);
    }
}
