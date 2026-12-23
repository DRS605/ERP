namespace AlxorCore.Nucleo.Comun;

/// <summary>Qué clase de producto es a efectos del impuesto sobre los envases de plástico no reutilizables (art. 68.1 de la Ley 7/2022).</summary>
public enum ClavePlastico
{
    /// <summary>a) Un envase: bandeja, bolsa, botella, film, caja… vacío o con la mercancía dentro.</summary>
    Envase = 1,

    /// <summary>b) Plástico semielaborado para hacer envases: preformas, láminas termoplásticas.</summary>
    Semielaborado = 2,

    /// <summary>c) Lo que cierra, presenta o permite comercializar el envase: tapas, precintos, asas, etiquetas.</summary>
    Cierre = 3,
}

/// <summary>Si el plástico de un artículo tributa o por qué no (arts. 73 y 75 de la Ley 7/2022).</summary>
public enum RegimenPlastico
{
    /// <summary>Sujeto y no exento.</summary>
    Sujeto = 1,

    /// <summary>No sujeto: pinturas, tintas, lacas y adhesivos que se incorporan al envase (art. 73.c).</summary>
    PinturasYAdhesivos = 2,

    /// <summary>No sujeto: sirve para contener o proteger mercancía, pero no se entrega con ella (art. 73.d).</summary>
    NoSeEntregaConMercancia = 3,

    /// <summary>Exento: para medicamentos, productos sanitarios, usos médicos o residuos sanitarios peligrosos (art. 75.a).</summary>
    Sanitario = 4,

    /// <summary>Exento: rollos de plástico para ensilar forrajes o cereales (art. 75.c).</summary>
    Ensilado = 5,

    /// <summary>Exento: semielaborado o cierre que no se va a usar en envases (art. 75.g).</summary>
    OtroDestino = 6,

    /// <summary>No sujeto: el fabricante lo envía fuera de España (art. 73.b). Lo pone la venta, no la ficha.</summary>
    EnviadoFuera = 7,

    // Los que siguen dependen de lo que pasa con el producto: los pone la declaración del impuesto, no la ficha ni la venta.

    /// <summary>No sujeto: se estropeó o se destruyó antes de entregarlo (art. 73.a).</summary>
    PerdidoAntesDeEntregar = 8,

    /// <summary>Exento: envase que llegó de otro país de la UE con medicamentos o productos sanitarios dentro (art. 75.b).</summary>
    TraidoConSanitarios = 9,

    /// <summary>Exento: traído de la UE y enviado fuera antes de acabar el plazo de su declaración (art. 75.d).</summary>
    ReenviadoFuera = 10,

    /// <summary>Exento: traído de la UE y estropeado o destruido antes de acabar el plazo de su declaración (art. 75.e).</summary>
    DestruidoEnPlazo = 11,

    /// <summary>Exento: los envases traídos de la UE ese mes no pasan de 5 kg de plástico no reciclado (art. 75.f).</summary>
    HastaCincoKilos = 12,
}

/// <summary>
/// Impuesto especial sobre los envases de plástico no reutilizables (Ley 7/2022, arts. 67 a 83): lo paga quien fabrica, importa o trae de
/// otro país de la UE los envases, a tanto por kilo de plástico no reciclado. El fabricante lo repercute en su primera venta, aparte en la
/// factura; quien revende informa de él si el cliente se lo pide.
/// </summary>
public static class ImpuestoPlastico
{
    /// <summary>Euros por kilo de plástico no reciclado (art. 78).</summary>
    public const decimal EurosPorKg = 0.45m;

    /// <summary>Se aplica desde el 1 de enero de 2023.</summary>
    public static readonly DateOnly EnVigorDesde = new(2023, 1, 1);

    public const string Nombre = "Impuesto especial sobre los envases de plástico no reutilizables";

    /// <summary>La cuota de esos kilos de plástico no reciclado.</summary>
    public static decimal Cuota(decimal kgNoReciclado) => Redondeo.Dos(Kg(kgNoReciclado) * EurosPorKg);

    /// <summary>Los kilos se declaran con tres decimales.</summary>
    public static decimal Kg(decimal kg) => Math.Round(kg, 3, MidpointRounding.AwayFromZero);

    /// <summary>La letra del artículo 68.1 con la que se declara.</summary>
    public static string Letra(ClavePlastico clave) => clave switch
    {
        ClavePlastico.Envase => "a",
        ClavePlastico.Semielaborado => "b",
        _ => "c",
    };

    /// <summary>¿Puede ponerlo la ficha de un artículo de esa clase? El otro destino no es para envases, y el envío fuera depende de la venta.</summary>
    public static bool ValeParaFicha(RegimenPlastico regimen, ClavePlastico clave) =>
        regimen is RegimenPlastico.Sujeto or RegimenPlastico.PinturasYAdhesivos or RegimenPlastico.NoSeEntregaConMercancia or RegimenPlastico.Sanitario or RegimenPlastico.Ensilado
        || (regimen == RegimenPlastico.OtroDestino && clave != ClavePlastico.Envase);

    /// <summary>¿Puede declararlo un cliente porque lo destina a eso (art. 75.a y 75.g)?</summary>
    public static bool ValeParaCliente(RegimenPlastico regimen) => regimen is RegimenPlastico.Sanitario or RegimenPlastico.OtroDestino;

    public static bool EsNoSujeto(RegimenPlastico regimen) =>
        regimen is RegimenPlastico.PinturasYAdhesivos or RegimenPlastico.NoSeEntregaConMercancia or RegimenPlastico.EnviadoFuera or RegimenPlastico.PerdidoAntesDeEntregar;

    /// <summary>El artículo de la ley por el que no tributa, como se cita en la factura: «75.a).1.º». Null si tributa.</summary>
    public static string? ArticuloLey(RegimenPlastico regimen, ClavePlastico clave) => regimen switch
    {
        RegimenPlastico.PinturasYAdhesivos => "73.c)",
        RegimenPlastico.NoSeEntregaConMercancia => "73.d)",
        RegimenPlastico.EnviadoFuera => "73.b)",
        RegimenPlastico.Sanitario => $"75.a).{(int)clave}.º",
        RegimenPlastico.Ensilado => "75.c)",
        RegimenPlastico.OtroDestino => clave == ClavePlastico.Cierre ? "75.g).2.º" : "75.g).1.º",
        RegimenPlastico.PerdidoAntesDeEntregar => "73.a)",
        RegimenPlastico.TraidoConSanitarios => "75.b)",
        RegimenPlastico.ReenviadoFuera => "75.d)",
        RegimenPlastico.DestruidoEnPlazo => "75.e)",
        RegimenPlastico.HastaCincoKilos => "75.f)",
        _ => null,
    };
}
