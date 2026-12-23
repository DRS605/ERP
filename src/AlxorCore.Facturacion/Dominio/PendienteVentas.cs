using AlxorCore.Nucleo.Comun;

namespace AlxorCore.Facturacion.Dominio;

/// <summary>Una suma de bases separada por código de IVA.</summary>
internal sealed class SumaPorIva
{
    private readonly Dictionary<string, decimal> _bases = new(StringComparer.OrdinalIgnoreCase);

    public decimal Total => _bases.Values.Sum();

    public void Sumar(string codigoIva, decimal importe)
    {
        if (importe != 0m)
        {
            _bases[codigoIva] = _bases.GetValueOrDefault(codigoIva) + importe;
        }
    }

    public IReadOnlyList<BasePorIva> Bases() => _bases.Where(b => b.Value != 0m).Select(b => new BasePorIva(b.Key, Redondeo.Dos(b.Value))).ToList();
}

/// <summary>Lo entregado con un albarán y sin facturar, de uno de los pedidos de los que sale.</summary>
/// <param name="PedidoId">Null = lo que no sale de ningún pedido.</param>
/// <param name="Bases">Vacío si aún no tiene precio.</param>
public sealed record AlbaranSinFacturar(AlbaranVenta Albaran, Guid? PedidoId, IReadOnlyList<BasePorIva> Bases);

/// <summary>Lo pedido y aún sin servir de un pedido.</summary>
public sealed record PedidoSinServir(PedidoVenta Pedido, IReadOnlyList<BasePorIva> Bases);

/// <summary>
/// Lo vendido que aún no es una factura, sin IVA y por código: lo entregado con albarán, al precio del albarán, y lo pedido que falta por servir.
/// </summary>
public sealed record PendienteVentas(IReadOnlyList<AlbaranSinFacturar> Albaranes, IReadOnlyList<PedidoSinServir> Pedidos)
{
    /// <summary>
    /// Los cargos y abonos porcentuales de cada pedido se aplican sobre cada parte suya. Los de importe fijo solo se facturan una vez: van con el
    /// primer albarán que se le facture o, si no tiene ninguno pendiente, con lo que falta por servir.
    /// </summary>
    /// <param name="pedidos">Los pedidos abiertos y los de los albaranes, aunque estén cancelados.</param>
    public static PendienteVentas Calcular(IReadOnlyCollection<PedidoVenta> pedidos, IReadOnlyCollection<AlbaranVenta> albaranes)
    {
        ArgumentNullException.ThrowIfNull(pedidos);
        ArgumentNullException.ThrowIfNull(albaranes);
        var porId = pedidos.ToDictionary(p => p.Id);
        var conFijos = new HashSet<Guid>();
        var entregado = new List<AlbaranSinFacturar>();
        foreach (var a in albaranes.Where(a => a.AdmiteFactura).OrderBy(a => a.Fecha).ThenBy(a => a.Numero))
        {
            foreach (var grupo in a.Lineas.Where(l => l.PendienteFacturar > 0m).GroupBy(l => l.PedidoId))
            {
                var pedido = grupo.Key is { } id ? porId.GetValueOrDefault(id) : null;
                entregado.Add(new AlbaranSinFacturar(a, grupo.Key, Bases(grupo.Select(l => (l, l.PendienteFacturar)), pedido, pedido is not null && conFijos.Add(pedido.Id))));
            }
        }

        var sinServir = pedidos.Select(p => new PedidoSinServir(p, p.PendienteDeServir(!conFijos.Contains(p.Id)))).Where(p => p.Bases.Count > 0).ToList();
        return new PendienteVentas(entregado, sinServir);
    }

    /// <summary>Lo que suman esas unidades de unas líneas de albarán, con los cargos y abonos de sus pedidos: lo que se va a facturar de ellas.</summary>
    public static IReadOnlyList<BasePorIva> De(IEnumerable<(LineaAlbaranVenta Linea, decimal Cantidad)> lineas, IReadOnlyDictionary<Guid, PedidoVenta> pedidos)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        ArgumentNullException.ThrowIfNull(pedidos);
        return lineas.GroupBy(l => l.Linea.PedidoId).SelectMany(g => Bases(g, g.Key is { } id ? pedidos.GetValueOrDefault(id) : null, conFijos: true)).ToList();
    }

    private static IReadOnlyList<BasePorIva> Bases(IEnumerable<(LineaAlbaranVenta Linea, decimal Cantidad)> lineas, PedidoVenta? pedido, bool conFijos)
    {
        var bases = new SumaPorIva();
        foreach (var (linea, cantidad) in lineas)
        {
            bases.Sumar(linea.CodigoIva, linea.BaseDe(cantidad));
        }

        pedido?.SumarCargos(bases, bases.Total, conFijos);
        return bases.Bases();
    }
}
