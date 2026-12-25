using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Catalogo.Dominio;

/// <summary>
/// Cómo se declara una operación en los registros de facturación de la AEAT (VERI*FACTU) y en el SII: la clave del régimen (listas L8A, de IVA, y L8B,
/// de IGIC) y la calificación, que dice si está sujeta (S1, S2), no sujeta (N1, N2) o exenta y por qué artículo (E1 a E6).
/// </summary>
public sealed record ClaveDeclaracion(string Regimen, string Calificacion)
{
    public bool Exenta => Calificacion.StartsWith('E');

    public bool NoSujeta => Calificacion.StartsWith('N');
}

/// <summary>Una clave con su nombre, para elegirla.</summary>
public sealed record OpcionClave(string Codigo, string Nombre);

/// <summary>
/// Las claves con las que se declara cada tipo de IVA. Las pone la clase del tipo y, en las operaciones con otros países, que sea una entrega de bienes o un
/// servicio: el servicio a una empresa de fuera no está exento, sino no sujeto por las reglas de localización (LIVA art. 69.Uno.1.º). Un tipo puede llevar otras.
/// </summary>
public static class ClavesDeclaracion
{
    /// <summary>Clave del régimen del IVA (lista L8A). No están la 06 (grupo de entidades) ni la 14 (certificaciones de obra), que piden datos que la factura no lleva.</summary>
    public static IReadOnlyList<OpcionClave> Regimenes { get; } =
    [
        new("01", "Régimen general"),
        new("02", "Exportación"),
        new("03", "Bienes usados, objetos de arte, antigüedades y objetos de colección"),
        new("04", "Oro de inversión"),
        new("05", "Agencias de viajes"),
        new("07", "Criterio de caja"),
        new("08", "Operaciones sujetas a IPSI o IGIC"),
        new("09", "Agencias de viajes que actúan como mediadoras"),
        new("10", "Cobros por cuenta de terceros de honorarios o derechos"),
        new("11", "Arrendamiento de local de negocio"),
        new("15", "IVA pendiente de devengo en operaciones de tracto sucesivo"),
        new("17", "Ventanilla única (OSS e IOSS)"),
        new("18", "Recargo de equivalencia"),
        new("19", "Régimen especial de la agricultura, ganadería y pesca"),
    ];

    /// <summary>Clave del régimen del IGIC (lista L8B).</summary>
    public static IReadOnlyList<OpcionClave> RegimenesIgic { get; } =
    [
        new("01", "Régimen general"),
        new("02", "Exportación"),
        new("03", "Bienes usados, objetos de arte, antigüedades y objetos de colección"),
        new("04", "Oro de inversión"),
        new("05", "Agencias de viajes"),
        new("07", "Criterio de caja"),
        new("08", "Operaciones sujetas a IPSI o IVA"),
        new("09", "Agencias de viajes que actúan como mediadoras"),
        new("10", "Cobros por cuenta de terceros de honorarios o derechos"),
        new("11", "Arrendamiento de local de negocio"),
        new("15", "IGIC pendiente de devengo en operaciones de tracto sucesivo"),
        new("17", "Comerciante minorista"),
        new("18", "Pequeño empresario o profesional"),
        new("19", "Operaciones interiores exentas por el artículo 25 de la Ley 19/1994"),
    ];

    /// <summary>La calificación de la operación (lista L9) o la causa de la exención (lista L10).</summary>
    public static IReadOnlyList<OpcionClave> Calificaciones { get; } =
    [
        new("S1", "Sujeta y no exenta"),
        new("S2", "Sujeta y no exenta, con inversión del sujeto pasivo"),
        new("N1", "No sujeta (artículos 7 y 14)"),
        new("N2", "No sujeta por las reglas de localización"),
        new("E1", "Exenta por el artículo 20"),
        new("E2", "Exenta por el artículo 21 (exportaciones)"),
        new("E3", "Exenta por el artículo 22 (asimiladas a exportaciones)"),
        new("E4", "Exenta por los artículos 23 y 24 (zonas francas y regímenes aduaneros)"),
        new("E5", "Exenta por el artículo 25 (entregas intracomunitarias)"),
        new("E6", "Exenta por otra causa"),
    ];

