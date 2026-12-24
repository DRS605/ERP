using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Tiempo;
using Microsoft.EntityFrameworkCore;

namespace AlxorCore.Facturacion.Infraestructura;

/// <summary>
/// Reconstruye la historia de una venta con lo que cada documento guarda de los otros. Las facturas anuladas sueltan sus albaranes y sus pedidos para que se
/// puedan volver a facturar; de ellas queda lo que dicen sus propias líneas, y así también salen.
/// </summary>
internal sealed class ConsultaTrazaVentas : IConsultaTrazaVentas
{
    private readonly FacturacionDbContext _contexto;
    private readonly IReloj _reloj;

    public ConsultaTrazaVentas(FacturacionDbContext contexto, IReloj reloj)
    {
        _contexto = contexto;
        _reloj = reloj;
    }

    public async Task<IReadOnlyList<DocumentoDeTraza>> DeAsync(Guid empresaId, DocumentoVenta tipo, Guid id, CancellationToken ct = default)
    {
        var historia = tipo switch
        {
            DocumentoVenta.Presupuesto => await DePresupuestoAsync(empresaId, id, ct).ConfigureAwait(false),
            DocumentoVenta.Pedido => await DePedidosAsync(empresaId, [id], null, ct).ConfigureAwait(false),
            DocumentoVenta.Albaran => await DeReposicionAsync(empresaId, id, ct).ConfigureAwait(false) ?? await DeAlbaranesAsync(empresaId, [id], [], ct).ConfigureAwait(false),
            DocumentoVenta.Factura or DocumentoVenta.Rectificativa => await DeFacturaAsync(empresaId, id, ct).ConfigureAwait(false),
            DocumentoVenta.CartaPorte => await DeCartaAsync(empresaId, id, ct).ConfigureAwait(false),
            DocumentoVenta.Devolucion => await DeDevolucionAsync(empresaId, id, ct).ConfigureAwait(false),
            DocumentoVenta.Reclamacion => await DeReclamacionAsync(empresaId, id, ct).ConfigureAwait(false),
            _ => null,
        };
        return historia is null ? [] : await ContarAsync(empresaId, historia, ct).ConfigureAwait(false);
    }

    /// <summary>Lo que se ha encontrado de una venta.</summary>
    /// <param name="Suya">De un albarán que lleva cosas de varios pedidos, qué líneas son de esta historia.</param>
    /// <param name="Carta">La carta de porte desde la que se mira: sale aunque no sea de ningún albarán.</param>
    /// <param name="Reclamacion">La reclamación desde la que se mira: sale aunque no sea de nada en concreto.</param>
    private sealed record Historia(List<Presupuesto> Presupuestos, List<PedidoVenta> Pedidos, List<AlbaranVenta> Albaranes, List<Factura> Facturas, Func<AlbaranVenta, LineaAlbaranVenta, bool> Suya, Guid? Carta = null,
        Guid? Reclamacion = null);

    private IQueryable<Presupuesto> Presupuestos(Guid empresaId) => _contexto.Presupuestos.AsNoTracking().Where(p => p.EmpresaId == empresaId);

    private IQueryable<PedidoVenta> Pedidos(Guid empresaId) => _contexto.PedidosVenta.AsNoTracking().AsSplitQuery().Where(p => p.EmpresaId == empresaId);

    private IQueryable<AlbaranVenta> Albaranes(Guid empresaId) => _contexto.AlbaranesVenta.AsNoTracking().AsSplitQuery().Where(a => a.EmpresaId == empresaId);

    private IQueryable<CartaPorte> Cartas(Guid empresaId) => _contexto.CartasPorte.AsNoTracking().AsSplitQuery().Where(c => c.EmpresaId == empresaId);

    private IQueryable<ReclamacionVenta> Reclamaciones(Guid empresaId) => _contexto.ReclamacionesVenta.AsNoTracking().AsSplitQuery().Where(r => r.EmpresaId == empresaId);

    private IQueryable<Factura> Facturas(Guid empresaId) => _contexto.Facturas.AsNoTracking().AsSplitQuery().Where(f => f.EmpresaId == empresaId);

