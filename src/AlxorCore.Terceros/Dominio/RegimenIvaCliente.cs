namespace AlxorCore.Terceros.Dominio;

/// <summary>
/// Régimen de IVA con el que se le vende a un cliente. Fuera del general decide el tipo de IVA de las
/// líneas sujetas de sus documentos (las que llevarían cuota), sea cual sea el IVA del artículo; las
/// que ya van exentas o no sujetas se quedan como están.
/// </summary>
public enum RegimenIvaCliente
{
    /// <summary>El IVA de cada artículo (o el de la empresa por defecto).</summary>
    General = 0,

    /// <summary>Entrega intracomunitaria exenta (art. 25 LIVA): cliente de otro país de la UE con NIF-IVA.</summary>
    Intracomunitario = 1,

    /// <summary>Exportación exenta (art. 21 LIVA): cliente fuera de la UE o en Canarias, Ceuta o Melilla.</summary>
    Exportacion = 2,

    /// <summary>Operaciones exentas (art. 20 LIVA), p. ej. un centro sanitario o educativo.</summary>
    Exento = 3,

    /// <summary>Inversión del sujeto pasivo (art. 84 LIVA): el cliente autoliquida el IVA.</summary>
    InversionSujetoPasivo = 4,
}
