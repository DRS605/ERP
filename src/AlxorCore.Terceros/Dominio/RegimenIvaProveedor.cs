namespace AlxorCore.Terceros.Dominio;

/// <summary>
/// Régimen de IVA de lo que se le compra a un proveedor. Fuera del general decide el IVA que se propone
/// en sus gastos (el de esa clase del catálogo de la empresa), la clave de régimen del SII de sus facturas
/// recibidas y si cuenta para el modelo 347.
/// </summary>
public enum RegimenIvaProveedor
{
    /// <summary>Proveedor español que repercute IVA: el de cada factura o el IVA por defecto de la ficha.</summary>
    General = 0,

    /// <summary>
    /// Adquisición intracomunitaria (arts. 13 y 15 LIVA): proveedor de otro país de la UE con NIF-IVA. Factura
    /// sin IVA y la empresa lo autoliquida.
    /// </summary>
    Intracomunitario = 1,

    /// <summary>
    /// Proveedor de fuera de la UE o de Canarias, Ceuta o Melilla: su factura no lleva IVA español; el de la
    /// importación se paga en la aduana (DUA).
    /// </summary>
    Importacion = 2,

    /// <summary>Operaciones exentas (art. 20 LIVA): seguros, servicios financieros, sanidad, enseñanza…</summary>
    Exento = 3,

    /// <summary>Inversión del sujeto pasivo (art. 84 LIVA): factura sin IVA y la empresa lo autoliquida (obras, chatarra…).</summary>
    InversionSujetoPasivo = 4,

    /// <summary>
    /// Agricultor, ganadero o pescador en el régimen especial (REAGP, art. 130 LIVA): no repercute IVA; se le
    /// paga la compensación a tanto alzado (12 % o 10,5 %).
    /// </summary>
    Agricultura = 5,
}