    private async Task<Historia?> DePresupuestoAsync(Guid empresaId, Guid id, CancellationToken ct)
    {
        if (await Presupuestos(empresaId).SingleOrDefaultAsync(p => p.Id == id, ct).ConfigureAwait(false) is not { } presupuesto)
        {
            return null;
        }

        var pedidos = await Pedidos(empresaId).Where(p => p.Lineas.Any(l => l.PresupuestoId == id)).Select(p => p.Id).ToListAsync(ct).ConfigureAwait(false);
        return await DePedidosAsync(empresaId, pedidos, presupuesto, ct).ConfigureAwait(false);
    }

    /// <summary>Lo que ha salido de unos pedidos o, además, de un presupuesto que se ha entregado o facturado sin pasar por un pedido.</summary>
    private async Task<Historia?> DePedidosAsync(Guid empresaId, List<Guid> ids, Presupuesto? presupuesto, CancellationToken ct)
    {
        var pedidos = ids.Count == 0 ? [] : await Pedidos(empresaId).Where(p => ids.Contains(p.Id)).ToListAsync(ct).ConfigureAwait(false);
        if (presupuesto is null && pedidos.Count == 0)
        {
            return null;
        }

        var delPresupuesto = presupuesto?.Id;
        var albaranes = await Albaranes(empresaId).Where(a => a.Lineas.Any(l => (l.PedidoId != null && ids.Contains(l.PedidoId.Value)) || (delPresupuesto != null && l.PresupuestoId == delPresupuesto)))
            .ToListAsync(ct).ConfigureAwait(false);
        bool Suya(AlbaranVenta a, LineaAlbaranVenta l) => (l.PedidoId is { } pedido && ids.Contains(pedido)) || (delPresupuesto is not null && l.PresupuestoId == delPresupuesto);

        // Un albarán con lo de varios pedidos puede ir en varias facturas: solo valen las que llevan algo de estos.
        var facturas = albaranes.SelectMany(a => FacturasDe(a, Suya)).Concat(pedidos.SelectMany(p => p.FacturaIds)).Concat(presupuesto?.FacturaId is { } directa ? [directa] : []).Distinct().ToList();
        var origenes = pedidos.SelectMany(p => p.PresupuestoIds).Where(o => o != delPresupuesto).Distinct().ToList();
        return new Historia(
            [.. presupuesto is null ? [] : new[] { presupuesto }, .. origenes.Count == 0 ? [] : await Presupuestos(empresaId).Where(p => origenes.Contains(p.Id)).ToListAsync(ct).ConfigureAwait(false)],
            pedidos, albaranes,
            await Facturas(empresaId).Where(f => facturas.Contains(f.Id) || (delPresupuesto != null && (f.PresupuestoId == delPresupuesto || f.Lineas.Any(l => l.PresupuestoId == delPresupuesto)))
                    || f.Lineas.Any(l => l.PedidoId != null && ids.Contains(l.PedidoId.Value)))
                .ToListAsync(ct).ConfigureAwait(false), Suya);
    }

    /// <param name="directas">Las facturas que han entregado mercancía sin albarán.</param>
    private async Task<Historia?> DeAlbaranesAsync(Guid empresaId, List<Guid> ids, List<Guid> directas, CancellationToken ct)
    {
        var albaranes = await Albaranes(empresaId).Where(a => ids.Contains(a.Id)).ToListAsync(ct).ConfigureAwait(false);
        if (albaranes.Count == 0 && directas.Count == 0)
        {
            return null;
        }

        var suyas = albaranes.SelectMany(a => a.FacturaIds).Concat(directas).Distinct().ToList();
        var facturas = await Facturas(empresaId).Where(f => suyas.Contains(f.Id) || f.Lineas.Any(l => l.AlbaranId != null && ids.Contains(l.AlbaranId.Value))).ToListAsync(ct).ConfigureAwait(false);
        var (presupuestos, pedidos) = await OrigenesAsync(empresaId,
            albaranes.SelectMany(a => a.PedidoIds).Concat(facturas.Where(f => directas.Contains(f.Id)).SelectMany(f => f.Lineas).Select(l => l.PedidoId).OfType<Guid>()).Distinct().ToList(),
            albaranes.SelectMany(a => a.PresupuestoIds).Concat(facturas.Where(f => directas.Contains(f.Id)).SelectMany(PresupuestosDe)).Distinct().ToList(), directas, ct).ConfigureAwait(false);
        return new Historia(presupuestos, pedidos, albaranes, facturas, (_, _) => true);
    }

