namespace AlxorCore.Nucleo.Comun;

/// <summary>Un domicilio como se escribe en un sobre.</summary>
public static class DomicilioEnLineas
{
    /// <summary>La calle; «CP población (provincia)»; y el país cuando no es España. Vacía si no hay nada.</summary>
    /// <param name="idioma">En el que se escribe el país. Null = en español.</param>
    public static IReadOnlyList<string> De(string? calle, string? codigoPostal, string? poblacion, string? provincia, string? pais, string? idioma = null)
    {
        var lineas = new List<string>();
        if (!string.IsNullOrWhiteSpace(calle))
        {
            lineas.Add(calle.Trim());
        }

        var localidad = string.Join(" ", new[] { codigoPostal, poblacion }.Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s!.Trim()));
        if (!string.IsNullOrWhiteSpace(provincia) && !string.Equals(provincia.Trim(), poblacion?.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            localidad = localidad.Length == 0 ? provincia.Trim() : $"{localidad} ({provincia.Trim()})";
        }

        if (localidad.Length > 0)
        {
            lineas.Add(localidad);
        }

        if (!string.IsNullOrWhiteSpace(pais) && !EsEspana(pais))
        {
            lineas.Add(NombresDePais.En(idioma, pais));
        }

        return lineas;
    }

    /// <summary>
    /// Un domicilio ya escrito, con su país en ese idioma. Es su último renglón: por su código se sabe seguro que lo es, y por su nombre, si va detrás de la
    /// calle y de la población (Granada también es un país).
    /// </summary>
    public static IReadOnlyList<string> En(string? idioma, IReadOnlyList<string> lineas)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        return lineas.Count == 0 || (lineas.Count < 3 && lineas[^1].Trim().Length != 2) ? lineas : [.. lineas.Take(lineas.Count - 1), NombresDePais.En(idioma, lineas[^1])];
    }

    /// <summary>¿Es España? Admite el código o el nombre.</summary>
    public static bool EsEspana(string pais) => pais.Trim().ToUpperInvariant() is "ES" or "ESP" or "ESPAÑA" or "ESPANA" or "SPAIN";
}
