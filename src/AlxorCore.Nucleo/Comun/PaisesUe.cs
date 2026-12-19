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
}