    /// <summary>La de lo que se entrega con ella.</summary>
    private async Task<Historia?> DeCartaAsync(Guid empresaId, Guid id, CancellationToken ct)
    {
        if (await Cartas(empresaId).SingleOrDefaultAsync(c => c.Id == id, ct).ConfigureAwait(false) is not { } carta)
        {
            return null;
        }

        var historia = await DeAlbaranesAsync(empresaId, carta.Envios.Select(e => e.AlbaranId).OfType<Guid>().ToList(), carta.Envios.Select(e => e.FacturaId).OfType<Guid>().ToList(), ct).ConfigureAwait(false);
        return (historia ?? new Historia([], [], [], [], (_, _) => false)) with { Carta = id };
    }

    /// <summary>La de lo que se devuelve con ella.</summary>
    private async Task<Historia?> DeDevolucionAsync(Guid empresaId, Guid id, CancellationToken ct)
    {
        var lineas = await _contexto.DevolucionesVenta.AsNoTracking().Where(d => d.EmpresaId == empresaId && d.Id == id).SelectMany(d => d.Lineas).Select(l => new { l.AlbaranId, l.FacturaId })
            .ToListAsync(ct).ConfigureAwait(false);
        return lineas.Count == 0 ? null
            : await DeAlbaranesAsync(empresaId, lineas.Select(l => l.AlbaranId).OfType<Guid>().Distinct().ToList(), lineas.Where(l => l.AlbaranId is null).Select(l => l.FacturaId).OfType<Guid>().Distinct().ToList(), ct)
                .ConfigureAwait(false);
    }

    /// <summary>La de lo que reclama el cliente.</summary>
    private async Task<Historia?> DeReclamacionAsync(Guid empresaId, Guid id, CancellationToken ct)
    {
        if (await Reclamaciones(empresaId).SingleOrDefaultAsync(r => r.Id == id, ct).ConfigureAwait(false) is not { } reclamacion)
        {
            return null;
        }

        var historia = await DeAlbaranesAsync(empresaId, reclamacion.Lineas.Select(l => l.AlbaranId).OfType<Guid>().Distinct().ToList(),
            reclamacion.Lineas.Where(l => l.AlbaranId is null).Select(l => l.FacturaId).OfType<Guid>().Distinct().ToList(), ct).ConfigureAwait(false);
        return (historia ?? new Historia([], [], [], [], (_, _) => false)) with { Reclamacion = id };
    }

    /// <summary>Un albarán con el que se repone algo no tiene historia propia: es la de lo que se reclamó. Null si no se hizo para eso.</summary>
    private async Task<Historia?> DeReposicionAsync(Guid empresaId, Guid albaranId, CancellationToken ct) =>
        await Reclamaciones(empresaId).Where(r => r.Compensaciones.Any(c => c.DocumentoId == albaranId && c.Documento == DocumentoCompensacion.Reposicion)).Select(r => (Guid?)r.Id).FirstOrDefaultAsync(ct)
            .ConfigureAwait(false) is { } reclamacion ? await DeReclamacionAsync(empresaId, reclamacion, ct).ConfigureAwait(false) : null;

