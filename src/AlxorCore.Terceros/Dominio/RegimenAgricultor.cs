using AlxorCore.Nucleo.Comun;

namespace AlxorCore.Terceros.Dominio;

/// <summary>Régimen de IVA del agricultor en lo que vende a la empresa.</summary>
public enum RegimenAgricultor
{
    /// <summary>
    /// Régimen especial de la agricultura, ganadería y pesca (REAGP, art. 124-134 bis LIVA): no repercute IVA; la
    /// empresa le paga la compensación a tanto alzado (12 % agrícola o forestal, 10,5 % ganadera o pesquera) y le
    /// expide el recibo.
    /// </summary>
    Reagp = 1,

    /// <summary>Régimen general: repercute IVA (4 % frutas y hortalizas, 10 % otros productos agrarios).</summary>
    General = 2,
}

/// <summary>Reglas fiscales del agricultor: quién puede estar en el REAGP, qué retención se le propone y qué impuesto lleva.</summary>
public static class FiscalAgricultor
{
    /// <summary>Compensación agrícola o forestal del REAGP: la que se propone en un agricultor nuevo.</summary>
    public const string CompensacionAgricola = "REAGP12";

    /// <summary>IVA de las frutas y hortalizas: el que se propone a un agricultor en régimen general.</summary>
    public const string IvaFrutasHortalizas = "IVA4";

    /// <summary>
    /// Letras del NIF de las entidades que no pueden estar en el REAGP (art. 124.Dos LIVA): sociedades anónimas (A),
    /// limitadas (B), colectivas (C), comanditarias (D), cooperativas (F) y sociedades agrarias de transformación (V).
    /// </summary>
    private const string LetrasExcluidasReagp = "ABCDFV";

    /// <summary>¿El NIF es de una sociedad mercantil, una cooperativa o una SAT (excluidas del REAGP)?</summary>
    public static bool ExcluidoDelReagp(string? nif)
    {
        var limpio = nif?.Trim().ToUpperInvariant();
        if (string.IsNullOrEmpty(limpio))
        {
            return false;
        }

        // Un NIF con prefijo de país (ES…) se mira por su primera letra tras el prefijo.
        if (limpio.Length > 9 && limpio.StartsWith("ES", StringComparison.Ordinal))
        {
            limpio = limpio[2..];
        }

        return LetrasExcluidasReagp.Contains(limpio[0], StringComparison.Ordinal);
    }

    /// <summary>Impuesto que se propone para el régimen: la compensación agrícola en el REAGP o el IVA de la fruta en el general.</summary>
    public static string ImpuestoPropuesto(RegimenAgricultor regimen) =>
        regimen == RegimenAgricultor.Reagp ? CompensacionAgricola : IvaFrutasHortalizas;

    /// <summary>¿Es una clave de retención de actividades agrarias o en módulos (clave H del 190: H01…H04)?</summary>
    public static bool EsClaveAgraria(ClaveRetencion clave) =>
        string.Equals(clave?.Clave, "H", StringComparison.Ordinal);

    /// <summary>
    /// Porcentaje de retención de cada subclave H (art. 95.4.2º y 95.6.2º RIRPF): 2 % en las actividades agrícolas o
    /// ganaderas (H01) y forestales (H03); 1 % en el engorde de porcino y avicultura (H02) y en módulos (H04).
    /// </summary>
    public static decimal PorcentajePropuesto(string? codigoClave) => codigoClave switch
    {
        "H02" or "H04" => 1m,
        "H01" or "H03" => 2m,
        _ => 0m,
    };
}