    /// <summary>Las que tocan a una clase si el tipo no lleva otras.</summary>
    /// <param name="servicio">Es la prestación de un servicio y no la entrega de un bien.</param>
    /// <param name="emisorEnRecargo">Quien vende es un comerciante minorista en recargo de equivalencia.</param>
    public static ClaveDeclaracion DeClase(ClaseIva clase, bool servicio = false, bool emisorEnRecargo = false) => clase switch
    {
        ClaseIva.Exento => new("01", "E1"),
        ClaseIva.NoSujeto => new("01", "N1"),
        ClaseIva.InversionSujetoPasivo => new("01", "S2"),
        ClaseIva.Intracomunitario => servicio ? new("01", "N2") : new("01", "E5"),
        ClaseIva.Exportacion => servicio ? new("01", "N2") : new("02", "E2"),
        ClaseIva.Viajeros => new("02", "E2"),
        ClaseIva.BienesUsados => new("03", "S1"),
        ClaseIva.AgenciasViajes => new("05", "S1"),
        ClaseIva.OroInversion => new("04", "E6"),
        ClaseIva.CriterioCaja => new("07", "S1"),
        ClaseIva.AgriculturaCompensacion => new("19", "S1"),
        // El IVA es el del país de destino: aquí la operación no está sujeta y se declara solo la base (AEAT, preguntas frecuentes del SII, 3.28).
        ClaseIva.VentanillaUnicaOSS => new("17", "N2"),
        ClaseIva.Igic => new("01", "S1"),
        _ => new(emisorEnRecargo ? "18" : "01", "S1"),
    };

    /// <summary>Las de un tipo: las que lleve puestas y, si no lleva, las de su clase.</summary>
    public static ClaveDeclaracion De(ClaseIva clase, string? regimen, string? calificacion, bool servicio = false, bool emisorEnRecargo = false)
    {
        var suya = DeClase(clase, servicio, emisorEnRecargo);
        if (servicio && DeClase(clase, servicio: false, emisorEnRecargo) is var bienes && bienes != suya
            && ((regimen == bienes.Regimen && regimen != suya.Regimen) || calificacion == bienes.Calificacion))
        {
            // Lleva puesta la de las entregas de bienes: los servicios se declaran igual.
            suya = bienes;
        }

        return new(regimen ?? suya.Regimen, calificacion ?? suya.Calificacion);
    }

    /// <summary>Si la AEAT no admite juntas las claves de un tipo, por qué. Null si las admite.</summary>
    public static Error? Comprobar(ClaseIva clase, decimal porcentaje, string? regimen, string? calificacion)
    {
        if (regimen is null && calificacion is null)
        {
            return null;
        }

        var regimenes = clase == ClaseIva.Igic ? RegimenesIgic : Regimenes;
        if (regimen is not null && regimenes.All(r => r.Codigo != regimen))
        {
            return Error.Validacion("tipoiva.clave_regimen", $"La clave de régimen «{regimen}» no existe.");
        }

        if (calificacion is not null && Calificaciones.All(c => c.Codigo != calificacion))
        {
            return Error.Validacion("tipoiva.calificacion", $"La calificación «{calificacion}» no existe.");
        }

        foreach (var servicio in new[] { false, true })
        {
            if (NoCasan(De(clase, regimen, calificacion, servicio), clase, porcentaje) is { } motivo)
            {
                return Error.Validacion("tipoiva.claves_incompatibles", motivo);
            }
        }

        return null;
    }

    private static string? NoCasan(ClaveDeclaracion c, ClaseIva clase, decimal porcentaje)
    {
        var conCuota = clase.Repercute() && clase != ClaseIva.VentanillaUnicaOSS && porcentaje > 0m;
        if (conCuota && c.Calificacion != "S1")
        {
            return $"Un tipo que repercute cuota se declara como operación sujeta y no exenta (S1), no como {c.Calificacion}.";
        }

        // Con S1 hay que declarar la cuota: solo los regímenes que la calculan sobre el margen van sin ella en la factura.
        if (!clase.Repercute() && c.Calificacion == "S1" && c.Regimen is not ("03" or "05" or "09"))
        {
            return "Un tipo sin cuota no se puede declarar como sujeto y no exento (S1).";
        }

        return c.Regimen switch
        {
            "01" when c.Calificacion is "E2" or "E3" => "Las operaciones exentas por los artículos 21 y 22 (E2 y E3) se declaran con la clave de régimen 02.",
            "02" when !c.Exenta => "La clave de régimen 02 solo admite operaciones exentas (E1 a E6).",
            "03" when c.Calificacion != "S1" => "La clave de régimen 03 solo admite la calificación S1.",
            "04" when c.Calificacion != "S2" && !c.Exenta => "La clave de régimen 04 solo admite la calificación S2 u operaciones exentas.",
            "07" when c.NoSujeta || c.Calificacion is "S2" or "E2" or "E3" or "E4" or "E5" => "La clave de régimen 07 no admite operaciones no sujetas, con inversión del sujeto pasivo ni exentas por los artículos 21 a 25.",
            "08" when c.Calificacion != "N2" => "La clave de régimen 08 solo admite la calificación N2.",
            "10" when c.Calificacion != "N1" => "La clave de régimen 10 solo admite la calificación N1.",
            "11" when clase != ClaseIva.Igic && porcentaje != 21m => "La clave de régimen 11 solo admite el tipo del 21 %.",
            _ => null,
        };
    }
}
