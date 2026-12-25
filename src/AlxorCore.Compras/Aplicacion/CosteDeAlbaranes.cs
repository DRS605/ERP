using AlxorCore.Compras.Dominio;
using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Gastos.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;

namespace AlxorCore.Compras.Aplicacion;

/// <summary>
/// Calcula lo que las facturas de compra suman o restan al coste previsto de un albarán. No parte de los ajustes que tuviera: con las mismas facturas da siempre lo mismo.
/// </summary>
internal static class AjustesDeCoste
{
    private const string Precio = "Precio de factura";
    private const string Impuesto = "Impuesto no deducible";

    /// <param name="pedidos">Los del albarán: los conceptos adicionales de un pedido son de todo lo que se pide en él.</param>
    /// <param name="facturas">Las que cuentan: las suyas, las que facturan conceptos de sus pedidos, las que liquidan conceptos de otros acreedores y las que se le imputan.</param>
    /// <param name="rectificativas">Las que corrigen esas facturas, de la primera a la última.</param>
    public static IReadOnlyList<AjusteDeCoste> De(AlbaranCompra albaran, IReadOnlyList<PedidoCompra> pedidos, IReadOnlyList<GastoDto> facturas, IReadOnlyList<GastoDto>? rectificativas = null)
    {
        ArgumentNullException.ThrowIfNull(albaran);
        return Sumar(facturas.SelectMany(f => ConSusRectificativas(albaran, pedidos, f, rectificativas ?? [])));
    }

    private static List<AjusteDeCoste> Sumar(IEnumerable<AjusteDeCoste> ajustes) =>
        ajustes.GroupBy(a => a with { Importe = 0m }).Select(g => g.Key with { Importe = g.Sum(a => a.Importe) }).Where(a => a.Importe != 0m).ToList();

    /// <summary>Los ajustes de una factura y, con el número de cada rectificativa, lo que cambian al corregir sus líneas.</summary>
    private static List<AjusteDeCoste> ConSusRectificativas(AlbaranCompra albaran, IReadOnlyList<PedidoCompra> pedidos, GastoDto factura, IReadOnlyList<GastoDto> rectificativas)
    {
        var antes = Sumar(new DeUnaFactura(albaran, pedidos, factura).Calcular());
        var todos = new List<AjusteDeCoste>(antes);

        // La línea de la factura que corrige cada una, también si lo hace a través de otra rectificativa.
        var deCual = factura.Lineas.ToDictionary(l => l.Id, l => l.Id);
        foreach (var rectificativa in rectificativas)
        {
            var suyas = rectificativa.Lineas.Where(l => l.Rectifica?.LineaId is { } id && deCual.ContainsKey(id)).ToLookup(l => deCual[l.Rectifica!.LineaId!.Value]);
            foreach (var linea in suyas.SelectMany(g => g.Select(l => (l.Id, Original: g.Key))).ToList())
            {
                deCual[linea.Id] = linea.Original;
            }

            if (suyas.Count == 0 || rectificativa.Rectificacion is not { CambiaElCoste: true } rectificacion)
            {
                continue;
            }

            factura = factura with { Lineas = factura.Lineas.Select(l => suyas.Contains(l.Id) ? Corregida(l, suyas[l.Id].ToList(), rectificacion.Sustituye) : l).ToList() };
            var ahora = Sumar(new DeUnaFactura(albaran, pedidos, factura).Calcular());
            todos.AddRange(Sumar(ahora.Concat(antes.Select(a => a with { Importe = -a.Importe }))).Select(a => a with { FacturaId = rectificativa.Id, Factura = rectificativa.NumeroCompleto ?? string.Empty }));
            antes = ahora;
        }

        return todos;
    }

    /// <summary>La que sustituye a otra dice cómo queda su precio. La que va por diferencias, cuánto cambia.</summary>
    private static LineaGastoDto Corregida(LineaGastoDto linea, List<LineaGastoDto> correcciones, bool sustituye)
    {
        var (valor, noDeducible, cantidad) = (correcciones.Sum(l => l.Base), correcciones.Sum(l => l.NoDeducible), correcciones.Sum(l => l.Cantidad));
        if (!sustituye)
        {
            return linea with { Base = linea.Base + valor, NoDeducible = linea.NoDeducible + noDeducible };
        }

        var parte = cantidad == 0m ? 1m : linea.Cantidad / cantidad;
        return linea with { Base = valor * parte, NoDeducible = noDeducible * parte };
    }

