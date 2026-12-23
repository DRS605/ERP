using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>Cuánto se entrega de los pedidos según lo que hay en el almacén.</summary>
public enum QueSeEntrega
{
    /// <summary>De cada línea, lo que haya. Lo demás queda pendiente.</summary>
    LoQueHay = 1,

    /// <summary>Solo los pedidos de los que se puede entregar todo lo pendiente. La mercancía de los demás queda para los siguientes.</summary>
    SoloCompletos = 2,

    /// <summary>Todo lo pendiente, aunque no lo haya: el almacén queda en negativo.</summary>
    Todo = 3,
}

/// <summary>Lo que se entrega de una línea de un pedido.</summary>
/// <param name="Quiere">Lo que se quiere entregar: lo pendiente, si no se dice otra cosa.</param>
/// <param name="Hay">Lo que se le puede dar de lo pendiente. Null = no sale del almacén.</param>
/// <param name="Acompana">Un servicio o una línea sin artículo: va con la mercancía.</param>
internal sealed record LineaRepartida(LineaPedidoVenta Linea, decimal Quiere, decimal? Hay, decimal Cantidad, bool Acompana)
{
    public decimal Falta => Hay is { } hay ? Math.Max(0m, Quiere - hay) : 0m;
}

/// <summary>Lo que se entrega de un pedido.</summary>
/// <param name="Almacenes">De dónde sale lo que lleva control de existencias.</param>
internal sealed record PedidoRepartido(IReadOnlyList<LineaRepartida> Lineas, IReadOnlyList<Guid> Almacenes)
{
    public bool Sale => Lineas.Any(l => l.Cantidad > 0m);
}

/// <summary>
/// Reparte lo que hay en el almacén entre los pedidos, uno detrás de otro. Cada uno coge primero lo que tiene reservado y después lo que nadie ha reservado; lo
/// que se le da ya no está para los siguientes.
/// </summary>
internal sealed class RepartoDeStock
{
    private readonly StockParaEntregar _stock;
    private readonly Func<Guid, bool> _esServicio;
    private readonly Dictionary<(Guid Articulo, Guid Almacen), decimal> _libre;
    private readonly Dictionary<(Guid Articulo, Guid Almacen, Guid Pedido), decimal> _reservado;

    /// <param name="esServicio">Los servicios van con la mercancía: no se entregan solos si falta ella.</param>
    public RepartoDeStock(StockParaEntregar stock, Func<Guid, bool> esServicio)
    {
        _stock = stock;
        _esServicio = esServicio;
        _libre = stock.Articulos.SelectMany(a => a.Value.Libre.Select(l => (Clave: (a.Key, l.Key), l.Value))).ToDictionary(x => x.Clave, x => x.Value);
        _reservado = stock.Articulos.SelectMany(a => a.Value.Reservado.Select(r => (Clave: (a.Key, r.Key.AlmacenId, r.Key.OrigenId), r.Value))).ToDictionary(x => x.Clave, x => x.Value);
    }

    /// <param name="soloDe">El almacén del que sale el pedido. Null = de donde esté reservado o lo haya.</param>
    /// <param name="cantidades">Lo que se quiere entregar de cada línea, por su identificador. De las que no están, todo lo pendiente.</param>
    public PedidoRepartido Repartir(PedidoVenta pedido, Guid? soloDe, QueSeEntrega que, IReadOnlyDictionary<Guid, decimal>? cantidades = null)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        var pendientes = pedido.Lineas.Where(l => l.PendienteServir > 0m)
            .Select(l => (Linea: l, Quiere: cantidades is not null && cantidades.TryGetValue(l.Id, out var dicha) ? Math.Clamp(dicha, 0m, l.PendienteServir) : l.PendienteServir)).ToList();
        var necesita = pendientes.SelectMany(l => l.Linea.Mercancia(l.Quiere)).Where(m => Limitado(m.ProductoId)).GroupBy(m => m.ProductoId).ToDictionary(g => g.Key, g => g.Sum(m => m.Cantidad));
        var toma = new Toma(this, pedido.Id, soloDe is { } unico ? [unico] : DeDonde(pedido.Id, necesita));
        var lineas = new List<LineaRepartida>();
        foreach (var (l, quiere) in pendientes)
        {
            if (l.Mercancia(l.PendienteServir).Any(m => Limitado(m.ProductoId)))
            {
                var hay = toma.Hay(l, l.PendienteServir);
                var coge = quiere <= hay ? quiere : toma.Hay(l, quiere);
                toma.Coger(l, coge);
                lineas.Add(new LineaRepartida(l, quiere, hay, que == QueSeEntrega.Todo ? quiere : coge, false));
            }
            else
            {
                lineas.Add(new LineaRepartida(l, quiere, null, quiere, l.ProductoId is not { } id || _esServicio(id)));
            }
        }

        // Lo que acompaña no sale solo: si de la mercancía que se quiere no hay nada, espera con ella.
        var nada = lineas.Exists(l => !l.Acompana && l.Quiere > 0m) && !lineas.Exists(l => !l.Acompana && l.Cantidad > 0m);
        if (nada || (que == QueSeEntrega.SoloCompletos && lineas.Exists(l => l.Falta > 0m)))
        {
            return new PedidoRepartido(lineas.ConvertAll(l => l with { Cantidad = 0m }), []);
        }

