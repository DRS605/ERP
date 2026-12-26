namespace AlxorCore.Nucleo.Comun;

/// <summary>Incoterms 2020 (Cámara de Comercio Internacional): condición de entrega de una venta o compra.</summary>
public static class Incoterms
{
    /// <summary>Código y nombre de cada Incoterm 2020, en el orden en que se suelen presentar.</summary>
    public static readonly IReadOnlyDictionary<string, string> Todos = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["EXW"] = "En fábrica",
        ["FCA"] = "Franco transportista",
        ["CPT"] = "Transporte pagado hasta",
        ["CIP"] = "Transporte y seguro pagados hasta",
        ["DAP"] = "Entregada en un punto",
        ["DPU"] = "Entregada y descargada",
        ["DDP"] = "Entregada con derechos pagados",
        ["FAS"] = "Franco al costado del buque",
        ["FOB"] = "Franco a bordo",
        ["CFR"] = "Coste y flete",
        ["CIF"] = "Coste, seguro y flete",
    };

    /// <summary>Los códigos admitidos, sin distinguir mayúsculas.</summary>
    public static readonly IReadOnlySet<string> Codigos = new HashSet<string>(Todos.Keys, StringComparer.OrdinalIgnoreCase);

    /// <summary>Solo marítimos o fluviales (FAS, FOB, CFR, CIF).</summary>
    public static bool EsMaritimo(string codigo) => codigo is "FAS" or "FOB" or "CFR" or "CIF";

    /// <summary>Código en mayúsculas y sin espacios; null si está vacío.</summary>
    public static string? Normalizar(string? codigo) => string.IsNullOrWhiteSpace(codigo) ? null : codigo.Trim().ToUpperInvariant();

    /// <summary>¿Es un Incoterm 2020 (o está vacío)?</summary>
    public static bool EsValido(string? codigo) => codigo is null || Todos.ContainsKey(codigo);
}

/// <summary>Modalidad de transporte en la frontera, con los códigos de la declaración Intrastat y del documento único administrativo.</summary>
public static class ModosTransporte
{
    public static readonly IReadOnlyDictionary<string, string> Todos = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["1"] = "Marítimo",
        ["2"] = "Ferrocarril",
        ["3"] = "Carretera",
        ["4"] = "Aéreo",
        ["5"] = "Envío postal",
        ["7"] = "Instalación de transporte fija",
        ["8"] = "Navegación interior",
        ["9"] = "Autopropulsión",
    };

    public static bool EsValido(string? codigo) => codigo is null || Todos.ContainsKey(codigo);
}

/// <summary>Naturaleza de la transacción de la declaración Intrastat (Reglamento de Ejecución (UE) 2020/1197).</summary>
public static class NaturalezasTransaccion
{
    /// <summary>La que se declara si no se indica otra.</summary>
    public const string Compraventa = "11";

    public static readonly IReadOnlyDictionary<string, string> Todas = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["11"] = "Compraventa en firme",
        ["12"] = "Venta directa a consumidores particulares",
        ["21"] = "Devolución de mercancías",
        ["22"] = "Sustitución de mercancías devueltas",
        ["23"] = "Sustitución de mercancías no devueltas",
        ["31"] = "Movimiento a un almacén o desde él",
        ["32"] = "Venta a prueba o en consigna",
        ["33"] = "Arrendamiento financiero",
        ["34"] = "Cesión de la propiedad sin contraprestación",
        ["41"] = "Trabajo por encargo, con retorno al país de origen",
        ["42"] = "Trabajo por encargo, sin retorno al país de origen",
        ["51"] = "Tras un trabajo por encargo, con retorno al país de origen",
        ["52"] = "Tras un trabajo por encargo, sin retorno al país de origen",
        ["60"] = "Transacción específica nacional",
        ["71"] = "Despacho a libre práctica con destino a otro país de la Unión",
        ["72"] = "Transporte a otro país de la Unión para su exportación",
        ["80"] = "Materiales y equipos de una obra con contrato general",
        ["91"] = "Alquiler, préstamo o arrendamiento operativo de más de 24 meses",
        ["99"] = "Otras",
    };

    public static bool EsValida(string? codigo) => codigo is null || Todas.ContainsKey(codigo);
}

/// <summary>Quién paga el transporte de una venta. Los valores coinciden con los de los documentos de venta.</summary>
public enum CondicionPortes
{
    /// <summary>Sin indicar.</summary>
    NoAplica = 0,

    /// <summary>Portes pagados: el transporte lo paga quien vende.</summary>
    Pagados = 1,

    /// <summary>Portes debidos: el transporte lo paga el destinatario a la entrega.</summary>
    Debidos = 2,
}
