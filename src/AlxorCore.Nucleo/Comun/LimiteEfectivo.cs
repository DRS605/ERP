namespace AlxorCore.Nucleo.Comun;

/// <summary>
/// Hasta cuánto se puede pagar en efectivo cuando una de las partes es una empresa o un profesional (Ley 7/2012, art. 7). Cuenta lo que suma la operación entera,
/// aunque solo una parte se pague en efectivo.
/// </summary>
public static class LimiteEfectivo
{
    /// <summary>Desde este importe no se puede.</summary>
    public const decimal General = 1_000m;

    /// <summary>Si paga un particular que demuestra que no tiene su domicilio fiscal en España.</summary>
    public const decimal ParticularDeFuera = 10_000m;

    public const string Metodo = "Efectivo";

    /// <summary>Por qué no se puede pagar en efectivo una operación de ese importe. Null si se puede.</summary>
    public static string? PorQueNo(decimal operacion, bool particularDeFuera = false)
    {
        var limite = particularDeFuera ? ParticularDeFuera : General;
        return Math.Abs(operacion) < limite ? null
            : $"Una operación de {Redondeo.Formatear(limite)} € o más no se puede pagar en efectivo, ni entera ni en parte (Ley 7/2012, art. 7), y esta suma {Redondeo.Formatear(operacion)} €.";
    }

    public static bool EsEfectivo(string? metodo) => string.Equals(metodo?.Trim(), Metodo, StringComparison.OrdinalIgnoreCase);
}
