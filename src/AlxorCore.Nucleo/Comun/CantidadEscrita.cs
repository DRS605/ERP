namespace AlxorCore.Nucleo.Comun;

/// <summary>Cantidades con su unidad como se leen: «1 caja», «5 cajas», «12,5 kg». La interfaz lo hace igual (lib/unidades.ts).</summary>
public static class CantidadEscrita
{
    /// <summary>La unidad en singular o en plural. Las abreviaturas (kg, ud, m²) no cambian.</summary>
    public static string Unidad(decimal cantidad, string unidad)
    {
        ArgumentNullException.ThrowIfNull(unidad);
        if (Math.Abs(cantidad) != 1m && unidad is "par" or "mes")
        {
            return unidad + "es";
        }

        if (Math.Abs(cantidad) == 1m || unidad.Length < 4 || unidad.EndsWith('s') || !unidad.All(c => char.IsLetter(c) && char.IsLower(c)))
        {
            return unidad;
        }

        return unidad[^1] switch
        {
            'a' or 'e' or 'i' or 'o' or 'u' or 'á' or 'é' or 'ó' => unidad + "s",
            'z' => unidad[..^1] + "ces",
            'l' or 'n' or 'r' or 'd' or 'j' or 'y' => SinTildeFinal(unidad) + "es",
            _ => unidad + "s",
        };
    }

    /// <summary>La cantidad con su unidad; sin unidad, solo el número.</summary>
    public static string Con(decimal cantidad, string? unidad) =>
        string.IsNullOrWhiteSpace(unidad) ? cantidad.EnEspanol() : $"{cantidad.EnEspanol()} {Unidad(cantidad, unidad)}";

    /// <summary>«camión» → «camion»: al sumarle una sílaba la palabra pierde la tilde.</summary>
    private static string SinTildeFinal(string t)
    {
        var i = "áéíóú".IndexOf(t[^2], StringComparison.Ordinal);
        return i < 0 || t[^1] is 'j' or 'y' ? t : string.Concat(t.AsSpan(0, t.Length - 2), "aeiou".AsSpan(i, 1), t.AsSpan(t.Length - 1));
    }
}
