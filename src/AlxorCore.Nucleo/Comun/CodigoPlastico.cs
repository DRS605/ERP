namespace AlxorCore.Nucleo.Comun;

/// <summary>
/// El código de identificación del plástico (CIP) que da la Agencia Tributaria al inscribirse en el registro del impuesto sobre los envases
/// (art. 6 de la Orden HFP/1314/2022): ES, tres ceros, dos cifras de la oficina gestora, dos letras de la actividad, tres cifras de orden y
/// una letra de control. Hay uno por actividad: quien fabrica y además compra en otro país de la UE tiene dos.
/// </summary>
public static class CodigoPlastico
{
    public const int Longitud = 13;
    public const string Fabricante = "FP";
    public const string Adquirente = "AP";

    private static readonly string[] Actividades = [Fabricante, Adquirente, "RP"];

    // Anexo VI de la Orden HFP/1314/2022.
    private static readonly Dictionary<string, (string Codigo, string Nombre)> Oficinas = new[]
    {
        ("D01600", "Álava"), ("D02200", "Albacete"), ("D03200", "Alicante"), ("D04200", "Almería"), ("D05200", "Ávila"), ("D06200", "Badajoz"),
        ("D07200", "Illes Balears"), ("D08200", "Barcelona"), ("D09200", "Burgos"), ("D10200", "Cáceres"), ("D11200", "Cádiz"), ("D12200", "Castellón"),
        ("D13200", "Ciudad Real"), ("D14200", "Córdoba"), ("D15200", "A Coruña"), ("D16200", "Cuenca"), ("D17200", "Girona"), ("D18200", "Granada"),
        ("D19200", "Guadalajara"), ("D20600", "Guipúzcoa"), ("D21200", "Huelva"), ("D22600", "Huesca"), ("D23200", "Jaén"), ("D24200", "León"),
        ("D25200", "Lleida"), ("D26200", "La Rioja"), ("D27200", "Lugo"), ("D28200", "Madrid"), ("D29200", "Málaga"), ("D30200", "Murcia"),
        ("D31600", "Navarra"), ("D32200", "Ourense"), ("D33200", "Oviedo"), ("D34200", "Palencia"), ("D35200", "Las Palmas"), ("D36200", "Pontevedra"),
        ("D37200", "Salamanca"), ("D38200", "Santa Cruz de Tenerife"), ("D39200", "Santander"), ("D40200", "Segovia"), ("D41200", "Sevilla"),
        ("D42200", "Soria"), ("D43200", "Tarragona"), ("D44200", "Teruel"), ("D45200", "Toledo"), ("D46200", "Valencia"), ("D47200", "Valladolid"),
        ("D48600", "Vizcaya"), ("D49200", "Zamora"), ("D50200", "Zaragoza"), ("D51200", "Cartagena"), ("D52200", "Gijón"),
        ("D53200", "Jerez de la Frontera"), ("D54200", "Vigo"), ("D55200", "Ceuta"), ("D56200", "Melilla"),
    }.ToDictionary(o => o.Item1.Substring(1, 2), o => (o.Item1, o.Item2), StringComparer.Ordinal);

    /// <summary>Sin espacios ni guiones y en mayúsculas. Null si no hay nada.</summary>
    public static string? Normalizar(string? cip)
    {
        var limpio = new string((cip ?? string.Empty).Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
        return limpio.Length == 0 ? null : limpio;
    }

    /// <summary>Por qué no vale para esa actividad; null si vale. La letra de control no se comprueba: la Orden no dice cómo se calcula.</summary>
    /// <param name="cip">Ya normalizado.</param>
    public static string? MotivoNoValido(string cip, string actividad)
    {
        ArgumentNullException.ThrowIfNull(cip);
        if (cip.Length != Longitud || !cip.StartsWith("ES", StringComparison.Ordinal) || !cip[2..7].All(char.IsAsciiDigit) || !Actividades.Contains(cip[7..9])
            || !cip[9..12].All(char.IsAsciiDigit) || !char.IsAsciiLetterUpper(cip[12]))
        {
            return $"El CIP {cip} no tiene la forma de los que da la Agencia Tributaria: ES, cinco cifras, la actividad (FP o AP), tres cifras y una letra.";
        }

        return cip[7..9] != actividad && cip[7..9] != "RP"
            ? $"El CIP {cip} es de {(cip[7..9] == Fabricante ? "fabricante" : "adquirente intracomunitario")}: lleva {cip[7..9]} y aquí va el que lleva {actividad}."
            : null;
    }

    /// <summary>La oficina gestora que dio ese CIP, con su código y su provincia. Null si no se reconoce.</summary>
    public static (string Codigo, string Nombre)? Oficina(string? cip) =>
        cip is { Length: Longitud } && Oficinas.TryGetValue(cip[5..7], out var oficina) ? oficina : null;
}
