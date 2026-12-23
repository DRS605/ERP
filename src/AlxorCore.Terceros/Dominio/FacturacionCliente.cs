namespace AlxorCore.Terceros.Dominio;

/// <summary>Qué entregas de un cliente van juntas en la misma factura.</summary>
public enum AgrupacionFactura
{
    /// <summary>Todo lo del periodo en una sola factura.</summary>
    TodoJunto = 0,

    /// <summary>Una factura por cada dirección de entrega.</summary>
    PorDireccion = 1,

    /// <summary>Una factura por pedido.</summary>
    PorPedido = 2,

    /// <summary>Una factura por cada referencia del cliente (su número de pedido, su obra…).</summary>
    PorReferencia = 3,

    /// <summary>Una factura por albarán.</summary>
    PorAlbaran = 4,
}

/// <summary>Cómo quiere un cliente que se le entreguen sus pedidos.</summary>
public enum AgrupacionAlbaran
{
    /// <summary>No ha pedido nada: se hace como se decida en cada entrega.</summary>
    Indiferente = 0,

    /// <summary>Un albarán por pedido, aunque vayan en el mismo viaje.</summary>
    UnoPorPedido = 1,

    /// <summary>Un solo albarán con todos los que van al mismo sitio.</summary>
    Juntos = 2,
}

/// <summary>
/// Cada cuánto se facturan las entregas de un cliente. Ningún periodo pasa de un mes a otro: una factura solo reúne operaciones de un mismo mes natural
/// (art. 13 del Reglamento de facturación).
/// </summary>
public enum PeriodicidadFactura
{
    Mensual = 0,

    /// <summary>Del 1 al 15 y del 16 a fin de mes.</summary>
    Quincenal = 1,

    /// <summary>De lunes a domingo; la semana que cae entre dos meses se parte.</summary>
    Semanal = 2,

    Diaria = 3,
}