    /// <summary>Lo que pesa la mercancía de una línea en un reparto. Null si no se sabe.</summary>
    /// <param name="cambio">Los euros de una unidad de la moneda del albarán.</param>
    public static decimal? Peso(LineaAlbaran l, RepartoCargo reparto, decimal cambio) => reparto switch
    {
        RepartoCargo.PorKilos => l.Medidas?.Kilos(l.Cantidad),
        RepartoCargo.PorUnidades => l.Cantidad * l.FactorUnidad,
        RepartoCargo.PorBultos => l.Medidas?.Bultos(l.Cantidad),
        _ => l.SinValorar ? null : Redondeo.Dos(l.Importe * cambio),
    };

    /// <summary>Lo que cuesta una línea de una factura, en euros: su base y los impuestos que no se deducen.</summary>
    private static decimal Coste(LineaGastoDto l) => l.Base + l.NoDeducible;

    private sealed class DeUnaFactura
    {
        private readonly AlbaranCompra _albaran;
        private readonly IReadOnlyList<PedidoCompra> _pedidos;
        private readonly GastoDto _factura;
        private readonly List<AjusteDeCoste> _ajustes = [];

        /// <summary>De cada línea del albarán, lo que lleva la factura.</summary>
        private readonly Dictionary<Guid, decimal> _facturado;

        public DeUnaFactura(AlbaranCompra albaran, IReadOnlyList<PedidoCompra> pedidos, GastoDto factura)
        {
            (_albaran, _pedidos, _factura) = (albaran, pedidos, factura);
            _facturado = albaran.Facturaciones.Where(f => f.GastoId == factura.Id && f.LineaId is not null).GroupBy(f => f.LineaId!.Value).ToDictionary(g => g.Key, g => g.Sum(f => f.Cantidad));
        }

        public List<AjusteDeCoste> Calcular()
        {
            foreach (var linea in _albaran.Lineas.Where(l => !l.SinValorar))
            {
                DeLaMercancia(linea);
            }

            foreach (var concepto in _factura.Lineas.Where(l => l.Origen?.ConceptoId is not null).GroupBy(l => l.Origen!.ConceptoId!.Value))
            {
                DeUnConcepto(concepto.Key, concepto.Sum(Coste));
            }

            foreach (var linea in _factura.Lineas)
            {
                foreach (var (concepto, puesto) in linea.Liquida.Select((c, i) => (c, i)).Where(x => x.c.Origen == OrigenConceptoAcreedor.Recepcion && x.c.DocumentoId == _albaran.Id))
                {
                    DeOtroAcreedor(concepto, Redondeo.Parte(Coste(linea), [.. linea.Liquida.Select(c => c.Previsto)], puesto));
                }

                if (linea.Imputa is { } imputa && imputa.ParteDe(_albaran.Id, Coste(linea)) is var suyo and not 0m)
                {
                    var pesos = _albaran.Lineas.Where(l => l.ProductoId is not null).Select(l => (Linea: l, Peso: Peso(l, imputa.Reparto, _albaran.Cambio) ?? 0m)).ToList();
                    Repartir(OrigenAjusteCoste.Imputacion, linea.Descripcion, suyo, pesos.Exists(p => p.Peso != 0m) ? pesos : pesos.ConvertAll(p => (p.Linea, p.Linea.Cantidad)));
                }
            }

            return _ajustes;
        }

