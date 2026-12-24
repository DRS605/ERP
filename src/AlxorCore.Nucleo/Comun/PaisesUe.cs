namespace AlxorCore.Nucleo.Comun;

/// <summary>
/// Estados miembros de la UE a efectos del IVA intracomunitario (VIES, modelo 349, SII), con los
/// códigos que usa la AEAT: Grecia es <c>EL</c> (no GR) e Irlanda del Norte <c>XI</c> (mercancías).
/// </summary>
public static class PaisesUe
{
    private static readonly HashSet<string> Codigos = new(StringComparer.Ordinal)
    {
        "AT", "BE", "BG", "CY", "CZ", "DE", "DK", "EE", "EL", "ES", "FI", "FR", "HR", "HU", "IE", "IT",
        "LT", "LU", "LV", "MT", "NL", "PL", "PT", "RO", "SE", "SI", "SK", "XI",
    };

    /// <summary>Todos, España incluida, con los dos códigos de Grecia: para buscarlos en una base de datos.</summary>
    public static IEnumerable<string> Todos => Codigos.Append("GR");

    /// <summary>Código de país en mayúsculas y en la forma del IVA (GR → EL). Vacío si no hay.</summary>
    public static string Normalizar(string? pais)
    {
        var p = string.IsNullOrWhiteSpace(pais) ? string.Empty : pais.Trim().ToUpperInvariant();
        return p == "GR" ? "EL" : p;
    }

    /// <summary>Código ISO del país: el del IVA salvo Grecia, que para todo lo demás es <c>GR</c>. Vacío si no hay.</summary>
    public static string Iso(string? pais)
    {
        var p = Normalizar(pais);
        return p == "EL" ? "GR" : p;
    }

    /// <summary>¿Es un Estado miembro (España incluida)? Acepta GR como EL.</summary>
    public static bool Contiene(string? pais) => Codigos.Contains(Normalizar(pais));

    /// <summary>
    /// ¿Trae la mercancía de otro Estado miembro? Lo dice el prefijo de su NIF-IVA, si lo lleva, o su país. Sin ninguno se entiende España.
    /// </summary>
    public static bool EsDeOtroEstado(string? pais, string? nifIva)
    {
        var nif = nifIva?.Trim() ?? string.Empty;
        var prefijo = Normalizar(nif.Length > 2 ? nif[..2] : null);
        var suyo = Codigos.Contains(prefijo) ? prefijo : Normalizar(pais);
        return suyo != "ES" && Codigos.Contains(suyo);
    }

    /// <summary>
    /// NIF-IVA de un operador de otro Estado miembro, como lo escribe el VIES: el código del país y el número, sin separadores. El país
    /// sale de su prefijo o, si se escribió sin él, del de la ficha. Null si no hay o si no es de otro Estado (España o fuera de la UE).
    /// </summary>
    public static string? NifIvaDeOtroEstado(string? nifIva, string? pais)
    {
        var limpio = Nif.Compactar(nifIva);
        if (limpio.Length < 3)
        {
            return null;
        }

        var conPrefijo = char.IsAsciiLetter(limpio[0]) && char.IsAsciiLetter(limpio[1]);
        var suyo = Normalizar(conPrefijo ? limpio[..2] : pais);
        return suyo != "ES" && Contiene(suyo) ? suyo + (conPrefijo ? limpio[2..] : limpio) : null;
    }

    /// <summary>
    /// ¿Un domicilio está fuera del territorio de aplicación del IVA de la UE? Un país de fuera de la UE, o
    /// Canarias (CP 35 y 38), Ceuta (51) y Melilla (52). Sin país se entiende España.
    /// </summary>
    public static bool FueraDelTerritorioIva(string? pais, string? codigoPostal)
    {
        var codigo = Normalizar(pais);
        if (codigo.Length > 0 && codigo != "ES")
        {
            return !Contiene(codigo);
        }

        var cp = codigoPostal?.Trim() ?? string.Empty;
        return cp.Length >= 2 && cp[..2] is "35" or "38" or "51" or "52";
    }
}
