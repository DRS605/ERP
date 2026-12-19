using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Nucleo.Comun;

/// <summary>Clase de un NIF español válido.</summary>
public enum ClaseNif
{
    /// <summary>DNI: 8 cifras y letra (persona física española).</summary>
    Dni = 1,

    /// <summary>NIE: X, Y o Z, 7 cifras y letra (persona física extranjera residente).</summary>
    Nie = 2,

    /// <summary>NIF de entidad (antiguo CIF): letra de forma jurídica, 7 cifras y carácter de control.</summary>
    Cif = 3,

    /// <summary>NIF especial de persona física (K, L o M, 7 cifras y letra): menores, no residentes sin NIE…</summary>
    Especial = 4,
}

/// <summary>
/// Número de identificación fiscal español (NIF/DNI, NIE, CIF o NIF especial K/L/M) válido y
/// normalizado (mayúsculas, sin espacios). Value object: valida el dígito/letra de control en la creación.
/// </summary>
public sealed record Nif
{
    private const string LetrasDni = "TRWAGMYFPDXBNJZSQVHLCKE";
    private const string LetrasControlCif = "JABCDEFGHI";

    private Nif(string valor) => Valor = valor;

    /// <summary>Valor normalizado del NIF.</summary>
    public string Valor { get; }

    /// <summary>Reconstruye un <see cref="Nif"/> ya validado (rehidratación desde la base de datos).</summary>
    public static Nif Rehidratar(string valor) => new(valor);

    public static Resultado<Nif> Crear(string? entrada)
    {
        if (string.IsNullOrWhiteSpace(entrada))
        {
            return Resultado.Fallo<Nif>(Error.Validacion("nif.vacio", "El NIF es obligatorio."));
        }

        var v = entrada.Trim().ToUpperInvariant().Replace(" ", string.Empty, StringComparison.Ordinal).Replace("-", string.Empty, StringComparison.Ordinal);

        if (Clasificar(v) is not null)
        {
            return Resultado.Ok(new Nif(v));
        }

        return Resultado.Fallo<Nif>(Error.Validacion("nif.invalido", "El NIF/CIF no es válido."));
    }

    /// <summary>
    /// Clase del NIF si es un NIF español válido (con su letra o dígito de control correctos); null si
    /// no lo es. Acepta espacios, guiones, puntos y barras, y minúsculas.
    /// </summary>
    public static ClaseNif? Clasificar(string? entrada)
    {
        var v = Compactar(entrada);
        if (v.Length != 9)
        {
            return null;
        }

        if (EsDniValido(v))
        {
            return ClaseNif.Dni;
        }

        if (EsNieValido(v))
        {
            return ClaseNif.Nie;
        }

        if (EsEspecialValido(v))
        {
            return ClaseNif.Especial;
        }

        return EsCifValido(v) ? ClaseNif.Cif : null;
    }

    /// <summary>Deja solo letras y cifras, en mayúsculas (quita espacios, guiones, puntos, barras…).</summary>
    public static string Compactar(string? entrada) =>
        string.IsNullOrWhiteSpace(entrada) ? string.Empty : new string(entrada.Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();

    private static bool EsEspecialValido(string v)
    {
        if (v.Length != 9 || !"KLM".Contains(v[0], StringComparison.Ordinal) || !v[1..8].All(char.IsDigit) || !char.IsLetter(v[8]))
        {
            return false;
        }

        var numero = int.Parse(v[1..8], System.Globalization.CultureInfo.InvariantCulture);
        return LetrasDni[numero % 23] == v[8];
    }

    private static bool EsDniValido(string v)
    {
        if (v.Length != 9 || !v[..8].All(char.IsDigit) || !char.IsLetter(v[8]))
        {
            return false;
        }

        var numero = int.Parse(v[..8], System.Globalization.CultureInfo.InvariantCulture);
        return LetrasDni[numero % 23] == v[8];
    }

    private static bool EsNieValido(string v)
    {
        if (v.Length != 9 || !"XYZ".Contains(v[0], StringComparison.Ordinal) || !v[1..8].All(char.IsDigit) || !char.IsLetter(v[8]))
        {
            return false;
        }

        var prefijo = v[0] switch { 'X' => "0", 'Y' => "1", _ => "2" };
        var numero = int.Parse(prefijo + v[1..8], System.Globalization.CultureInfo.InvariantCulture);
        return LetrasDni[numero % 23] == v[8];
    }

    private static bool EsCifValido(string v)
    {
        if (v.Length != 9 || !"ABCDEFGHJNPQRSUVW".Contains(v[0], StringComparison.Ordinal) || !v[1..8].All(char.IsDigit))
        {
            return false;
        }

        var suma = 0;
        for (var i = 1; i <= 7; i++)
        {
            var digito = v[i] - '0';
            if (i % 2 == 1)
            {
                // Posiciones impares (1,3,5,7): se duplican y se suman sus cifras.
                digito *= 2;
                digito = (digito / 10) + (digito % 10);
            }

            suma += digito;
        }

        var control = (10 - (suma % 10)) % 10;
        var caracterControl = v[8];

        // El control puede expresarse como dígito o como letra según el tipo de organización.
        return caracterControl == (char)('0' + control) || caracterControl == LetrasControlCif[control];
    }

    public override string ToString() => Valor;
}
