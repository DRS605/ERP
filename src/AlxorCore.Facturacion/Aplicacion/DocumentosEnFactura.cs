using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>Lo que se factura de una línea de un pedido sin haberla entregado: la mercancía sale con la factura.</summary>
/// <param name="ParaCargos">Con el precio al que se factura.</param>
internal sealed record PedidoAFacturar(PedidoVenta Pedido, LineaPedidoVenta Linea, decimal Cantidad, LineaParaCargos ParaCargos)
{
    /// <summary>La línea de la factura que lo cobra.</summary>
    public Guid LineaFacturaId { get; } = Guid.NewGuid();
}

/// <summary>Lo que se factura de una línea de un presupuesto que no ha pasado por un pedido ni por un albarán.</summary>
/// <param name="ParaCargos">Con el precio al que se factura.</param>
internal sealed record PresupuestoAFacturar(Presupuesto Presupuesto, LineaPresupuesto Linea, decimal Cantidad, LineaParaCargos ParaCargos)
{
    /// <summary>La línea de la factura que lo cobra.</summary>
    public Guid LineaFacturaId { get; } = Guid.NewGuid();
}

/// <summary>Los cargos y abonos de importe fijo de un documento que se factura: solo se cobran una vez.</summary>
/// <param name="Tipo">«pedido», «presupuesto» o «albarán».</param>
/// <param name="Importe">Lo que suman; negativo si son abonos.</param>
/// <param name="SeCobran">Van en esta factura.</param>
public sealed record CargosFijosDeDocumento(Guid DocumentoId, string Tipo, string Numero, IReadOnlyList<string> Conceptos, decimal Importe, bool SeCobran);

/// <summary>
/// Lo que lleva una factura de otros documentos —lo entregado con albaranes, lo pedido que sale con ella y lo ofrecido en presupuestos—, con los cargos y
/// abonos que le tocan a cada uno y lo que hay que anotar en ellos.
/// </summary>
internal sealed class DocumentosEnFactura
{
    private readonly IReadOnlyList<EntregaAFacturar> _entregas;
    private readonly IReadOnlyList<PedidoAFacturar> _directas;
    private readonly IReadOnlyList<PresupuestoAFacturar> _ofrecidas;
    private readonly DocumentosDeEntregas _deEntregas;
    private readonly Dictionary<Guid, PedidoVenta> _pedidos;
    private readonly int _lineas;
    private readonly List<Fuente> _fuentes;
    private readonly HashSet<Guid> _fijos;

    /// <summary>Lo que se factura de un documento.</summary>
    /// <param name="EnFactura">De cada línea suya, la de la factura que la cobra: la última, si van varias.</param>
    private sealed record Fuente(IDocumentoConCargos Documento, List<LineaParaCargos> Lineas, Dictionary<Guid, Guid> EnFactura)
    {
        public HashSet<Guid> Suyas => [.. EnFactura.Keys];
    }

    /// <param name="pedidos">Los de todas las líneas, también los de las que se entregaron.</param>
    /// <param name="presupuestos">Los de todas las líneas, también los que se entregaron sin pasar por un pedido.</param>
    /// <param name="lineas">Cuántas lleva la factura, con las que no salen de ningún documento.</param>
    /// <param name="sinCargosFijosDe">Los documentos cuyos cargos de importe fijo se cobran en otra, o los cargos sueltos.</param>
    public DocumentosEnFactura(IReadOnlyList<EntregaAFacturar> entregas, IReadOnlyList<PedidoAFacturar> directas, IReadOnlyList<PresupuestoAFacturar> ofrecidas, IReadOnlyCollection<PedidoVenta> pedidos,
        IReadOnlyCollection<Presupuesto> presupuestos, int lineas, IReadOnlyCollection<Guid>? sinCargosFijosDe)
    {
        (_entregas, _directas, _ofrecidas, _lineas) = (entregas, directas, ofrecidas, lineas);
        _deEntregas = new DocumentosDeEntregas(pedidos, presupuestos);
        _pedidos = pedidos.ToDictionary(p => p.Id);
        _fuentes = Fuentes().ToList();
        var enOtra = sinCargosFijosDe?.ToHashSet() ?? [];
        _fijos = _fuentes.Where(f => !enOtra.Contains(f.Documento.Id)).SelectMany(f => f.Documento.FijosPorCobrar(f.Suyas)).Select(c => c.Id).Where(id => !enOtra.Contains(id)).ToHashSet();
    }

    /// <summary>Los cargos de importe fijo que cobra la factura.</summary>
    public IReadOnlyCollection<Guid> Fijos => _fijos;

