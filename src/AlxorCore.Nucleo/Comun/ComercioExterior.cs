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