        /// <summary>El precio de la factura frente al del albarán, y su impuesto no deducible.</summary>
        private void DeLaMercancia(LineaAlbaran linea)
        {
            var suyas = DeMercancia().Where(l => l.Origen!.LineaAlbaranId == linea.Id).ToList();
            Diferencia(linea, suyas.Sum(l => l.Cantidad), suyas.Sum(l => l.Base), suyas.Sum(l => l.NoDeducible));

            // Lo que la factura del pedido llevaba antes de que llegara la mercancía: la parte de sus líneas que se ha recibido con este albarán.
            var anticipado = _albaran.Facturaciones.Where(f => f.GastoId == _factura.Id && f.LineaId == linea.Id && f.Anticipada).Sum(f => f.Cantidad);
            var delPedido = anticipado == 0m ? [] : DeMercancia().Where(l => l.Origen!.LineaAlbaranId is null && l.Origen.LineaPedidoId == linea.LineaPedidoId).ToList();
            if (delPedido.Sum(l => l.Cantidad) is var total and > 0m)
            {
                Diferencia(linea, anticipado, delPedido.Sum(l => l.Base) * anticipado / total, delPedido.Sum(l => l.NoDeducible) * anticipado / total);
            }
        }

        private IEnumerable<LineaGastoDto> DeMercancia() => _factura.Lineas.Where(l => l.Origen is { ConceptoId: null });

        private void Diferencia(LineaAlbaran linea, decimal cantidad, decimal facturado, decimal noDeducible)
        {
            // Un céntimo de más o de menos es del redondeo, no del precio.
            if (cantidad > 0m && Redondeo.Dos(facturado) - _albaran.Moneda.AEuros(linea.ImporteDe(cantidad)) is var diferencia && Math.Abs(diferencia) > 0.01m)
            {
                Anotar(linea, OrigenAjusteCoste.Precio, Precio, diferencia);
            }

            Anotar(linea, OrigenAjusteCoste.Impuesto, Impuesto, Redondeo.Dos(noDeducible));
        }

        /// <summary>Un concepto adicional del proveedor que va aparte y es parte del coste, del albarán o de uno de sus pedidos.</summary>
        private void DeUnConcepto(Guid id, decimal coste)
        {
            if (_albaran.Conceptos.FirstOrDefault(c => c.Id == id) is { } propio)
            {
                Repartir(propio, coste, heredado: false, _albaran.Lineas.Select(l => (l.Id, Linea: (LineaDeCompra)l, Entera: l.Cantidad, Facturada: _facturado.GetValueOrDefault(l.Id))).ToList(), _albaran.Lineas.Select(l => (l, l.Id)));
            }
            else if (_pedidos.FirstOrDefault(p => p.Conceptos.Any(c => c.Id == id)) is { } pedido)
            {
                var facturadas = DeMercancia().Where(l => l.Origen!.LineaPedidoId is not null).GroupBy(l => l.Origen!.LineaPedidoId!.Value).ToDictionary(g => g.Key, g => g.Sum(l => l.Cantidad));
                Repartir(pedido.Conceptos.First(c => c.Id == id), coste, heredado: true, pedido.Lineas.Select(l => (l.Id, Linea: (LineaDeCompra)l, Entera: l.CantidadEnPie, Facturada: facturadas.GetValueOrDefault(l.Id))).ToList(),
                    _albaran.Lineas.Where(l => l.PedidoId == pedido.Id && l.LineaPedidoId is not null).Select(l => (l, l.LineaPedidoId!.Value)));
            }
        }

        /// <param name="documento">Todas las líneas del documento del concepto.</param>
        /// <param name="recibidas">Las del albarán, con la línea de aquel documento de la que son.</param>
        private void Repartir(ConceptoDeCompra concepto, decimal coste, bool heredado, List<(Guid Id, LineaDeCompra Linea, decimal Entera, decimal Facturada)> documento, IEnumerable<(LineaAlbaran Linea, Guid Suya)> recibidas)
        {
            if (!concepto.EnCoste)
            {
                return;
            }

            // Uno de importe fijo es de toda la mercancía; los demás se facturan con la suya.
            var conSuMercancia = concepto.Calculo != CalculoCargo.Importe && documento.Exists(l => l.Facturada > 0m);
            var suyas = documento.Where(l => concepto.LineaId is null || concepto.LineaId == l.Id).Select(l => (l.Id, l.Linea, Cantidad: conSuMercancia ? l.Facturada : l.Entera)).ToList();
            var parte = suyas.ToDictionary(l => l.Id, l => l.Linea.DeUnConcepto(concepto));
            if (suyas.Sum(l => l.Cantidad * parte[l.Id]) == 0m)
            {
                // Sin un importe previsto, por lo que vale cada línea.
                parte = suyas.ToDictionary(l => l.Id, l => l.Linea.PrecioNeto);
                parte = suyas.Sum(l => l.Cantidad * parte[l.Id]) == 0m ? suyas.ToDictionary(l => l.Id, _ => 1m) : parte;
            }

            var total = suyas.Sum(l => l.Cantidad * parte[l.Id]);
            if (total != 0m)
            {
                Anotar(OrigenAjusteCoste.Concepto, concepto.Concepto, recibidas.Where(r => parte.ContainsKey(r.Suya)).Select(r => (r.Linea, Importe:
                    (conSuMercancia ? _facturado.GetValueOrDefault(r.Linea.Id) : r.Linea.Cantidad)
                    * ((coste * parte[r.Suya] / total) - (r.Linea.Conceptos.Where(c => c.Orden == concepto.Orden && c.Heredado == heredado).Sum(c => c.PorUnidad) * _albaran.Cambio)))));
            }
        }

