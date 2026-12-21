namespace AlxorCore.Nucleo.Comun;

/// <summary>Una línea de un albarán para el reparto: la línea del pedido que entrega (o recibe) y la cantidad.</summary>
public sealed record LineaAlbaranReparto(Guid LineaPedidoId, decimal Cantidad);

/// <summary>Un albarán de un pedido con sus líneas, para repartir lo que queda sin facturar.</summary>
public sealed record AlbaranReparto(Guid Id, DateOnly Fecha, int Numero, IReadOnlyList<LineaAlbaranReparto> Lineas);

/// <summary>
/// Reparte entre los albaranes de un pedido lo que cada línea tiene entregado (o recibido) y aún sin facturar.
/// La factura se hace contra el pedido, no contra un albarán concreto, así que lo pendiente de una línea se
/// atribuye a sus albaranes <b>más recientes</b>: lo primero que se entregó es lo primero que se factura. Un
/// albarán está pendiente de facturar mientras le quede alguna cantidad atribuida.
/// </summary>
public static class RepartoPendienteAlbaranes
{
    /// <summary>
    /// Cantidad sin facturar de cada albarán, por línea del pedido. Solo salen los albaranes con algo
    /// pendiente; lo que no cabe en los albaranes (más pendiente que lo entregado con ellos) no se atribuye.
    /// </summary>
    public static IReadOnlyDictionary<Guid, IReadOnlyDictionary<Guid, decimal>> Repartir(
        IReadOnlyDictionary<Guid, decimal> sinFacturarPorLinea, IEnumerable<AlbaranReparto> albaranes)
    {
        ArgumentNullException.ThrowIfNull(sinFacturarPorLinea);
        ArgumentNullException.ThrowIfNull(albaranes);

        var restante = sinFacturarPorLinea.Where(kv => kv.Value > 0m).ToDictionary(kv => kv.Key, kv => kv.Value);
        var resultado = new Dictionary<Guid, IReadOnlyDictionary<Guid, decimal>>();
        if (restante.Count == 0)
        {
            return resultado;
        }

        foreach (var albaran in albaranes.OrderByDescending(a => a.Fecha).ThenByDescending(a => a.Numero))
        {
            var pendiente = new Dictionary<Guid, decimal>();
            foreach (var linea in albaran.Lineas.Where(l => l.Cantidad > 0m))
            {
                if (!restante.TryGetValue(linea.LineaPedidoId, out var queda) || queda <= 0m)
                {
                    continue;
                }

                var parte = Math.Min(queda, linea.Cantidad);
                restante[linea.LineaPedidoId] = queda - parte;
                pendiente[linea.LineaPedidoId] = pendiente.TryGetValue(linea.LineaPedidoId, out var previo) ? previo + parte : parte;
            }

            if (pendiente.Count > 0)
            {
                resultado[albaran.Id] = pendiente;
            }

            if (restante.Values.All(v => v <= 0m))
            {
                break;
            }
        }

        return resultado;
    }
}
