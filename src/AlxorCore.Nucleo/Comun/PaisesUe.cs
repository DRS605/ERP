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

    /// <summary>Código de país en mayúsculas y en la forma del IVA (GR → EL). Vacío si no hay.</summary>
    public static string Normalizar(string? pais)
    {
        var p = string.IsNullOrWhiteSpace(pais) ? string.Empty : pais.Trim().ToUpperInvariant();
        return p == "GR" ? "EL" : p;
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
