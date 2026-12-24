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

    public void Sumar(IEnumerable<CargoAparte> cargos)
    {
        foreach (var c in cargos)
        {
            Sumar(c.Cargo.CodigoIva, c.Importe);
        }
    }

    /// <param name="moneda">En la que se ha sumado.</param>
    /// <returns>En euros.</returns>
    public IReadOnlyList<BasePorIva> Bases(MonedaDocumento moneda) => _bases.Where(b => b.Value != 0m).Select(b => new BasePorIva(b.Key, moneda.AEuros(Redondeo.Dos(b.Value)))).ToList();
}

/// <summary>Lo entregado con un albarán y sin facturar, de uno de los pedidos de los que sale.</summary>
/// <param name="PedidoId">Null = lo que no sale de ningún pedido.</param>
/// <param name="Bases">Vacío si aún no tiene precio.</param>
public sealed record AlbaranSinFacturar(AlbaranVenta Albaran, Guid? PedidoId, IReadOnlyList<BasePorIva> Bases);

/// <summary>Lo pedido y aún sin servir de un pedido.</summary>
public sealed record PedidoSinServir(PedidoVenta Pedido, IReadOnlyList<BasePorIva> Bases);

/// <summary>
/// Lo vendido que aún no es una factura, en euros, sin IVA y por código: lo entregado con albarán, al precio del albarán, y lo pedido que falta por servir.
/// </summary>
public sealed record PendienteVentas(IReadOnlyList<AlbaranSinFacturar> Albaranes, IReadOnlyList<PedidoSinServir> Pedidos)
{
    /// <summary>
    /// Los cargos y abonos de cada pedido, de cada presupuesto que se entrega sin pedido y de cada albarán se aplican sobre cada parte suya. Los de importe
    /// fijo solo se facturan una vez: van con el primer albarán que se facture de él (o de su línea) o, los de un pedido sin ninguno pendiente, con lo que falta por servir.
    /// </summary>
    /// <param name="pedidos">Los pedidos abiertos y los de los albaranes, aunque estén cancelados.</param>
    /// <param name="presupuestos">Los de los albaranes que no pasaron por un pedido.</param>
    public static PendienteVentas Calcular(IReadOnlyCollection<PedidoVenta> pedidos, IReadOnlyCollection<AlbaranVenta> albaranes, IReadOnlyCollection<Presupuesto>? presupuestos = null)
    {
        ArgumentNullException.ThrowIfNull(pedidos);
        ArgumentNullException.ThrowIfNull(albaranes);
        var documentos = new DocumentosDeEntregas(pedidos, presupuestos ?? []);
        var conFijos = new HashSet<Guid>();
        var entregado = new List<AlbaranSinFacturar>();
        foreach (var a in albaranes.Where(a => a.AdmiteFactura).OrderBy(a => a.Fecha).ThenBy(a => a.Numero))
        {
            var suyos = a.CargosDe(a.ParaCargosPendientes());
            foreach (var grupo in a.Lineas.Where(l => l.PendienteFacturar > 0m).GroupBy(l => l.PedidoId))
            {
                var bases = Bases(grupo.Select(l => new EntregaAFacturar(a, l, l.PendienteFacturar)).ToList(), documentos, c => conFijos.Add(c.Id));
                bases.Sumar(suyos);
                suyos = []; // los del albarán van con lo primero de él
                entregado.Add(new AlbaranSinFacturar(a, grupo.Key, bases.Bases(a.Moneda)));
            }
        }

        var sinServir = pedidos.Select(p => new PedidoSinServir(p, p.PendienteDeServir(c => !conFijos.Contains(c.Id)))).Where(p => p.Bases.Count > 0).ToList();
        return new PendienteVentas(entregado, sinServir);
    }

    /// <summary>Lo que suma lo que se va a facturar de unos albaranes, todos en la misma moneda, con los cargos y abonos de los documentos de los que sale y los suyos.</summary>
    public static IReadOnlyList<BasePorIva> De(IReadOnlyList<EntregaAFacturar> entregas, DocumentosDeEntregas documentos)
    {
        ArgumentNullException.ThrowIfNull(entregas);
        ArgumentNullException.ThrowIfNull(documentos);
        var bases = Bases(entregas, documentos, _ => true);
        foreach (var suyas in entregas.GroupBy(e => e.Albaran))
        {
            bases.Sumar(suyas.Key.CargosDe(suyas.Select(e => e.ParaCargos()).ToList()));
        }

        return bases.Bases(entregas.Count > 0 ? entregas[0].Albaran.Moneda : MonedaDocumento.Euro);
    }