    private async Task<Historia?> DeFacturaAsync(Guid empresaId, Guid id, CancellationToken ct)
    {
        // De una rectificativa interesa la historia de las facturas que rectifica, y de la que se hizo a cambio de tickets, la de ellos.
        var facturas = new List<Factura>();
        for (List<Guid> buscan = [id]; buscan.Count > 0;)
        {
            var estas = buscan;
            var leidas = await Facturas(empresaId).Where(f => estas.Contains(f.Id)).ToListAsync(ct).ConfigureAwait(false);
            facturas.AddRange(leidas);
            buscan = leidas.SelectMany(f => f.Rectificadas.Select(r => r.Id).Concat(f.Canjeados.Select(t => t.Id))).Distinct().Where(r => facturas.TrueForAll(f => f.Id != r)).ToList();
        }

        if (facturas.Count == 0)
        {
            return null;
        }

        var ids = facturas.ConvertAll(f => f.Id);
        var escritos = facturas.SelectMany(f => f.Lineas).Select(l => l.AlbaranId).OfType<Guid>().Distinct().ToList();
        var albaranes = await Albaranes(empresaId).Where(a => escritos.Contains(a.Id) || a.Facturaciones.Any(f => ids.Contains(f.FacturaId))).ToListAsync(ct).ConfigureAwait(false);
        var deLosPedidos = facturas.SelectMany(f => f.Lineas).Where(l => l.AlbaranId is not null).Select(l => (l.AlbaranId, l.PedidoId)).ToHashSet();
        bool Suya(AlbaranVenta a, LineaAlbaranVenta l) => deLosPedidos.Contains((a.Id, l.PedidoId)) || a.Facturaciones.Any(f => f.LineaAlbaranId == l.Id && ids.Contains(f.FacturaId));

        var suyas = albaranes.SelectMany(a => a.Lineas.Where(l => Suya(a, l))).ToList();
        var (presupuestos, pedidos) = await OrigenesAsync(empresaId,
            suyas.Select(l => l.PedidoId).Concat(facturas.SelectMany(f => f.Lineas).Select(l => l.PedidoId)).OfType<Guid>().Distinct().ToList(),
            suyas.Select(l => l.PresupuestoId).OfType<Guid>().Concat(facturas.SelectMany(PresupuestosDe)).Distinct().ToList(), ids, ct).ConfigureAwait(false);
        return new Historia(presupuestos, pedidos, albaranes, facturas, Suya);
    }

    /// <summary>Esos pedidos y los que facturó directamente alguna de esas facturas, con sus presupuestos.</summary>
    private async Task<(List<Presupuesto> Presupuestos, List<PedidoVenta> Pedidos)> OrigenesAsync(Guid empresaId, IReadOnlyList<Guid> pedidoIds, IReadOnlyList<Guid> presupuestoIds, List<Guid> facturaIds, CancellationToken ct)
    {
        var pedidos = pedidoIds.Count == 0 && facturaIds.Count == 0 ? []
            : await Pedidos(empresaId).Where(p => pedidoIds.Contains(p.Id) || p.Facturaciones.Any(f => facturaIds.Contains(f.FacturaId))).ToListAsync(ct).ConfigureAwait(false);
        var ids = pedidos.SelectMany(p => p.PresupuestoIds).Concat(presupuestoIds).Distinct().ToList();
        var presupuestos = ids.Count == 0 && facturaIds.Count == 0 ? []
            : await Presupuestos(empresaId).Where(p => ids.Contains(p.Id) || (p.FacturaId != null && facturaIds.Contains(p.FacturaId.Value))).ToListAsync(ct).ConfigureAwait(false);
        return (presupuestos, pedidos);
    }

    /// <summary>Los presupuestos que ha facturado sin pasar por un pedido ni por un albarán, enteros o por partes.</summary>
    private static IEnumerable<Guid> PresupuestosDe(Factura f) => f.Lineas.Select(l => l.PresupuestoId).Append(f.PresupuestoId).OfType<Guid>().Distinct();

    private static IEnumerable<Guid> FacturasDe(AlbaranVenta a, Func<AlbaranVenta, LineaAlbaranVenta, bool> suya)
    {
        var lineas = a.Lineas.Where(l => suya(a, l)).Select(l => l.Id).ToHashSet();
        return a.Facturaciones.Where(f => lineas.Contains(f.LineaAlbaranId)).Select(f => f.FacturaId);
    }

