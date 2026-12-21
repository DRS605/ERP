using System.Globalization;
using AlxorCore.Nucleo.Comun;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>Una fila del cuadro de impuestos de la factura: base y cuotas de un mismo tipo de IVA (o de IGIC) y recargo.</summary>
public sealed record LineaCuadroImpuestos(
    decimal PorcentajeIva, decimal Base, decimal CuotaIva, decimal PorcentajeRecargo, decimal CuotaRecargo, bool EsIgic = false);

/// <summary>
/// Contenido que la factura impresa debe llevar por el Reglamento de facturación (RD 1619/2012):
/// título según el tipo, domicilio del destinatario (art. 6.1.e), fecha de la operación si difiere
/// de la de expedición (art. 6.1.l), cuadro con la base y la cuota de cada tipo impositivo (art. 6.2)
/// y, en la rectificativa, su condición, la factura que rectifica y la causa (art. 15).
/// Funciones puras sobre <see cref="FacturaDto"/>: las usan el PDF y cualquier otro impreso.
/// </summary>
public static class ContenidoLegalFactura
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static bool EsRectificativa(FacturaDto factura)
    {
        ArgumentNullException.ThrowIfNull(factura);
        return string.Equals(factura.Tipo, "Rectificativa", StringComparison.OrdinalIgnoreCase);
    }

    public static bool EsAnulada(FacturaDto factura)
    {
        ArgumentNullException.ThrowIfNull(factura);
        return string.Equals(factura.Estado, "Anulada", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Título del documento: «FACTURA RECTIFICATIVA», «FACTURA SIMPLIFICADA» o «FACTURA».</summary>
    public static string Titulo(FacturaDto factura)
    {
        ArgumentNullException.ThrowIfNull(factura);
        if (EsRectificativa(factura))
        {
            return "FACTURA RECTIFICATIVA";
        }

        return string.Equals(factura.Tipo, "Simplificada", StringComparison.OrdinalIgnoreCase)
            ? "FACTURA SIMPLIFICADA"
            : "FACTURA";
    }

    /// <summary>
    /// Domicilio del destinatario en líneas: calle; «CP población (provincia)»; y el país cuando no es
    /// España. Lista vacía si la factura no tiene domicilio.
    /// </summary>
    public static IReadOnlyList<string> DomicilioDestinatario(FacturaDto factura)
    {
        ArgumentNullException.ThrowIfNull(factura);
        var lineas = new List<string>();
        if (!string.IsNullOrWhiteSpace(factura.ClienteCalle))
        {
            lineas.Add(factura.ClienteCalle.Trim());
        }

        var localidad = string.Join(" ", new[] { factura.ClienteCodigoPostal, factura.ClientePoblacion }
            .Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s.Trim()));
        var provincia = factura.ClienteProvincia?.Trim();
        if (!string.IsNullOrWhiteSpace(provincia)
            && !string.Equals(provincia, factura.ClientePoblacion?.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            localidad = string.IsNullOrEmpty(localidad) ? provincia : $"{localidad} ({provincia})";
        }

        if (!string.IsNullOrWhiteSpace(localidad))
        {
            lineas.Add(localidad);
        }

        var pais = factura.ClientePais?.Trim();
        if (!string.IsNullOrWhiteSpace(pais) && !EsEspana(pais))
        {
            lineas.Add(pais.ToUpperInvariant());
        }

        return lineas;
    }

    /// <summary>True si la fecha de la operación es distinta de la de expedición (entonces debe constar).</summary>
    public static bool FechaOperacionDistinta(FacturaDto factura)
    {
        ArgumentNullException.ThrowIfNull(factura);
        return factura.FechaOperacion != factura.FechaEmision;
    }

    /// <summary>
    /// Identificación de la factura rectificada («Rectifica a la factura R-2026-7 de 03/02/2026»), o
    /// null si la factura no es rectificativa.
    /// </summary>
    public static string? FacturaRectificada(FacturaDto factura)
    {
        ArgumentNullException.ThrowIfNull(factura);
        if (!EsRectificativa(factura))
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(factura.RectificaNumero))
        {
            return "Rectifica a una factura anterior";
        }

        return factura.RectificaFecha is { } fecha
            ? $"Rectifica a la factura {factura.RectificaNumero} de {fecha.ToString("dd/MM/yyyy", Inv)}"
            : $"Rectifica a la factura {factura.RectificaNumero}";
    }

    /// <summary>
    /// Modalidad de la rectificación. Hoy solo se emite por sustitución: los importes de la rectificativa
    /// reemplazan a los de la factura rectificada.
    /// </summary>
    public static string? ModalidadRectificacion(FacturaDto factura)
    {
        ArgumentNullException.ThrowIfNull(factura);
        return EsRectificativa(factura)
            ? "Rectificación por sustitución: estos importes sustituyen a los de la factura rectificada."
            : null;
    }

    /// <summary>
    /// Cuadro de impuestos: base, cuota de IVA y cuota de recargo agrupadas por tipo de IVA y de recargo,
    /// de mayor a menor tipo. Las sumas cuadran con los totales de la factura, que también son suma de líneas.
    /// </summary>
    public static IReadOnlyList<LineaCuadroImpuestos> CuadroImpuestos(FacturaDto factura)
    {
        ArgumentNullException.ThrowIfNull(factura);
        return factura.Lineas
            .GroupBy(l => (l.PorcentajeIva, Igic: Impuesto.EsIgic(l.CodigoIva), PorcentajeRecargo: l.CuotaRecargo != 0m ? l.PorcentajeRecargo : 0m))
            .Select(g => new LineaCuadroImpuestos(
                g.Key.PorcentajeIva,
                g.Sum(l => l.Base),
                g.Sum(l => l.CuotaIva),
                g.Key.PorcentajeRecargo,
                g.Sum(l => l.CuotaRecargo),
                g.Key.Igic))
            .OrderBy(c => c.EsIgic)
            .ThenByDescending(c => c.PorcentajeIva)
            .ThenByDescending(c => c.PorcentajeRecargo)
            .ToList();
    }

    /// <summary>Nombre del impuesto indirecto de la factura: «IVA», «IGIC» (Canarias) o «Impuestos» si lleva los dos.</summary>
    public static string NombreImpuesto(FacturaDto factura)
    {
        ArgumentNullException.ThrowIfNull(factura);
        return Impuesto.NombreDe(factura.Lineas.Select(l => l.CodigoIva));
    }

    /// <summary>True si alguna línea lleva descuento (entonces debe imprimirse la columna de descuento).</summary>
    public static bool HayDescuentos(FacturaDto factura)
    {
        ArgumentNullException.ThrowIfNull(factura);
        return factura.Lineas.Any(l => l.PorcentajeDescuento != 0m);
    }

    /// <summary>Porcentaje con coma decimal y sin ceros sobrantes: «21%», «5,2%», «1,75%».</summary>
    public static string Porcentaje(decimal valor) => valor.ToString("0.##", FormatoEspanol) + "%";

    private static readonly NumberFormatInfo FormatoEspanol = new() { NumberDecimalSeparator = ",", NumberGroupSeparator = "." };

    private static bool EsEspana(string pais) =>
        pais.Equals("ES", StringComparison.OrdinalIgnoreCase)
        || pais.Equals("ESP", StringComparison.OrdinalIgnoreCase)
        || pais.Equals("España", StringComparison.OrdinalIgnoreCase)
        || pais.Equals("Espana", StringComparison.OrdinalIgnoreCase);
}
