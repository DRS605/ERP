namespace AlxorCore.Nucleo.Comun;

/// <summary>Una divisa del catálogo (código ISO 4217, nombre y número de decimales habituales).</summary>
public sealed record DivisaInfo(string Codigo, string Nombre, int Decimales);

/// <summary>
/// Catálogo de divisas admitidas. La moneda funcional del ERP es el <b>euro</b> (EUR); el resto son
/// divisas extranjeras que requieren un tipo de cambio para convertirse a euros.
/// </summary>
public static class DivisasConocidas
{
    public const string Euro = "EUR";

    /// <summary>Las que publica el Banco Central Europeo y las de otros países a los que se vende desde España.</summary>
    public static readonly IReadOnlyList<DivisaInfo> Todas =
    [
        new("EUR", "Euro", 2),
        new("USD", "Dólar estadounidense", 2),
        new("GBP", "Libra esterlina", 2),
        new("CHF", "Franco suizo", 2),
        new("PLN", "Esloti polaco", 2),
        new("CZK", "Corona checa", 2),
        new("HUF", "Forinto húngaro", 2),
        new("RON", "Leu rumano", 2),
        new("SEK", "Corona sueca", 2),
        new("NOK", "Corona noruega", 2),
        new("DKK", "Corona danesa", 2),
        new("MAD", "Dírham marroquí", 2),
        new("DZD", "Dinar argelino", 2),
        new("EGP", "Libra egipcia", 2),
        new("TRY", "Lira turca", 2),
        new("ILS", "Séquel israelí", 2),
        new("AED", "Dírham de los Emiratos", 2),
        new("SAR", "Rial saudí", 2),
        new("QAR", "Rial catarí", 2),
        new("RUB", "Rublo ruso", 2),
        new("UAH", "Grivna ucraniana", 2),
        new("CAD", "Dólar canadiense", 2),
        new("MXN", "Peso mexicano", 2),
        new("BRL", "Real brasileño", 2),
        new("ARS", "Peso argentino", 2),
        new("COP", "Peso colombiano", 2),
        new("PEN", "Sol peruano", 2),
        new("CNY", "Yuan chino", 2),
        new("HKD", "Dólar de Hong Kong", 2),
        new("JPY", "Yen japonés", 0),
        new("KRW", "Won surcoreano", 0),
        new("SGD", "Dólar de Singapur", 2),
        new("MYR", "Ringgit malayo", 2),
        new("THB", "Bat tailandés", 2),
        new("IDR", "Rupia indonesia", 2),
        new("PHP", "Peso filipino", 2),
        new("INR", "Rupia india", 2),
        new("AUD", "Dólar australiano", 2),
        new("NZD", "Dólar neozelandés", 2),
        new("ZAR", "Rand sudafricano", 2),
        new("ISK", "Corona islandesa", 0),
    ];

    private static readonly Dictionary<string, DivisaInfo> PorCodigo = Todas.ToDictionary(d => d.Codigo, StringComparer.OrdinalIgnoreCase);

    public static bool EsConocida(string? codigo) => Buscar(codigo) is not null;

    public static bool EsEuro(string? codigo) => string.Equals(codigo?.Trim(), Euro, StringComparison.OrdinalIgnoreCase);

    public static bool EsLaMisma(string? una, string? otra) => string.Equals(una?.Trim(), otra?.Trim(), StringComparison.OrdinalIgnoreCase);

    public static string? Normalizar(string? codigo) => Buscar(codigo)?.Codigo;

    /// <summary>La del código, sin mirar mayúsculas ni espacios. Null si no está en el catálogo.</summary>
    public static DivisaInfo? Buscar(string? codigo) => string.IsNullOrWhiteSpace(codigo) ? null : PorCodigo.GetValueOrDefault(codigo.Trim());
}

/// <summary>
/// El tipo de cambio se guarda como los euros que vale una unidad de la divisa y se lee también al revés, como lo publica el Banco Central Europeo: las unidades
/// que se dan por un euro.
/// </summary>
public static class TasaDeCambio
{
    /// <summary>Con menos, un cambio puesto como «1.700 pesos por euro» no volvería a leerse igual.</summary>
    public const int Decimales = 14;

    /// <summary>Con cuántos se lee el cambio al revés.</summary>
    public const int DecimalesPorEuro = 6;

    /// <summary>Los euros que vale una unidad cuando por un euro se dan tantas.</summary>
    public static decimal DePorEuro(decimal porEuro) => Redondear(1m / porEuro);

    /// <summary>Cuántas unidades se dan por un euro cuando una vale tantos euros.</summary>
    public static decimal PorEuro(decimal tasaEur) => tasaEur > 0m ? Math.Round(1m / tasaEur, DecimalesPorEuro, MidpointRounding.AwayFromZero) : 0m;

    /// <summary>Ninguna moneda vale tantos euros.</summary>
    public const decimal Maxima = 1_000_000m;

    /// <summary>
    /// ¿Se aleja demasiado de otro? Se mueve más de una cuarta parte, o se parece más al otro puesto al revés que al otro: un dólar a 0,92 por euro cuando está a 1,08.
    /// </summary>
    public static bool SeAleja(decimal tasaEur, decimal otra)
    {
        var salto = Math.Abs((tasaEur / otra) - 1m);
        return salto > 0.25m || (salto > 0.05m && Math.Abs((tasaEur * otra) - 1m) < salto / 2m);
    }

    /// <summary>
    /// El precio de una unidad que resulta de un cambio, con los decimales de un precio. El que ya era exacto —el de una tarifa en esa misma moneda, que pasa por
    /// el euro y vuelve— se queda con los suyos.
    /// </summary>
    public static decimal PrecioConvertido(decimal precio)
    {
        var exacto = Redondeo.PrecioLinea(precio);
        return Math.Abs(precio - exacto) < 0.00000001m ? exacto : Redondeo.Precio(precio);
    }

    public static decimal Redondear(decimal tasaEur) => Math.Round(tasaEur, Decimales, MidpointRounding.AwayFromZero);
}