        /// <summary>Un concepto que solo es coste y factura otro: el flete, el seguro…</summary>
        private void DeOtroAcreedor(ConceptoLiquidado liquidado, decimal coste)
        {
            var previstas = _albaran.Lineas.Select(l => (Linea: l, Previsto: l.Cantidad * _albaran.Cambio * l.Conceptos
                .Where(c => c.Destino == DestinoCargo.SoloCoste && c.Acreedor?.Id == _factura.ProveedorId && string.Equals(c.Concepto, liquidado.Concepto, StringComparison.Ordinal)).Sum(c => c.PorUnidad))).ToList();
            if (previstas.Sum(p => p.Previsto) is var previsto and not 0m)
            {
                Anotar(OrigenAjusteCoste.Acreedor, liquidado.Concepto, previstas.Select(p => (p.Linea, (coste / previsto * p.Previsto) - p.Previsto)));
                return;
            }

            // El albarán ya no lo tiene, pero se ha pagado por él.
            var valen = _albaran.Lineas.Select(l => (Linea: l, Peso: l.Importe)).ToList();
            Repartir(OrigenAjusteCoste.Acreedor, liquidado.Concepto, coste, valen.Exists(v => v.Peso != 0m) ? valen : valen.ConvertAll(v => (v.Linea, v.Linea.Cantidad)));
        }

        private void Repartir(OrigenAjusteCoste origen, string concepto, decimal importe, List<(LineaAlbaran Linea, decimal Peso)> pesos)
        {
            if (pesos.Sum(p => p.Peso) is var total and not 0m)
            {
                Anotar(origen, concepto, pesos.Select(p => (p.Linea, importe * p.Peso / total)));
            }
        }

        /// <summary>Entre todas suman lo mismo que sin redondear: el céntimo que falte o sobre pasa a la siguiente.</summary>
        private void Anotar(OrigenAjusteCoste origen, string concepto, IEnumerable<(LineaAlbaran Linea, decimal Importe)> importes)
        {
            var lineas = importes.ToList();
            if (Math.Abs(Redondeo.Dos(lineas.Sum(l => l.Importe))) <= 0.01m && lineas.TrueForAll(l => Math.Abs(l.Importe) <= 0.01m))
            {
                return;
            }

            var (exacto, repartido) = (0m, 0m);
            foreach (var (linea, importe) in lineas)
            {
                exacto += importe;
                var suyo = Redondeo.Dos(exacto) - repartido;
                repartido += suyo;
                Anotar(linea, origen, concepto, suyo);
            }
        }

        private void Anotar(LineaAlbaran linea, OrigenAjusteCoste origen, string concepto, decimal importe)
        {
            if (importe != 0m)
            {
                _ajustes.Add(new AjusteDeCoste(linea.Id, origen, concepto, importe, _factura.Id, _factura.NumeroCompleto ?? string.Empty));
            }
        }
    }
}

/// <summary>
/// Mantiene el coste con el que ha entrado cada mercancía: al registrar, corregir, aprobar o anular una factura de compra, el de los albaranes a los que afecta. Una factura pendiente de
/// aprobación no cuenta hasta que se aprueba.
/// </summary>
public sealed class CosteDeAlbaranes
{
    private readonly IRepositorioAlbaranes _albaranes;
    private readonly IRepositorioPedidos _pedidos;
    private readonly IConsultaGastos _gastos;
    private readonly IConsultaFacturasEnElCoste _enElCoste;
    private readonly AlmacenDeAlbaranesCompra _almacen;
    private readonly IUnidadDeTrabajoCompras _unidad;

