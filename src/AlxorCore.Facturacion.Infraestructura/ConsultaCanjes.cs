using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using Microsoft.EntityFrameworkCore;

namespace AlxorCore.Facturacion.Infraestructura;

/// <summary>Por qué factura completa se ha cambiado cada ticket.</summary>
internal static class CanjesDeTickets
{
    /// <summary>
    /// Por ticket y por rectificativa, la factura en la que está. También los que sustituyó una rectificativa que está en una: son la misma venta.
    /// </summary>
    /// <param name="facturas">Las que se hicieron a cambio de tickets y valen.</param>
    /// <param name="sustituyen">Cada rectificativa que ocupa el lugar de otra factura, y de cuál.</param>
    public static Dictionary<Guid, FacturaDeCanje> PorTicket(IEnumerable<(IReadOnlyList<TicketCanjeado> Tickets, FacturaDeCanje Factura)> facturas, IEnumerable<(Guid Id, Guid SustituyeA)> sustituyen)
    {
        var suya = new Dictionary<Guid, FacturaDeCanje>();
        foreach (var (tickets, factura) in facturas)
        {
            foreach (var ticket in tickets)
            {
                suya[ticket.Id] = factura;
            }
        }

        if (suya.Count == 0)
        {
            return suya;
        }

        var anterior = sustituyen.ToDictionary(s => s.Id, s => s.SustituyeA);
        foreach (var (id, factura) in suya.ToList())
        {
            for (var de = id; anterior.TryGetValue(de, out var a) && suya.TryAdd(a, factura); de = a)
            {
            }
        }

        return suya;
    }

    public static async Task<Dictionary<Guid, FacturaDeCanje>> PorTicketAsync(FacturacionDbContext contexto, Guid empresaId, CancellationToken ct)
    {
        var facturas = await contexto.Facturas.AsNoTracking().Where(f => f.EmpresaId == empresaId && f.EsCanje && f.Estado != EstadoFactura.Anulada)
            .Select(f => new { f.Id, f.NumeroCompleto, f.ClienteId, f.ClienteNombre, f.ClienteNif, f.Pais, f.Canjeados }).ToListAsync(ct).ConfigureAwait(false);
        if (facturas.Count == 0)
        {
            return [];
        }

        var sustituyen = await contexto.Facturas.AsNoTracking()
            .Where(f => f.EmpresaId == empresaId && f.TipoRectificativa == TipoRectificativa.R5 && f.MetodoRectificacion == MetodoRectificacion.Sustitucion && f.RectificaFacturaId != null)
            .Select(f => new { f.Id, De = f.RectificaFacturaId!.Value }).ToListAsync(ct).ConfigureAwait(false);
        return PorTicket(facturas.Select(f => (f.Canjeados, new FacturaDeCanje(f.Id, f.NumeroCompleto, f.ClienteId, f.ClienteNombre, f.ClienteNif, f.Pais))), sustituyen.Select(s => (s.Id, s.De)));
    }
}

internal sealed class ConsultaTicketsCanjeables : IConsultaTicketsCanjeables
{
    private readonly FacturacionDbContext _contexto;

    public ConsultaTicketsCanjeables(FacturacionDbContext contexto) => _contexto = contexto;

    public async Task<ListaTicketsCanjeables> ListarAsync(Guid empresaId, FiltroTicketsCanjeables filtro, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);

        // Lo que se ha corregido de un ticket después de hacer su factura, y que aún no está en otra. Es de quien tiene la factura, aunque el ticket no dijera de quién era.
        var porCompletar = await _contexto.Database.SqlQuery<Guid>($"""
            SELECT f.id AS "Value" FROM facturacion.factura f
            WHERE f.empresa_id = {empresaId} AND f.tipo_rectificativa = 'R5' AND f.metodo_rectificacion = 'Diferencias' AND f.estado = 'Emitida' AND f.canjeada_en_id IS NULL
                AND EXISTS (SELECT 1 FROM jsonb_array_elements(f.rectificadas) r JOIN facturacion.factura t ON t.id = (r->>'id')::uuid JOIN facturacion.factura c ON c.id = t.canjeada_en_id
                    WHERE {filtro.ClienteId}::uuid IS NULL OR c.cliente_id = {filtro.ClienteId}::uuid)
            """).ToListAsync(ct).ConfigureAwait(false);

        var todas = _contexto.Facturas.AsNoTracking();
        var patron = string.IsNullOrWhiteSpace(filtro.Texto) ? null : $"%{RepositorioPedidosVenta.Literal(filtro.Texto.Trim())}%";
        var filas = await todas
            .Where(f => f.EmpresaId == empresaId && f.Estado == EstadoFactura.Emitida && f.CanjeadaEnId == null
                && (f.TipoFactura == TipoFactura.Simplificada || (f.TipoRectificativa == TipoRectificativa.R5 && f.MetodoRectificacion == MetodoRectificacion.Sustitucion) || porCompletar.Contains(f.Id))
                && (filtro.Desde == null || f.FechaEmision >= filtro.Desde) && (filtro.Hasta == null || f.FechaEmision <= filtro.Hasta)
                && (filtro.ClienteId == null || f.ClienteId == filtro.ClienteId || porCompletar.Contains(f.Id))
                && (patron == null || EF.Functions.ILike(f.NumeroCompleto, patron, "\\") || (f.ClienteId != null && EF.Functions.ILike(f.ClienteNombre, patron, "\\"))
                    || (f.RectificaFacturaId != null && todas.Any(o => o.Id == f.RectificaFacturaId && EF.Functions.ILike(o.NumeroCompleto, patron, "\\")))))
            .OrderByDescending(f => f.FechaEmision).ThenByDescending(f => f.CreadoEn)
            .Take(FiltroTicketsCanjeables.Maximo + 1)
            .Select(f => new { f.Id, f.NumeroCompleto, f.FechaEmision, f.Mostrador, f.ClienteId, f.ClienteNombre, f.Total, f.MetodoRectificacion, f.Rectificadas })
            .ToListAsync(ct).ConfigureAwait(false);

        // Los que ya se han devuelto enteros no suman nada: no hay nada que facturar.
        var correcciones = await CorreccionesDe.IdsAsync(_contexto, empresaId, filas.ConvertAll(f => f.Id), ct).ConfigureAwait(false);
        var cambian = (correcciones.Count == 0 ? [] : await todas.Where(f => correcciones.Contains(f.Id) && f.MetodoRectificacion == MetodoRectificacion.Diferencias).Select(f => f.Rectificadas).ToListAsync(ct).ConfigureAwait(false))
            .SelectMany(r => r).GroupBy(r => r.Id).ToDictionary(g => g.Key, g => g.Sum(r => r.Cambia?.Total ?? 0m));
        return new ListaTicketsCanjeables(
            filas.Take(FiltroTicketsCanjeables.Maximo)
                .Select(f => new TicketCanjeable(f.Id, f.NumeroCompleto, f.FechaEmision, f.Mostrador?.Hora, f.ClienteId, f.ClienteId is null ? null : f.ClienteNombre, f.Total, cambian.GetValueOrDefault(f.Id),
                    f.MetodoRectificacion == MetodoRectificacion.Diferencias ? f.Rectificadas.Select(r => r.Numero).ToList() : []))
                .Where(t => t.Corrige.Count > 0 || t.Total + t.Corregido > 0m).ToList(),
            filas.Count > FiltroTicketsCanjeables.Maximo);
    }
}