    /// <summary>Con las rectificativas, las reclamaciones, las devoluciones y las cartas de porte, y de dónde sale cada documento.</summary>
    private async Task<IReadOnlyList<DocumentoDeTraza>> ContarAsync(Guid empresaId, Historia h, CancellationToken ct)
    {
        var facturas = h.Facturas.ToDictionary(f => f.Id);
        for (var nuevas = facturas.Keys.ToList(); nuevas.Count > 0;)
        {
            var suyas = (await CorreccionesDe.IdsAsync(_contexto, empresaId, nuevas, ct).ConfigureAwait(false)).Concat(nuevas.Select(id => facturas[id].CanjeadaEnId).OfType<Guid>()).ToList();
            nuevas = suyas.Count == 0 ? [] : (await Facturas(empresaId).Where(f => suyas.Contains(f.Id)).ToListAsync(ct).ConfigureAwait(false))
                .Where(f => facturas.TryAdd(f.Id, f)).Select(f => f.Id).ToList();
        }

        var suyasDeAlbaran = h.Albaranes.SelectMany(a => a.Lineas.Where(l => h.Suya(a, l))).Select(l => (Guid?)l.Id).ToList();
        var directas = facturas.Keys.Select(f => (Guid?)f).ToList();
        var reclamaciones = await Reclamaciones(empresaId).Where(r => r.Id == h.Reclamacion
                || r.Lineas.Any(l => (l.LineaAlbaranId != null && suyasDeAlbaran.Contains(l.LineaAlbaranId)) || (l.LineaFacturaId != null && directas.Contains(l.FacturaId))))
            .ToListAsync(ct).ConfigureAwait(false);

        // Lo que se le ha repuesto va en albaranes que solo se conocen por la reclamación.
        var repuestos = reclamaciones.SelectMany(r => r.Compensaciones).Where(c => c.Documento is DocumentoCompensacion.Reposicion).Select(c => c.DocumentoId).Except(h.Albaranes.Select(a => a.Id)).ToList();
        var albaranes = repuestos.Count == 0 ? h.Albaranes : [.. h.Albaranes, .. await Albaranes(empresaId).Where(a => repuestos.Contains(a.Id)).ToListAsync(ct).ConfigureAwait(false)];
        var entregas = albaranes.ConvertAll(a => (Guid?)a.Id);
        var cartas = await Cartas(empresaId).Where(c => c.Id == h.Carta || c.Envios.Any(e => (e.AlbaranId != null && entregas.Contains(e.AlbaranId)) || (e.FacturaId != null && directas.Contains(e.FacturaId))))
            .ToListAsync(ct).ConfigureAwait(false);

        var devoluciones = await _contexto.DevolucionesVenta.AsNoTracking().AsSplitQuery().Where(d => d.EmpresaId == empresaId
                && d.Lineas.Any(l => (l.LineaAlbaranId != null && suyasDeAlbaran.Contains(l.LineaAlbaranId)) || (l.LineaFacturaId != null && directas.Contains(l.FacturaId))))
            .ToListAsync(ct).ConfigureAwait(false);

        var enlaces = new HashSet<(Guid De, Guid A)>();
        foreach (var d in devoluciones)
        {
            foreach (var l in d.Lineas)
            {
                Enlazar(l.AlbaranId ?? l.FacturaId, d.Id);
            }

            foreach (var abono in d.Abonos)
            {
                Enlazar(d.Id, abono.FacturaId);
            }
        }

        foreach (var r in reclamaciones)
        {
            foreach (var l in r.Lineas)
            {
                Enlazar(l.AlbaranId ?? l.FacturaId, r.Id);
            }

            // El abono en un albarán no se enlaza: es el mismo del que viene la reclamación.
            foreach (var c in r.Compensaciones.Where(c => c.Documento is not DocumentoCompensacion.AbonoEnAlbaran))
            {
                Enlazar(r.Id, c.DocumentoId);
            }
        }

        foreach (var a in h.Albaranes)
        {
            foreach (var l in a.Lineas.Where(l => h.Suya(a, l)))
            {
                Enlazar(l.PedidoId, a.Id);
                Enlazar(l.PresupuestoId, a.Id);
            }

            foreach (var factura in FacturasDe(a, h.Suya))
            {
                Enlazar(a.Id, factura);
            }
        }

        foreach (var (f, l) in facturas.Values.SelectMany(f => f.Lineas.Select(l => (f, l))))
        {
            Enlazar(l.AlbaranId ?? l.PedidoId ?? l.PresupuestoId, f.Id);
        }

        // Un pedido se une a su factura directamente solo si no se entregó con ninguno de los albaranes que ella lleva.
        foreach (var (p, factura) in h.Pedidos.SelectMany(p => p.FacturaIds.Select(f => (p, f))))
        {
            if (!h.Albaranes.Exists(a => enlaces.Contains((p.Id, a.Id)) && enlaces.Contains((a.Id, factura))))
            {
                Enlazar(p.Id, factura);
            }
        }

        foreach (var (p, presupuesto) in h.Pedidos.SelectMany(p => p.PresupuestoIds.Select(o => (p, o))))
        {
            Enlazar(presupuesto, p.Id);
        }

        h.Presupuestos.ForEach(p => Enlazar(p.Id, p.FacturaId));
        foreach (var f in facturas.Values)
        {
            foreach (var id in f.Rectificadas.Select(r => r.Id).Concat(f.Canjeados.Select(t => t.Id)))
            {
                Enlazar(id, f.Id);
            }

            Enlazar(f.PresupuestoId, f.Id);
        }

        foreach (var (c, e) in cartas.SelectMany(c => c.Envios.Select(e => (c, e))))
        {
            Enlazar(e.AlbaranId ?? e.FacturaId, c.Id);
        }

        var hoy = _reloj.Hoy;
        var documentos = h.Presupuestos.Select(p => new DocumentoDeTraza(DocumentoVenta.Presupuesto, p.Id, p.NumeroCompleto, p.Fecha, p.Situacion(hoy), p.BaseImponible, p.Cabecera?.Referencia, []) { Divisa = p.Divisa })
            .Concat(h.Pedidos.Select(p => new DocumentoDeTraza(DocumentoVenta.Pedido, p.Id, p.NumeroCompleto, p.Fecha, p.Situacion, p.Total, p.Referencia, []) { Divisa = p.Divisa }))
            .Concat(albaranes.Select(a => new DocumentoDeTraza(DocumentoVenta.Albaran, a.Id, a.NumeroCompleto, a.Fecha, a.Estado.ToString(), a.Base, a.Referencia, []) { Divisa = a.Divisa }))
            .Concat(cartas.Select(c => new DocumentoDeTraza(DocumentoVenta.CartaPorte, c.Id, c.NumeroCompleto, c.FechaExpedicion, c.Estado.ToString(), null, null, [])))
            .Concat(reclamaciones.Select(r => new DocumentoDeTraza(DocumentoVenta.Reclamacion, r.Id, r.NumeroCompleto, r.Fecha, r.Estado.ToString(), null, r.Referencia, [])))
            .Concat(devoluciones.Select(d => new DocumentoDeTraza(DocumentoVenta.Devolucion, d.Id, d.NumeroCompleto, d.Fecha, d.Estado.ToString(), -d.Base, d.Referencia, []) { Divisa = d.Divisa }))
            .Concat(facturas.Values.Select(f => new DocumentoDeTraza(f.TipoFactura == TipoFactura.Rectificativa ? DocumentoVenta.Rectificativa : DocumentoVenta.Factura, f.Id, f.NumeroCompleto, f.FechaEmision,
                f.Estado.ToString(), f.BaseDivisa ?? f.BaseImponible, f.Referencia, []) { Divisa = f.Divisa }))
            .OrderBy(d => d.Tipo).ThenBy(d => d.Fecha).ThenBy(d => d.Numero, StringComparer.Ordinal).ToList();
        var origenes = enlaces.ToLookup(e => e.A, e => e.De);
        return documentos.ConvertAll(d => d with { Origenes = documentos.Select(o => o.Id).Where(origenes[d.Id].ToHashSet().Contains).ToList() });

        void Enlazar(Guid? de, Guid? a)
        {
            if (de is { } origen && a is { } destino)
            {
                enlaces.Add((origen, destino));
            }
        }
    }
}
