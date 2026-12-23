using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using Microsoft.EntityFrameworkCore;

namespace AlxorCore.Facturacion.Infraestructura;

/// <summary>
/// Reconstruye la historia de una venta con lo que cada documento guarda de los otros. Las facturas anuladas sueltan sus albaranes y sus pedidos para que se
/// puedan volver a facturar; de ellas queda lo que dicen sus propias líneas, y así también salen.
/// </summary>
internal sealed class ConsultaTrazaVentas : IConsultaTrazaVentas
{
    private readonly FacturacionDbContext _contexto;

    public ConsultaTrazaVentas(FacturacionDbContext contexto) => _contexto = contexto;

    public async Task<IReadOnlyList<DocumentoDeTraza>> DeAsync(Guid empresaId, DocumentoVenta tipo, Guid id, CancellationToken ct = default)
    {
        var historia = tipo switch
        {
            DocumentoVenta.Presupuesto => await DePresupuestoAsync(empresaId, id, ct).ConfigureAwait(false),
            DocumentoVenta.Pedido => await DePedidosAsync(empresaId, [id], null, ct).ConfigureAwait(false),
            DocumentoVenta.Albaran => await DeAlbaranesAsync(empresaId, [id], [], ct).ConfigureAwait(false),
            DocumentoVenta.Factura or DocumentoVenta.Rectificativa => await DeFacturaAsync(empresaId, id, ct).ConfigureAwait(false),
            DocumentoVenta.CartaPorte => await DeCartaAsync(empresaId, id, ct).ConfigureAwait(false),
            _ => null,
        };
        return historia is null ? [] : await ContarAsync(empresaId, historia, ct).ConfigureAwait(false);
    }

    /// <summary>Lo que se ha encontrado de una venta.</summary>
    /// <param name="Suya">De un albarán que lleva cosas de varios pedidos, qué líneas son de esta historia.</param>
    /// <param name="Carta">La carta de porte desde la que se mira: sale aunque no sea de ningún albarán.</param>
    private sealed record Historia(List<Presupuesto> Presupuestos, List<PedidoVenta> Pedidos, List<AlbaranVenta> Albaranes, List<Factura> Facturas, Func<AlbaranVenta, LineaAlbaranVenta, bool> Suya, Guid? Carta = null);

    private IQueryable<Presupuesto> Presupuestos(Guid empresaId) => _contexto.Presupuestos.AsNoTracking().Where(p => p.EmpresaId == empresaId);

    private IQueryable<PedidoVenta> Pedidos(Guid empresaId) => _contexto.PedidosVenta.AsNoTracking().AsSplitQuery().Where(p => p.EmpresaId == empresaId);

    private IQueryable<AlbaranVenta> Albaranes(Guid empresaId) => _contexto.AlbaranesVenta.AsNoTracking().AsSplitQuery().Where(a => a.EmpresaId == empresaId);

    private IQueryable<CartaPorte> Cartas(Guid empresaId) => _contexto.CartasPorte.AsNoTracking().AsSplitQuery().Where(c => c.EmpresaId == empresaId);

    private IQueryable<Factura> Facturas(Guid empresaId) => _contexto.Facturas.AsNoTracking().AsSplitQuery().Where(f => f.EmpresaId == empresaId);

