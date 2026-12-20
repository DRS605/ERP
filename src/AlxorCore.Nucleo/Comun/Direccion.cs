using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Nucleo.Comun;

/// <summary>Dirección postal. Value object sencillo; todos los campos son opcionales salvo el país (ES por defecto).</summary>
public sealed record Direccion(string Calle, string CodigoPostal, string Poblacion, string Provincia, string Pais)
{
    public static Direccion Crear(string? calle, string? codigoPostal, string? poblacion, string? provincia, string? pais = "ES") =>
        new(
            (calle ?? string.Empty).Trim(),
            (codigoPostal ?? string.Empty).Trim(),
            (poblacion ?? string.Empty).Trim(),
            (provincia ?? string.Empty).Trim(),
            string.IsNullOrWhiteSpace(pais) ? "ES" : pais.Trim().ToUpperInvariant());

    /// <summary>Dirección vacía (solo país España).</summary>
    public static Direccion Vacia => new(string.Empty, string.Empty, string.Empty, string.Empty, "ES");

    /// <summary>
    /// Revisa una dirección española: el código postal ha de tener 5 cifras y una provincia existente
    /// (01–52), y si falta la provincia se rellena con la del código postal. Con <paramref name="validar"/>
    /// a false (datos antiguos que no se han tocado) solo completa la provincia, sin rechazar nada. Las
    /// direcciones de otros países se dejan como están.
    /// </summary>
    public Resultado<Direccion> Completar(bool validar = true)
    {
        if (Pais != "ES" || CodigoPostal.Length == 0)
        {
            return Resultado.Ok(this);
        }

        var cp = CodigosPostales.Compactar(CodigoPostal);
        var provincia = CodigosPostales.ProvinciaDe(cp);
        if (provincia is null)
        {
            return validar
                ? Resultado.Fallo<Direccion>(Error.Validacion("direccion.cp_invalido", $"El código postal «{CodigoPostal}» no es válido en España: son 5 cifras y empieza por 01 a 52 (la provincia)."))
                : Resultado.Ok(this);
        }

        return Resultado.Ok(this with { CodigoPostal = cp, Provincia = Provincia.Length == 0 ? provincia : Provincia });
    }

    /// <summary>¿Cambia el código postal o el país respecto a otra dirección? (para validar solo lo que se toca).</summary>
    public bool CambiaCodigoPostal(Direccion? anterior) =>
        anterior is null
        || !string.Equals(CodigosPostales.Compactar(CodigoPostal), CodigosPostales.Compactar(anterior.CodigoPostal), StringComparison.Ordinal)
        || !string.Equals(Pais, anterior.Pais, StringComparison.Ordinal);

    /// <summary>Texto de una línea: «calle, CP población (provincia), país».</summary>
    public string EnUnaLinea()
    {
        var lugar = string.Join(" ", new[] { CodigoPostal, Poblacion }.Where(s => s.Length > 0));
        if (Provincia.Length > 0 && !string.Equals(Provincia, Poblacion, StringComparison.OrdinalIgnoreCase))
        {
            lugar = lugar.Length > 0 ? $"{lugar} ({Provincia})" : Provincia;
        }

        var partes = new List<string>();
        if (Calle.Length > 0)
        {
            partes.Add(Calle);
        }

        if (lugar.Length > 0)
        {
            partes.Add(lugar);
        }

        if (Pais != "ES")
        {
            partes.Add(Pais);
        }

        return string.Join(", ", partes);
    }
}