    public CosteDeAlbaranes(IRepositorioAlbaranes albaranes, IRepositorioPedidos pedidos, IConsultaGastos gastos, IConsultaFacturasEnElCoste enElCoste, AlmacenDeAlbaranesCompra almacen, IUnidadDeTrabajoCompras unidad) =>
        (_albaranes, _pedidos, _gastos, _enElCoste, _almacen, _unidad) = (albaranes, pedidos, gastos, enElCoste, almacen, unidad);

    /// <summary>Una factura que estaba pendiente se ha aprobado: desde ahora cuenta.</summary>
    public async Task AprobadaAsync(Guid empresaId, Guid facturaId, CancellationToken ct = default)
    {
        await _unidad.BloquearAsync(Turnos.Compras(empresaId), ct).ConfigureAwait(false);
        if (await _gastos.ObtenerAsync(facturaId, ct).ConfigureAwait(false) is { } factura)
        {
            await AjustarAsync(empresaId, factura, await _albaranes.ListarPorGastoAsync(empresaId, facturaId, ct).ConfigureAwait(false), ct).ConfigureAwait(false);
            await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        }
    }

    /// <summary>Vuelve a calcular el coste de los albaranes a los que afecta una factura y corrige el de su mercancía en el almacén. Quien lo pide guarda los albaranes.</summary>
    /// <param name="suyos">Los que factura o facturaba, que pueden no estar guardados aún.</param>
    internal async Task AjustarAsync(Guid empresaId, GastoDto factura, IEnumerable<AlbaranCompra> suyos, CancellationToken ct)
    {
        // Una rectificativa afecta a la mercancía de las facturas que corrige.
        var corregidas = new List<GastoDto>();
        for (var pendientes = new Queue<GastoDto>([factura]); pendientes.TryDequeue(out var esta);)
        {
            foreach (var id in (esta.Rectificacion?.Facturas ?? []).Select(f => f.FacturaId).OfType<Guid>().Where(id => id != factura.Id && !corregidas.Exists(c => c.Id == id)).ToList())
            {
                if (await _gastos.ObtenerAsync(id, ct).ConfigureAwait(false) is { } corregida)
                {
                    corregidas.Add(corregida);
                    pendientes.Enqueue(corregida);
                    suyos = suyos.Concat(await _albaranes.ListarPorGastoAsync(empresaId, id, ct).ConfigureAwait(false));
                }
            }
        }

        var lineas = corregidas.Prepend(factura).SelectMany(f => f.Lineas).ToList();
        var liquidados = lineas.SelectMany(l => l.Liquida).Where(c => c.Origen == OrigenConceptoAcreedor.Recepcion).Select(c => c.DocumentoId);
        var imputados = lineas.SelectMany(l => l.Imputa?.Albaranes ?? []).Select(a => a.Id);
        var deConceptos = lineas.Select(l => l.Origen).Where(o => o is { ConceptoId: not null, AlbaranId: null }).Select(o => o!.PedidoId).OfType<Guid>().Distinct().ToList();
        var afectados = await _albaranes.ParaCosteAsync(empresaId, factura.Id, [.. liquidados.Concat(imputados).Distinct()], deConceptos, ct).ConfigureAwait(false);
        await RecalcularAsync(suyos.Concat(afectados), factura, null, ct).ConfigureAwait(false);
    }

    /// <summary>Lo mismo cuando la factura se ha anulado o ya no existe.</summary>
    /// <param name="pedidos">Los que facturaba: sus conceptos adicionales eran de toda su mercancía.</param>
    internal async Task SinFacturaAsync(Guid empresaId, Guid facturaId, IEnumerable<AlbaranCompra> suyos, IEnumerable<PedidoCompra> pedidos, CancellationToken ct) =>
        await RecalcularAsync(suyos.Concat(await _albaranes.ParaCosteAsync(empresaId, facturaId, [], [.. pedidos.Select(p => p.Id)], ct).ConfigureAwait(false)), null, facturaId, ct).ConfigureAwait(false);