    private async Task<Historia?> DePresupuestoAsync(Guid empresaId, Guid id, CancellationToken ct)
    {
        if (await Presupuestos(empresaId).SingleOrDefaultAsync(p => p.Id == id, ct).ConfigureAwait(false) is not { } presupuesto)
        {
            return null;
        }

        var pedidos = await Pedidos(empresaId).Where(p => p.PresupuestoOrigenId == id).Select(p => p.Id).ToListAsync(ct).ConfigureAwait(false);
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
        var origenes = pedidos.Select(p => p.PresupuestoOrigenId).OfType<Guid>().Where(o => o != delPresupuesto).Distinct().ToList();
        return new Historia(
            [.. presupuesto is null ? [] : new[] { presupuesto }, .. origenes.Count == 0 ? [] : await Presupuestos(empresaId).Where(p => origenes.Contains(p.Id)).ToListAsync(ct).ConfigureAwait(false)],
            pedidos, albaranes,
            await Facturas(empresaId).Where(f => facturas.Contains(f.Id) || f.Lineas.Any(l => l.PedidoId != null && ids.Contains(l.PedidoId.Value))).ToListAsync(ct).ConfigureAwait(false), Suya);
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
            albaranes.SelectMany(a => a.PresupuestoIds).Distinct().ToList(), directas, ct).ConfigureAwait(false);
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

    private async Task<Historia?> DeFacturaAsync(Guid empresaId, Guid id, CancellationToken ct)
    {
        // De una rectificativa interesa la historia de la factura que rectifica.
        var facturas = new List<Factura>();
        for (Guid? busca = id; busca is { } esta && facturas.TrueForAll(f => f.Id != esta);)
        {
            if (await Facturas(empresaId).SingleOrDefaultAsync(f => f.Id == esta, ct).ConfigureAwait(false) is not { } factura)
            {
                break;
            }

            facturas.Add(factura);
            busca = factura.RectificaFacturaId;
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
            suyas.Select(l => l.PresupuestoId).OfType<Guid>().Distinct().ToList(), ids, ct).ConfigureAwait(false);
        return new Historia(presupuestos, pedidos, albaranes, facturas, Suya);
    }

    /// <summary>Esos pedidos y los que facturó directamente alguna de esas facturas, con sus presupuestos.</summary>
    private async Task<(List<Presupuesto> Presupuestos, List<PedidoVenta> Pedidos)> OrigenesAsync(Guid empresaId, IReadOnlyList<Guid> pedidoIds, IReadOnlyList<Guid> presupuestoIds, List<Guid> facturaIds, CancellationToken ct)
    {
        var pedidos = pedidoIds.Count == 0 && facturaIds.Count == 0 ? []
            : await Pedidos(empresaId).Where(p => pedidoIds.Contains(p.Id) || p.Facturaciones.Any(f => facturaIds.Contains(f.FacturaId))).ToListAsync(ct).ConfigureAwait(false);
        var ids = pedidos.Select(p => p.PresupuestoOrigenId).OfType<Guid>().Concat(presupuestoIds).Distinct().ToList();
        var presupuestos = ids.Count == 0 && facturaIds.Count == 0 ? []
            : await Presupuestos(empresaId).Where(p => ids.Contains(p.Id) || (p.FacturaId != null && facturaIds.Contains(p.FacturaId.Value))).ToListAsync(ct).ConfigureAwait(false);
        return (presupuestos, pedidos);
    }

    private static IEnumerable<Guid> FacturasDe(AlbaranVenta a, Func<AlbaranVenta, LineaAlbaranVenta, bool> suya)
    {
        var lineas = a.Lineas.Where(l => suya(a, l)).Select(l => l.Id).ToHashSet();
        return a.Facturaciones.Where(f => lineas.Contains(f.LineaAlbaranId)).Select(f => f.FacturaId);
    }

    /// <summary>En qué está: aceptado no dice si acabó en un pedido, en una factura o entregado directamente, y cuánto.</summary>
    private static string EstadoDe(Presupuesto p) =>
        p.ConEntregas ? p.Lineas.All(l => l.CantidadServida >= l.Cantidad) ? "Entregado" : "EntregadoParcial"
        : p.Estado is not EstadoPresupuesto.Aceptado ? p.Estado.ToString() : p.PedidoVentaId is null ? "Facturado" : "EnPedido";

