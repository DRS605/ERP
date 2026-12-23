namespace AlxorCore.Nucleo.Comun;

/// <summary>Un domicilio como se escribe en un sobre.</summary>
public static class DomicilioEnLineas
{
    /// <summary>La calle; «CP población (provincia)»; y el país cuando no es España. Vacía si no hay nada.</summary>
    public static IReadOnlyList<string> De(string? calle, string? codigoPostal, string? poblacion, string? provincia, string? pais)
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
            lineas.Add(pais.Trim().ToUpperInvariant());
        }

        return lineas;
    }

    /// <summary>¿Es España? Admite el código o el nombre.</summary>
    public static bool EsEspana(string pais) => pais.Trim().ToUpperInvariant() is "ES" or "ESP" or "ESPAÑA" or "ESPANA" or "SPAIN";
}