    public IReadOnlyCollection<PedidoVenta> Pedidos => _pedidos.Values;

    private IEnumerable<IDocumentoConCargos> Todos() => _deEntregas.Pedidos.Concat<IDocumentoConCargos>(_deEntregas.Presupuestos).Concat(_entregas.Select(e => e.Albaran).Distinct());

    /// <summary>Lo que la entrega ya sumaba en el riesgo del cliente, sin IVA y en euros: deja de estar pendiente de facturar.</summary>
    public IReadOnlyList<BasePorIva> YaEntregado() => PendienteVentas.De(_entregas, _deEntregas);

    /// <summary>Los documentos de los que salen directamente las líneas.</summary>
    public IReadOnlyCollection<IDocumentoConMoneda> DeDonde() =>
        [.. _entregas.Select(e => e.Albaran).Distinct(), .. _directas.Select(d => d.Pedido).Distinct(), .. _ofrecidas.Select(o => o.Presupuesto).Distinct()];

    /// <summary>Lo que ya sumaba, sin IVA, a su precio y en euros, en lo pedido sin servir.</summary>
    public IReadOnlyList<BasePorIva> YaPedido()
    {
        var pedidas = new List<BasePorIva>();
        foreach (var suyas in _directas.GroupBy(d => d.Pedido))
        {
            var bases = new SumaPorIva();
            foreach (var d in suyas)
            {
                bases.Sumar(d.Linea.CodigoIva, d.Linea.BaseDe(d.Cantidad));
            }

            // Los de importe fijo ya cuentan con lo entregado, si la factura lleva también algo de eso.
            bases.Sumar(suyas.Key.CargosDe(suyas.Select(d => d.Linea.ParaCargos(d.Cantidad)).ToList(), c => _fijos.Contains(c.Id)
                && !_entregas.Any(e => c.LineaId is { } linea ? e.Linea.LineaPedidoId == linea : e.Linea.PedidoId == suyas.Key.Id)));
            pedidas.AddRange(bases.Bases(suyas.Key.Moneda));
        }

        return pedidas;
    }

    /// <summary>De cada documento, lo que se factura de él: primero los pedidos y presupuestos, después los albaranes.</summary>
    private IEnumerable<Fuente> Fuentes() =>
        _deEntregas.Repartir(_entregas).SelectMany(x => x.Entregas.Select(e => (x.Documento, Linea: e.ParaCargos(x.Documento), e.LineaFacturaId)))
            .Concat(_directas.Select(d => ((IDocumentoConCargos)d.Pedido, d.ParaCargos, d.LineaFacturaId)))
            .Concat(_ofrecidas.Select(o => ((IDocumentoConCargos)o.Presupuesto, o.ParaCargos, o.LineaFacturaId)))
            .Concat(_entregas.Select(e => ((IDocumentoConCargos)e.Albaran, e.ParaCargos(), e.LineaFacturaId)))
            .GroupBy(x => x.Item1).Select(g => new Fuente(g.Key, g.Select(x => x.Item2).ToList(),
                g.Where(x => x.Item2.Id is not null).GroupBy(x => x.Item2.Id!.Value).ToDictionary(x => x.Key, x => x.Last().LineaFacturaId)));

    /// <summary>
    /// Los cargos y abonos que van aparte de los pedidos, de los presupuestos que no pasaron por un pedido y de los propios albaranes, cada uno sobre lo suyo.
    /// Los de importe fijo solo van en la primera factura; los demás, en todas. Si la factura lleva algo más, los de todo un documento dicen de cuál son; los de
    /// una línea van con ella.
    /// </summary>
    /// <param name="conOtroIva">Los clientes a los que se iba a facturar alguno y que no llevan el IVA como el de la factura: a los cargos de esos documentos se les pone de nuevo.</param>
    public IReadOnlyList<CargoAparte> Cargos(IReadOnlySet<Guid>? conOtroIva = null) => _fuentes.SelectMany(f =>
    {
        var deNuevo = f.Documento is IDocumentoConPagador { PagadorId: var suyo } && conOtroIva?.Contains(suyo) == true;
        var deQuien = f.Lineas.Count == _lineas ? string.Empty : $" ({Tipo(f.Documento)} {f.Documento.NumeroCompleto})";
        return f.Documento.CargosDe(f.Lineas, c => _fijos.Contains(c.Id))
            .Select(c => c with { Cargo = c.Cargo.EnOtra(f.EnFactura) with { Concepto = c.Cargo.LineaId is null ? c.Cargo.Concepto + deQuien : c.Cargo.Concepto, CodigoIva = deNuevo && !c.EsSuplido ? Impuesto.IvaGeneral.Codigo : c.Cargo.CodigoIva } });
    }).ToList();

