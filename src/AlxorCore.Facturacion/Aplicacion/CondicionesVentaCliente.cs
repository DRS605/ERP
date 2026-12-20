using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>
/// Lo que la ficha del cliente aporta a sus documentos de venta: si se le puede vender (un cliente
/// potencial solo admite presupuestos) y la condición de portes que toman por defecto.
/// </summary>
internal static class CondicionesVentaCliente
{
    /// <summary>Error de quien intenta venderle (pedido, factura, ticket, recurrente) a un cliente potencial.</summary>
    public static Error ErrorPotencial(ClienteDto cliente) =>
        Error.Conflicto("cliente.potencial",
            $"«{cliente.Nombre}» es un cliente potencial: quítale esa marca en su ficha antes de venderle. Los presupuestos sí se le pueden hacer.");

    /// <summary>Condición de portes habitual del cliente, en el tipo de los documentos de venta.</summary>
    public static PortesFactura Portes(ClienteDto cliente) => cliente.Portes switch
    {
        Nucleo.Comun.CondicionPortes.Pagados => PortesFactura.Pagados,
        Nucleo.Comun.CondicionPortes.Debidos => PortesFactura.Debidos,
        _ => PortesFactura.NoAplica,
    };
}
