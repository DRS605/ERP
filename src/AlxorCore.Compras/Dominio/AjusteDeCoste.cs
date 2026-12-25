namespace AlxorCore.Compras.Dominio;

/// <summary>Por qué una mercancía no cuesta lo previsto al recibirla.</summary>
public enum OrigenAjusteCoste
{
    /// <summary>La factura del proveedor trae otro precio o, en divisa, otro cambio.</summary>
    Precio = 1,

    /// <summary>Impuestos de la factura que no se deducen.</summary>
    Impuesto = 2,

    /// <summary>Un concepto adicional del proveedor que es parte del coste se ha facturado por otro importe.</summary>
    Concepto = 3,

    /// <summary>Un concepto adicional que factura otro acreedor ha costado otro importe.</summary>
    Acreedor = 4,

    /// <summary>Una factura posterior imputada al albarán.</summary>
    Imputacion = 5,
}

/// <summary>Lo que una factura de compra suma o resta al coste previsto de una línea de un albarán.</summary>
/// <param name="LineaId">La del albarán.</param>
/// <param name="Importe">En euros y para toda la cantidad de la línea.</param>
/// <param name="Factura">Su número de registro.</param>
public sealed record AjusteDeCoste(Guid LineaId, OrigenAjusteCoste Origen, string Concepto, decimal Importe, Guid FacturaId, string Factura);