    /// <summary>Los clientes a los que se iban a facturar los pedidos, los presupuestos y los albaranes de los que sale.</summary>
    public IEnumerable<Guid> Pagadores() => Todos().OfType<IDocumentoConPagador>().Select(d => d.PagadorId);

    /// <summary>Los documentos con cargos de importe fijo por cobrar, y si se cobran en esta factura.</summary>
    public IReadOnlyList<CargosFijosDeDocumento> CargosFijos() => _fuentes.Select(f => (f.Documento, Suyos: f.Documento.FijosPorCobrar(f.Suyas))).Where(f => f.Suyos.Count > 0)
        .Select(f => new CargosFijosDeDocumento(f.Documento.Id, Tipo(f.Documento), f.Documento.NumeroCompleto, f.Suyos.Select(c => c.Concepto).ToList(), f.Suyos.Sum(c => c.EsAbono ? -c.Valor : c.Valor),
            f.Suyos.Any(c => _fijos.Contains(c.Id)))).ToList();

    private static string Tipo(IDocumentoConCargos documento) => documento switch { PedidoVenta => "pedido", Presupuesto => "presupuesto", _ => "albarán" };

    /// <summary>Anota la factura en los albaranes, en los presupuestos y en los pedidos.</summary>
    public Resultado Anotar(Guid facturaId)
    {
        foreach (var suyas in _entregas.GroupBy(e => e.Albaran))
        {
            var lineas = suyas.GroupBy(e => e.Linea.Id).Select(g => (g.Key, g.Sum(e => e.Cantidad))).ToList();
            if (suyas.Key.Facturar(facturaId, lineas, _fijos) is { EsFallo: true } no)
            {
                return no;
            }
        }

        foreach (var suyas in _ofrecidas.GroupBy(o => o.Presupuesto))
        {
            if (suyas.Key.RegistrarEntrega(suyas.GroupBy(o => o.Linea.Id).Select(g => (g.Key, g.Sum(o => o.Cantidad))).ToList()) is { EsFallo: true } no)
            {
                return no;
            }
        }

        foreach (var presupuesto in _fuentes.Select(f => f.Documento).OfType<Presupuesto>())
        {
            presupuesto.AnotarCargosFijos(facturaId, _fijos);
        }

        foreach (var pedido in Pedidos)
        {
            // De una línea puede ir en la misma factura lo que ya se entregó y lo que sale con ella.
            var suyas = _entregas.Where(e => e.Linea.PedidoId == pedido.Id && e.Linea.LineaPedidoId is not null).Select(e => (LineaId: e.Linea.LineaPedidoId!.Value, e.Cantidad, Entregada: e.Cantidad))
                .Concat(_directas.Where(d => d.Pedido == pedido).Select(d => (LineaId: d.Linea.Id, d.Cantidad, Entregada: 0m)))
                .GroupBy(l => l.LineaId).Select(g => new LineaAFacturarPedido(pedido.Lineas.Single(l => l.Id == g.Key), g.Sum(l => l.Cantidad), g.Sum(l => l.Entregada))).ToList();
            if (pedido.Facturar(facturaId, suyas, _fijos) is { EsFallo: true } no)
            {
                return no;
            }
        }

        return Resultado.Ok();
    }

    /// <summary>La línea de la factura que cobra lo entregado: con lo que dice su albarán.</summary>
    /// <param name="descripcion">Null = la del albarán.</param>
    public static LineaComando Linea(EntregaAFacturar e, PedidoVenta? pedido, string? descripcion = null) =>
        new(e.Cantidad, descripcion ?? e.Linea.Descripcion, e.Linea.PrecioUnitario, e.Linea.CodigoIva, e.Linea.PorcentajeDescuento, e.Linea.ProductoId, e.Linea.CosteUnitario, CantidadEntregada: e.Cantidad)
        {
            Id = e.LineaFacturaId,
            Instantanea = e.Linea.Instantanea(),
            Origen = new OrigenDeLinea(new AlbaranDeLinea(e.Albaran.Id, e.Albaran.NumeroCompleto, e.Albaran.Fecha, e.Albaran.Moneda.EsEuro ? null : e.Albaran.Cambio, e.Linea.Id), pedido is null ? null : new PedidoDeLinea(pedido.Id, pedido.NumeroCompleto),
                FacturarAlbaranesVenta.SuReferencia(e.Albaran, pedido), Entregado: ReceptorDeLinea.De(e.Albaran)),
        };
}