    /// <summary>En qué está: «Servido» también es el estado del que va a medias.</summary>
    private static string EstadoDe(PedidoVenta p) =>
        p.Estado is not EstadoPedidoVenta.Servido || p.ServidoCompleto ? p.Estado.ToString() : p.Lineas.Any(l => l.CantidadServida > 0m) ? "ServidoParcial" : "FacturadoParcial";

    /// <summary>Con las rectificativas y las cartas de porte, y de dónde sale cada documento.</summary>
    private async Task<IReadOnlyList<DocumentoDeTraza>> ContarAsync(Guid empresaId, Historia h, CancellationToken ct)
    {
        var facturas = h.Facturas.ToDictionary(f => f.Id);
        for (var nuevas = facturas.Keys.ToList(); nuevas.Count > 0;)
        {
            var de = nuevas;
            nuevas = (await Facturas(empresaId).Where(f => f.RectificaFacturaId != null && de.Contains(f.RectificaFacturaId.Value)).ToListAsync(ct).ConfigureAwait(false))
                .Where(f => facturas.TryAdd(f.Id, f)).Select(f => f.Id).ToList();
        }

        var entregas = h.Albaranes.Select(a => (Guid?)a.Id).ToList();
        var directas = facturas.Keys.Select(f => (Guid?)f).ToList();
        var cartas = await Cartas(empresaId).Where(c => c.Id == h.Carta || c.Envios.Any(e => (e.AlbaranId != null && entregas.Contains(e.AlbaranId)) || (e.FacturaId != null && directas.Contains(e.FacturaId))))
            .ToListAsync(ct).ConfigureAwait(false);

        var enlaces = new HashSet<(Guid De, Guid A)>();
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
            Enlazar(l.AlbaranId ?? l.PedidoId, f.Id);
        }

        // Un pedido se une a su factura directamente solo si no se entregó con ninguno de los albaranes que ella lleva.
        foreach (var (p, factura) in h.Pedidos.SelectMany(p => p.FacturaIds.Select(f => (p, f))))
        {
            if (!h.Albaranes.Exists(a => enlaces.Contains((p.Id, a.Id)) && enlaces.Contains((a.Id, factura))))
            {
                Enlazar(p.Id, factura);
            }
        }

        h.Pedidos.ForEach(p => Enlazar(p.PresupuestoOrigenId, p.Id));
        h.Presupuestos.ForEach(p => Enlazar(p.Id, p.FacturaId));
        foreach (var f in facturas.Values)
        {
            Enlazar(f.RectificaFacturaId, f.Id);
        }

        foreach (var (c, e) in cartas.SelectMany(c => c.Envios.Select(e => (c, e))))
        {
            Enlazar(e.AlbaranId ?? e.FacturaId, c.Id);
        }

        var documentos = h.Presupuestos.Select(p => new DocumentoDeTraza(DocumentoVenta.Presupuesto, p.Id, p.NumeroCompleto, p.Fecha, EstadoDe(p), p.BaseImponible, null, []))
            .Concat(h.Pedidos.Select(p => new DocumentoDeTraza(DocumentoVenta.Pedido, p.Id, p.NumeroCompleto, p.Fecha, EstadoDe(p), p.Total, p.Referencia, [])))
            .Concat(h.Albaranes.Select(a => new DocumentoDeTraza(DocumentoVenta.Albaran, a.Id, a.NumeroCompleto, a.Fecha, a.Estado.ToString(), a.Base, a.Referencia, [])))
            .Concat(cartas.Select(c => new DocumentoDeTraza(DocumentoVenta.CartaPorte, c.Id, c.NumeroCompleto, c.FechaExpedicion, c.Estado.ToString(), null, null, [])))
            .Concat(facturas.Values.Select(f => new DocumentoDeTraza(f.RectificaFacturaId is null ? DocumentoVenta.Factura : DocumentoVenta.Rectificativa, f.Id, f.NumeroCompleto, f.FechaEmision,
                f.Estado.ToString(), f.BaseImponible, f.Referencia, [])))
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