    /// <summary>Lo mismo cuando cambia lo que se espera de un pedido con conceptos facturados: son de la mercancía que queda en pie.</summary>
    internal async Task DePedidoAsync(PedidoCompra pedido, CancellationToken ct)
    {
        if (pedido.Facturaciones.Any(f => f.ConceptoId is not null))
        {
            await RecalcularAsync(await _albaranes.DePedidosAsync(pedido.EmpresaId, [pedido.Id], ct).ConfigureAwait(false), null, null, ct).ConfigureAwait(false);
        }
    }

    private async Task RecalcularAsync(IEnumerable<AlbaranCompra> albaranes, GastoDto? conocida, Guid? sinContar, CancellationToken ct)
    {
        foreach (var albaran in albaranes.DistinctBy(a => a.Id))
        {
            if (await CalcularAsync(albaran, conocida, sinContar, ct).ConfigureAwait(false))
            {
                await _almacen.CorregirCostesAsync(albaran, ct).ConfigureAwait(false);
            }
        }
    }

    /// <summary>Pone en un albarán los ajustes de coste de las facturas que ya están registradas.</summary>
    /// <param name="conocida">Una de ellas, si ya se tiene leída.</param>
    /// <param name="sinContar">Una que ya no cuenta, aunque aún se pueda leer.</param>
    /// <returns>Si han cambiado.</returns>
    internal async Task<bool> CalcularAsync(AlbaranCompra albaran, GastoDto? conocida, Guid? sinContar, CancellationToken ct)
    {
        if (albaran.Estado is EstadoAlbaranCompra.Anulado)
        {
            return albaran.AjustarCoste([]);
        }

        var pedidos = new List<PedidoCompra>();
        foreach (var id in albaran.PedidoIds)
        {
            if (await _pedidos.ObtenerPorIdAsync(id, ct).ConfigureAwait(false) is { } pedido)
            {
                pedidos.Add(pedido);
            }
        }

        var ids = albaran.GastoIds.Concat(pedidos.SelectMany(p => p.Facturaciones).Where(f => f.ConceptoId is not null).Select(f => f.GastoId))
            .Concat(await _enElCoste.DelAlbaranAsync(albaran.EmpresaId, albaran.Id, ct).ConfigureAwait(false)).Distinct().Where(id => id != sinContar).ToList();
        var facturas = await LeerAsync(ids, conocida, ct).ConfigureAwait(false);

        // Las que corrigen a esas, y las que corrigen a las rectificativas.
        var rectificativas = new List<GastoDto>();
        for (var nuevas = facturas; nuevas.Count > 0;)
        {
            var suyas = await _gastos.RectificativasDeAsync(albaran.EmpresaId, nuevas.ConvertAll(f => f.Id), ct).ConfigureAwait(false);
            nuevas = await LeerAsync(suyas.Select(r => r.Id).Distinct().Where(id => id != sinContar && !rectificativas.Exists(r => r.Id == id)), conocida, ct).ConfigureAwait(false);
            rectificativas.AddRange(nuevas);
        }

        return albaran.AjustarCoste(AjustesDeCoste.De(albaran, pedidos, EnOrden(facturas), EnOrden(rectificativas)));
    }

    private static List<GastoDto> EnOrden(List<GastoDto> facturas) => [.. facturas.OrderBy(f => f.CreadoEn).ThenBy(f => f.NumeroCompleto, StringComparer.Ordinal)];

    /// <summary>Las facturas que cuentan: ni anuladas ni pendientes de aprobación.</summary>
    private async Task<List<GastoDto>> LeerAsync(IEnumerable<Guid> ids, GastoDto? conocida, CancellationToken ct)
    {
        var facturas = new List<GastoDto>();
        foreach (var id in ids.ToList())
        {
            var factura = id == conocida?.Id ? conocida : await _gastos.ObtenerAsync(id, ct).ConfigureAwait(false);
            if (factura?.Estado == nameof(EstadoGasto.Registrado))
            {
                facturas.Add(factura);
            }
        }

        return facturas;
    }
}
