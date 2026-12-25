using AlxorCore.Nucleo.Comun;

namespace AlxorCore.Facturacion.Dominio;

/// <summary>Un componente de un kit vendido.</summary>
/// <param name="Cantidad">Por unidad del kit, en la unidad base del componente.</param>
public sealed record ComponenteDeLinea(Guid ProductoId, string? Referencia, string Descripcion, decimal Cantidad, string Unidad)
{
    /// <summary>Lo que hace falta para esas unidades del kit, con los decimales de las existencias.</summary>
    public decimal Para(decimal unidades) => Math.Round(Cantidad * unidades, 3, MidpointRounding.AwayFromZero);
}

/// <summary>
/// Lo que llevaba un kit al ponerlo en la línea de un documento. Se guarda con ella: es lo que se sirve, se devuelve y se imprime
/// aunque el kit cambie después en el catálogo, y pasa del presupuesto al pedido, al albarán y a la factura.
/// </summary>
/// <param name="Desglosar">Sus componentes se imprimen debajo de la línea.</param>
public sealed record KitDeLinea(bool Desglosar, IReadOnlyList<ComponenteDeLinea> Componentes);

/// <summary>
/// Lo que una línea guarda de su artículo al ponerlo en el documento. Pasa tal cual del presupuesto al pedido, al albarán y a la factura,
/// aunque después cambie en el catálogo.
/// </summary>
/// <param name="Kit">Lo que lleva, si es un kit.</param>
/// <param name="ReferenciaCliente">El código que le da el cliente: se imprime en el documento.</param>
/// <param name="Medidas">Lo que pesa y abulta cada unidad. Null si no es mercancía.</param>
/// <param name="Cargos">Los cargos y abonos que ya van en su precio o en su coste.</param>
public sealed record InstantaneaDeLinea(KitDeLinea? Kit = null, string? ReferenciaCliente = null, MedidasDeLinea? Medidas = null, IReadOnlyList<CargoDeLinea>? Cargos = null)
{
    public const int LongitudMaximaReferenciaCliente = 60;

    /// <summary>Lo que pasa al documento siguiente: sus cargos ya van en el precio o en el coste con el que llega.</summary>
    internal static InstantaneaDeLinea Pasar(KitDeLinea? kit, string? referenciaCliente, MedidasDeLinea? medidas, IReadOnlyList<CargoDeLinea> cargos) =>
        new(kit, referenciaCliente, medidas, cargos.Count == 0 ? null : cargos.Select(c => c with { Heredado = true }).ToList());

    /// <summary>Con otro precio puesto a mano, lo que venía dentro del anterior deja de contar. Lo que es solo coste sigue.</summary>
    public InstantaneaDeLinea ConOtroPrecio() => this with { Cargos = Cargos?.Where(c => c.Destino != DestinoCargo.EnElPrecio).ToList() };

    /// <summary>Lo mismo al corregir el precio de una factura: lo que se le paga a un acreedor se le sigue debiendo, y lo que no cuenta para la comisión sigue sin contar.</summary>
    public InstantaneaDeLinea ConPrecioCorregido() => this with { Cargos = Cargos?.Where(c => c.Destino != DestinoCargo.EnElPrecio || c.Acreedor is not null || c.SinComision).ToList() };

    /// <summary>El documento cambia de moneda: lo que llevaba dentro del precio o del coste, en la nueva.</summary>
    public InstantaneaDeLinea Pasar(MonedaDocumento de, MonedaDocumento a)
    {
        ArgumentNullException.ThrowIfNull(a);
        return a.MismaDivisa(de) ? this : this with { Cargos = Cargos?.Select(c => c with { PorUnidad = a.PrecioDesde(c.PorUnidad, de) }).ToList() };
    }
}

/// <summary>Lo que sale del almacén por una línea de un documento de venta.</summary>
public static class MercanciaDeLinea
{
    /// <summary>El artículo de la línea o, si es un kit, sus componentes. Nada si la línea no lleva artículo o no hay cantidad.</summary>
    /// <param name="unidades">Cuántas unidades de la línea.</param>
    public static IEnumerable<(Guid ProductoId, decimal Cantidad)> De(Guid? productoId, KitDeLinea? kit, decimal unidades)
    {
        if (productoId is not { } id || unidades <= 0m)
        {
            return [];
        }

        return kit is null ? [(id, unidades)] : kit.Componentes.Select(c => (c.ProductoId, Cantidad: c.Para(unidades))).Where(c => c.Cantidad > 0m);
    }
}