    /// <summary>Lo que suma un albarán de lo que no estaba en un pedido del cliente al que se factura: lo entregado sin él, lo de un pedido que se iba a facturar a otro y sus propios cargos y abonos.</summary>
    public static IReadOnlyList<BasePorIva> SinPedido(AlbaranVenta albaran, DocumentosDeEntregas documentos)
    {
        ArgumentNullException.ThrowIfNull(albaran);
        ArgumentNullException.ThrowIfNull(documentos);
        var bases = Bases(albaran.Lineas.Where(l => l.PendienteFacturar > 0m && (l.PedidoId is null || (documentos.Pedido(l) is { } suyo && suyo.PagadorId != albaran.PagadorId))).Select(l => new EntregaAFacturar(albaran, l, l.PendienteFacturar)).ToList(), documentos, _ => true);
        bases.Sumar(albaran.CargosDe(albaran.ParaCargosPendientes()));
        return bases.Bases(albaran.Moneda);
    }

    /// <summary>Lo entregado y los cargos y abonos de los pedidos y presupuestos de los que sale, sin los del propio albarán.</summary>
    private static SumaPorIva Bases(IReadOnlyList<EntregaAFacturar> entregas, DocumentosDeEntregas documentos, Func<LineaCargoVenta, bool> seCobra)
    {
        var bases = new SumaPorIva();
        foreach (var e in entregas)
        {
            bases.Sumar(e.Linea.CodigoIva, e.Linea.BaseDe(e.Cantidad));
        }

        foreach (var (documento, suyas) in documentos.Repartir(entregas))
        {
            bases.Sumar(documento.CargosDe(suyas.Select(e => e.ParaCargos(documento)).ToList(), seCobra));
        }

        return bases;
    }
}

/// <summary>Lo que se factura ahora de una línea de un albarán.</summary>
public sealed record EntregaAFacturar(AlbaranVenta Albaran, LineaAlbaranVenta Linea, decimal Cantidad)
{
    /// <summary>La línea de la factura que lo cobra.</summary>
    public Guid LineaFacturaId { get; init; } = Guid.NewGuid();

    /// <param name="documento">El pedido o el presupuesto del que sale, para los cargos y abonos de ese documento. Null = los del albarán.</param>
    internal LineaParaCargos ParaCargos(IDocumentoConCargos? documento = null) =>
        Linea.ParaCargos(Cantidad) with { Id = documento switch { PedidoVenta => Linea.LineaPedidoId, Presupuesto => Linea.LineaPresupuestoId, _ => Linea.Id } };
}

/// <summary>Los documentos de los que salen unos albaranes: sus pedidos y los presupuestos que se entregan sin pasar por un pedido.</summary>
public sealed class DocumentosDeEntregas
{
    public static readonly DocumentosDeEntregas Ninguno = new([], []);

    private readonly Dictionary<Guid, PedidoVenta> _pedidos;
    private readonly Dictionary<Guid, Presupuesto> _presupuestos;

    public DocumentosDeEntregas(IEnumerable<PedidoVenta> pedidos, IEnumerable<Presupuesto> presupuestos)
    {
        _pedidos = pedidos.ToDictionary(p => p.Id);
        _presupuestos = presupuestos.ToDictionary(p => p.Id);
    }

    public IReadOnlyCollection<PedidoVenta> Pedidos => _pedidos.Values;

    public IReadOnlyCollection<Presupuesto> Presupuestos => _presupuestos.Values;

    public PedidoVenta? Pedido(LineaAlbaranVenta linea)
    {
        ArgumentNullException.ThrowIfNull(linea);
        return linea.PedidoId is { } id ? _pedidos.GetValueOrDefault(id) : null;
    }

    /// <summary>Lo que sale de cada pedido y de cada presupuesto. Lo que no sale de ninguno no está.</summary>
    public IReadOnlyList<(IDocumentoConCargos Documento, IReadOnlyList<EntregaAFacturar> Entregas)> Repartir(IReadOnlyList<EntregaAFacturar> entregas)
    {
        ArgumentNullException.ThrowIfNull(entregas);
        return entregas.Select(e => (Documento: (IDocumentoConCargos?)Pedido(e.Linea) ?? (e.Linea is { PedidoId: null, PresupuestoId: { } id } ? _presupuestos.GetValueOrDefault(id) : null), Entrega: e))
            .Where(e => e.Documento is not null).GroupBy(e => e.Documento!).Select(g => (g.Key, (IReadOnlyList<EntregaAFacturar>)g.Select(e => e.Entrega).ToList())).ToList();
    }
}