        return new PedidoRepartido(lineas, toma.Confirmar());
    }

    private bool Limitado(Guid articulo) => _stock.Articulos.ContainsKey(articulo);

    /// <summary>
    /// De qué almacenes se coge y en qué orden: antes de los que ya se lo guardan. Si no tiene nada reservado, de uno que lo tenga todo; y si no lo hay, del de la
    /// empresa y después de los que más tengan.
    /// </summary>
    private List<Guid> DeDonde(Guid pedido, Dictionary<Guid, decimal> necesita)
    {
        var suyos = _reservado.Where(r => r.Key.Pedido == pedido && r.Value > 0m && necesita.ContainsKey(r.Key.Articulo)).GroupBy(r => r.Key.Almacen)
            .OrderByDescending(g => g.Sum(r => r.Value)).Select(g => g.Key).ToList();
        var conAlgo = _libre.Where(l => l.Value > 0m && necesita.ContainsKey(l.Key.Articulo)).GroupBy(l => l.Key.Almacen)
            .Select(g => (Id: g.Key, Hay: g.Sum(l => Math.Min(l.Value, necesita[l.Key.Articulo])))).ToList();
        if (suyos.Count == 0)
        {
            var todo = conAlgo.Where(a => necesita.All(n => _libre.GetValueOrDefault((n.Key, a.Id)) >= n.Value)).OrderBy(a => a.Id == _stock.PorDefecto ? 0 : 1)
                .ThenBy(a => _stock.Almacenes.GetValueOrDefault(a.Id), StringComparer.CurrentCulture).Select(a => a.Id).ToList();
            if (todo.Count > 0)
            {
                return [todo[0]];
            }
        }

        return suyos.Concat(conAlgo.OrderBy(a => a.Id == _stock.PorDefecto ? 0 : 1).ThenByDescending(a => a.Hay).ThenBy(a => _stock.Almacenes.GetValueOrDefault(a.Id), StringComparer.CurrentCulture).Select(a => a.Id))
            .Distinct().ToList();
    }

    /// <summary>Lo que va cogiendo un pedido. No cuenta para los demás hasta que se confirma.</summary>
    private sealed class Toma(RepartoDeStock reparto, Guid pedido, List<Guid> almacenes)
    {
        private readonly Dictionary<(Guid Articulo, Guid Almacen), decimal> _delReservado = [];
        private readonly Dictionary<(Guid Articulo, Guid Almacen), decimal> _delLibre = [];

        /// <summary>De tantas unidades de una línea, las que se pueden dar con lo que queda. De un kit que no llega a todas, unidades enteras.</summary>
        public decimal Hay(LineaPedidoVenta l, decimal unidades)
        {
            if (l.Kit is null)
            {
                return Math.Min(unidades, Queda(l.ProductoId!.Value));
            }

            if (Cabe(l, unidades))
            {
                return unidades;
            }

            var porUnidad = l.Kit.Componentes.Where(c => c.Cantidad > 0m && reparto.Limitado(c.ProductoId)).GroupBy(c => c.ProductoId).Select(g => (Articulo: g.Key, Cantidad: g.Sum(c => c.Cantidad)));
            var enteras = Math.Min(Math.Floor(unidades), Math.Floor(porUnidad.Min(c => Queda(c.Articulo) / c.Cantidad)));
            return enteras > 0m && !Cabe(l, enteras) ? enteras - 1m : Math.Max(0m, enteras);
        }

        public void Coger(LineaPedidoVenta l, decimal unidades)
        {
            foreach (var (articulo, cantidad) in l.Mercancia(unidades).Where(m => reparto.Limitado(m.ProductoId)))
            {
                var resto = cantidad;
                foreach (var delReservado in (bool[])[true, false])
                {
                    foreach (var almacen in almacenes.TakeWhile(_ => resto > 0m))
                    {
                        var coger = Math.Min(resto, Queda(articulo, almacen, delReservado));
                        if (coger > 0m)
                        {
                            var cogido = delReservado ? _delReservado : _delLibre;
                            cogido[(articulo, almacen)] = cogido.GetValueOrDefault((articulo, almacen)) + coger;
                            resto -= coger;
                        }
                    }
                }
            }
        }

        public List<Guid> Confirmar()
        {
            foreach (var ((articulo, almacen), cantidad) in _delReservado)
            {
                reparto._reservado[(articulo, almacen, pedido)] -= cantidad;
            }

            foreach (var (clave, cantidad) in _delLibre)
            {
                reparto._libre[clave] -= cantidad;
            }

            return almacenes.Where(a => _delReservado.Keys.Concat(_delLibre.Keys).Any(c => c.Almacen == a)).ToList();
        }

        private bool Cabe(LineaPedidoVenta l, decimal unidades) =>
            l.Mercancia(unidades).Where(m => reparto.Limitado(m.ProductoId)).GroupBy(m => m.ProductoId).All(g => Queda(g.Key) >= g.Sum(m => m.Cantidad));

        private decimal Queda(Guid articulo) => almacenes.Sum(a => Queda(articulo, a, true) + Queda(articulo, a, false));

        private decimal Queda(Guid articulo, Guid almacen, bool delReservado) => delReservado
            ? reparto._reservado.GetValueOrDefault((articulo, almacen, pedido)) - _delReservado.GetValueOrDefault((articulo, almacen))
            : reparto._libre.GetValueOrDefault((articulo, almacen)) - _delLibre.GetValueOrDefault((articulo, almacen));
    }
}
