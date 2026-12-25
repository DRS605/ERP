namespace AlxorCore.Nucleo.Comun;

/// <summary>Un importe escrito con palabras, como lo llevan los pagarés, los cheques y los recibos: «mil doscientos euros con cincuenta céntimos».</summary>
public static class NumeroEnLetras
{
    private static readonly string[] HastaVeintinueve =
    [
        "cero", "uno", "dos", "tres", "cuatro", "cinco", "seis", "siete", "ocho", "nueve", "diez", "once", "doce", "trece", "catorce", "quince", "dieciséis", "diecisiete", "dieciocho",
        "diecinueve", "veinte", "veintiuno", "veintidós", "veintitrés", "veinticuatro", "veinticinco", "veintiséis", "veintisiete", "veintiocho", "veintinueve",
    ];

    private static readonly string[] Decenas = ["", "", "", "treinta", "cuarenta", "cincuenta", "sesenta", "setenta", "ochenta", "noventa"];

    private static readonly string[] Centenas = ["", "ciento", "doscientos", "trescientos", "cuatrocientos", "quinientos", "seiscientos", "setecientos", "ochocientos", "novecientos"];

    private const long Millon = 1_000_000;

    /// <summary>El mayor importe que se puede escribir.</summary>
    public const decimal Maximo = 999_999_999_999.99m;

    /// <summary>«mil doscientos treinta y cuatro euros con cincuenta céntimos». Null si es demasiado grande.</summary>
    /// <param name="unidad">El nombre de la moneda en plural. Null = euros.</param>
    public static string? Importe(decimal valor, string? unidad = null)
    {
        var redondeado = Redondeo.Dos(Math.Abs(valor));
        if (redondeado > Maximo)
        {
            return null;
        }

        var entero = (long)decimal.Truncate(redondeado);
        var centimos = (long)((redondeado - entero) * 100m);
        var moneda = unidad is null ? entero == 1 ? "euro" : "euros" : unidad.Trim();
        var de = entero >= Millon && entero % Millon == 0 ? "de " : string.Empty;
        var texto = $"{Entero(entero, delanteDeNombre: true)} {de}{moneda}";
        if (centimos > 0)
        {
            texto += $" con {Entero(centimos, delanteDeNombre: true)} {(centimos == 1 ? "céntimo" : "céntimos")}";
        }

        return valor < 0m && redondeado > 0m ? $"menos {texto}" : texto;
    }

    /// <summary>Un número entero sin signo, con palabras.</summary>
    /// <param name="delanteDeNombre">Si le sigue lo que cuenta: «veintiún euros», y no «veintiuno euros».</param>
    public static string Entero(long numero, bool delanteDeNombre = false)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(numero);
        return numero switch
        {
            1 when delanteDeNombre => "un",
            21 when delanteDeNombre => "veintiún",
            < 30 => HastaVeintinueve[numero],
            < 100 => numero % 10 == 0 ? Decenas[numero / 10] : $"{Decenas[numero / 10]} y {Entero(numero % 10, delanteDeNombre)}",
            100 => "cien",
            < 1000 => Con(Centenas[numero / 100], numero % 100, delanteDeNombre),
            < Millon => Con(numero / 1000 == 1 ? "mil" : $"{Entero(numero / 1000, delanteDeNombre: true)} mil", numero % 1000, delanteDeNombre),
            _ => Con(numero / Millon == 1 ? "un millón" : $"{Entero(numero / Millon, delanteDeNombre: true)} millones", numero % Millon, delanteDeNombre),
        };
    }

    private static string Con(string delante, long resto, bool delanteDeNombre) => resto == 0 ? delante : $"{delante} {Entero(resto, delanteDeNombre)}";
}
