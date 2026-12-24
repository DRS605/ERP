using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Nucleo.Comun;

/// <summary>Tipo de impuesto.</summary>
public enum TipoImpuesto
{
    /// <summary>IVA repercutido/soportado.</summary>
    Iva = 1,

    /// <summary>Retención de IRPF.</summary>
    Irpf = 2,

    /// <summary>Impuesto General Indirecto Canario (operaciones en Canarias).</summary>
    Igic = 3,
}

/// <summary>
/// Catálogo de tipos de IVA españoles. Al ser tipos nacionales y estables, se modelan como
/// constantes de código (no como datos editables por empresa): mantiene la fiscalidad simple y
/// versionada. Las facturas guardan una copia del porcentaje aplicado (snapshot), por lo que un
/// cambio futuro de tipos no altera las facturas ya emitidas.
/// </summary>
public sealed class Impuesto
{
    public static readonly Impuesto IvaGeneral = new("IVA21", TipoImpuesto.Iva, 21m, "IVA general (21%)");
    public static readonly Impuesto IvaReducido = new("IVA10", TipoImpuesto.Iva, 10m, "IVA reducido (10%)");
    public static readonly Impuesto IvaSuperreducido = new("IVA4", TipoImpuesto.Iva, 4m, "IVA superreducido (4%)");
    public static readonly Impuesto IvaExento = new("IVA0", TipoImpuesto.Iva, 0m, "Exento / 0%");

    private static readonly Dictionary<string, Impuesto> PorCodigo =
        new[] { IvaGeneral, IvaReducido, IvaSuperreducido, IvaExento }
            .ToDictionary(i => i.Codigo, StringComparer.OrdinalIgnoreCase);

    private Impuesto(string codigo, TipoImpuesto tipo, decimal porcentaje, string nombre)
    {
        Codigo = codigo;
        Tipo = tipo;
        Porcentaje = porcentaje;
        Nombre = nombre;
    }

    /// <summary>Código estable (p. ej. <c>IVA21</c>).</summary>
    public string Codigo { get; }

    public TipoImpuesto Tipo { get; }

    /// <summary>Porcentaje (p. ej. 21).</summary>
    public decimal Porcentaje { get; }

    /// <summary>Nombre legible en español.</summary>
    public string Nombre { get; }

    /// <summary>Longitud máxima de un código de IVA en cualquier documento (la del catálogo de la empresa).</summary>
    public const int LongitudMaximaCodigo = 15;

    /// <summary>El de lo que no está sujeto al IVA, como los suplidos.</summary>
    public const string CodigoNoSujeto = "NOSUJETO";

    /// <summary>Prefijo reservado a los tipos del IGIC canario (IGIC7, IGIC3…).</summary>
    public const string PrefijoIgic = "IGIC";

    /// <summary>
    /// ¿El código es de un tipo del IGIC? Lo dice el propio código, porque el catálogo de la empresa reserva el prefijo
    /// <see cref="PrefijoIgic"/> a esa clase: así una factura ya emitida se imprime y se declara bien aunque el tipo cambie
    /// después.
    /// </summary>
    public static bool EsIgic(string? codigo) =>
        codigo is not null && codigo.TrimStart().StartsWith(PrefijoIgic, StringComparison.OrdinalIgnoreCase);

    /// <summary>Nombre del impuesto que llevan unos códigos: «IVA», «IGIC» o «Impuestos» si se mezclan.</summary>
    public static string NombreDe(IEnumerable<string?> codigos)
    {
        ArgumentNullException.ThrowIfNull(codigos);
        var igic = false;
        var iva = false;
        foreach (var codigo in codigos)
        {
            if (EsIgic(codigo))
            {
                igic = true;
            }
            else
            {
                iva = true;
            }
        }

        return igic ? iva ? "Impuestos" : "IGIC" : "IVA";
    }

    /// <summary>Todos los tipos de IVA disponibles.</summary>
    public static IReadOnlyCollection<Impuesto> TodosIva => PorCodigo.Values;

    /// <summary>Resuelve un impuesto por su código.</summary>
    public static Resultado<Impuesto> PorCodigoImpuesto(string? codigo)
    {
        if (!string.IsNullOrWhiteSpace(codigo) && PorCodigo.TryGetValue(codigo, out var impuesto))
        {
            return Resultado.Ok(impuesto);
        }

        return Resultado.Fallo<Impuesto>(Error.Validacion("impuesto.desconocido", $"El tipo de IVA «{codigo}» no existe en la empresa: créalo en Tipos de IVA o selecciona otro."));
    }

    /// <summary>
    /// Porcentaje de <b>recargo de equivalencia</b> que corresponde a un tipo de IVA (régimen especial
    /// de minoristas): 21 % → 5,2 %; 10 % → 1,4 %; 4 % → 0,5 %; resto → 0 %.
    /// </summary>
    public static decimal RecargoEquivalencia(decimal porcentajeIva) => porcentajeIva switch
    {
        21m => 5.2m,
        10m => 1.4m,
        4m => 0.5m,
        _ => 0m,
    };
}
