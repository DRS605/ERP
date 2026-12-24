using AlxorCore.Facturacion.Dominio;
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
/// y, en la rectificativa, su condición, la factura que rectifica, la causa y el importe de la rectificación (art. 15).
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

    /// <summary>Título del documento: «Factura rectificativa», «Factura simplificada» o «Factura».</summary>
    public static string Titulo(FacturaDto factura)
    {
        ArgumentNullException.ThrowIfNull(factura);
        if (EsRectificativa(factura))
        {
            return "Factura rectificativa";
        }

        return string.Equals(factura.Tipo, "Simplificada", StringComparison.OrdinalIgnoreCase)
            ? "Factura simplificada"
            : "Factura";
    }

    /// <summary>
    /// Domicilio del destinatario en líneas: calle; «CP población (provincia)»; y el país cuando no es
    /// España, en el idioma de la factura. Lista vacía si la factura no tiene domicilio.
    /// </summary>
    public static IReadOnlyList<string> DomicilioDestinatario(FacturaDto factura)
    {
        ArgumentNullException.ThrowIfNull(factura);
        return DomicilioEnLineas.De(factura.ClienteCalle, factura.ClienteCodigoPostal, factura.ClientePoblacion, factura.ClienteProvincia, factura.ClientePais, factura.Idioma);
    }

    /// <summary>
    /// ¿Es para una empresa de otro Estado de la Unión y sin IVA (entrega intracomunitaria o inversión del sujeto pasivo)? Entonces
    /// quien vende también va con su NIF-IVA, que es con lo que el comprador la comprueba y la declara (Directiva 2006/112, art. 226).
    /// </summary>
    public static bool EsDeLaUnionSinIva(FacturaDto factura)
    {
        ArgumentNullException.ThrowIfNull(factura);
        return factura.CuotaIva == 0m && IdentificacionDocumento.De(factura.ClienteNif, factura.ClientePais) is { Tipo: TipoIdentificacion.NifIva };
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

    /// <summary>¿Se puede imprimir en el papel de 80 mm? Lo que se vende, se corrige o se cambia en un mostrador.</summary>
    public static bool CabeEnRollo(FacturaDto factura)
    {
        ArgumentNullException.ThrowIfNull(factura);
        return factura.Mostrador is not null || factura.EsCanje || factura.CodigoTipo is "F2" or nameof(TipoRectificativa.R5);
    }

    /// <summary>A cambio de qué tickets se hizo: «T2026/000005 (03/02/2026), T2026/000009 (05/02/2026)». Null si no es de esas.</summary>
    /// <param name="fecha">Pone la fecha como en el idioma del documento. Null = en español.</param>
    public static string? TicketsSustituidos(FacturaDto factura, Func<DateOnly, string>? fecha = null)
    {
        ArgumentNullException.ThrowIfNull(factura);
        fecha ??= dia => dia.ToString("dd/MM/yyyy", Inv);
        return factura.Canjeados.Count == 0 ? null : string.Join(", ", factura.Canjeados.Select(t => $"{t.Numero} ({fecha(t.Fecha)})"));
    }

    /// <summary>Por qué se rectifica: la causa y su explicación, o lo que haya de las dos. Null si no es una rectificativa.</summary>
    /// <param name="traducir">Pone la causa en el idioma del documento. Null = en español.</param>
    public static string? MotivoRectificacion(FacturaDto factura, Func<string, string>? traducir = null)
    {
        ArgumentNullException.ThrowIfNull(factura);
        var causa = factura.Rectificacion?.Causa is { } c and not CausaRectificacion.Otra ? ReglasRectificacion.Nombre(c) : null;
        causa = causa is null || traducir is null ? causa : traducir(causa);
        var motivo = string.IsNullOrWhiteSpace(factura.MotivoRectificacion) ? null : factura.MotivoRectificacion;
        return causa is null || motivo is null ? causa ?? motivo : $"{causa}. {motivo}";
    }

    /// <summary>
    /// En una rectificativa por impago, lo que cambia de verdad para el cliente: solo el impuesto, que deja de deberle a la empresa porque lo recupera de Hacienda (en
    /// negativo), o que vuelve a deberle. Null en las demás. En la moneda de la factura.
    /// </summary>
    public static decimal? ImpuestoDeImpago(FacturaDto factura)
    {
        ArgumentNullException.ThrowIfNull(factura);
        return factura.Rectificacion is { DeImpago: true } ? factura.CuotaIva + factura.RecargoTotal : null;
    }

    /// <summary>Modalidad de la rectificación: si sus importes ocupan el lugar de los de la original o se suman a ellos.</summary>
    public static string? ModalidadRectificacion(FacturaDto factura)
    {
        ArgumentNullException.ThrowIfNull(factura);
        return !EsRectificativa(factura) ? null
            : factura.Rectificacion is { DeImpago: true } de ? de.VuelveARepercutirId is null
                ? "La base imponible y el impuesto de la factura rectificada se modifican solo a efectos fiscales: el importe sin impuestos sigue pendiente de pago íntegramente."
                : "Se vuelve a repercutir el impuesto que se había recuperado. El importe sin impuestos ya se debía en la factura rectificada."
            : factura.Rectificacion is not { Metodo: MetodoRectificacion.Diferencias } r ? "Rectificación por sustitución: estos importes sustituyen a los de la factura rectificada."
            : r.Facturas.Count == 1 ? "Rectificación por diferencias: estos importes se suman a los de la factura rectificada, que sigue vigente."
            : "Rectificación por diferencias: estos importes se suman a los de las facturas rectificadas, que siguen vigentes.";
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
}
