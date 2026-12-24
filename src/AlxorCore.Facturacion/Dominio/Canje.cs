using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Facturacion.Dominio;

/// <summary>Un ticket que se cambia por una factura completa, o una rectificativa que lo corrige.</summary>
/// <param name="FechaDevengo">Decide en qué declaración fue: la factura no lo vuelve a declarar.</param>
/// <param name="Total">Lo que suma, con impuestos.</param>
/// <param name="EsRectificativa">Corrige a un ticket.</param>
public sealed record TicketCanjeado(Guid Id, string Numero, DateOnly Fecha, DateOnly FechaDevengo, decimal Total, bool EsRectificativa = false)
{
    public static TicketCanjeado De(Factura ticket)
    {
        ArgumentNullException.ThrowIfNull(ticket);
        return new TicketCanjeado(ticket.Id, ticket.NumeroCompleto, ticket.FechaEmision, ticket.FechaDevengo, ticket.Total, ticket.TipoFactura == TipoFactura.Rectificativa);
    }
}

/// <summary>
/// Cuándo se puede cambiar un ticket por una factura completa (Reglamento de facturación, arts. 7 y 15.6). La factura no es una rectificativa ni una venta nueva: dice lo
/// mismo que los tickets, a nombre de quien la pide, y sus ventas y su IVA siguen contando en ellos.
/// </summary>
public static class ReglasCanje
{
    /// <summary>Más tickets en una sola factura es que se ha elegido mal.</summary>
    public const int TicketsMaximos = 200;

    /// <summary>Lo que se dice a quien quiere cobrar la factura en vez de sus tickets.</summary>
    public static Error SeCobraEnSusTickets(string numero) => Error.Conflicto("factura.de_canje", $"La {numero} se hizo a cambio de tickets: lo que falte por cobrar se cobra en ellos.");

    /// <summary>Null si ese ticket se puede cambiar por una factura.</summary>
    public static Error? SePuedeCanjear(Factura ticket)
    {
        ArgumentNullException.ThrowIfNull(ticket);
        return ticket switch
        {
            _ when !ReglasRectificacion.EsDeTicket(ticket) => Error.Validacion("canje.no_es_ticket", $"La {ticket.NumeroCompleto} no es un ticket: ya es una factura completa."),
            { Estado: EstadoFactura.Anulada } => Error.Conflicto("canje.anulado", $"El ticket {ticket.NumeroCompleto} está anulado."),
            { Estado: EstadoFactura.Rectificada } => Error.Conflicto("canje.rectificado", $"El ticket {ticket.NumeroCompleto} ya no vale: haz la factura con la rectificativa que lo sustituye."),
            { CanjeadaEnNumero: { } otra } => Error.Conflicto("canje.ya_canjeado", $"{(ticket.TipoFactura == TipoFactura.Rectificativa ? "La" : "El ticket")} {ticket.NumeroCompleto} ya está en la factura {otra}."),
            _ => null,
        };
    }

    /// <summary>Null si caben todos en una sola factura.</summary>
    public static Error? SePuedenCanjear(IReadOnlyList<Factura> tickets)
    {
        ArgumentNullException.ThrowIfNull(tickets);
        if (tickets.Count == 0)
        {
            return Error.Validacion("canje.sin_tickets", "Di qué ticket se cambia por una factura.");
        }

        if (tickets.Count > TicketsMaximos)
        {
            return Error.Validacion("canje.demasiados", $"En una factura no caben más de {TicketsMaximos} tickets.");
        }

        if (tickets.Select(SePuedeCanjear).FirstOrDefault(e => e is not null) is { } noSePuede)
        {
            return noSePuede;
        }

        // La de lo que se ha corregido después de hacer la factura sale en negativo; la de unos tickets, no.
        return tickets.Any(t => t.MetodoRectificacion != MetodoRectificacion.Diferencias) && tickets.Sum(t => t.Total) <= 0m
            ? Error.Conflicto("canje.sin_importe", tickets.Any(t => t.TipoFactura == TipoFactura.Rectificativa) ? "Lo que se vendió ya se ha devuelto entero: no queda nada que facturar." : "El ticket no suma nada: no hay nada que facturar.")
            : null;
    }
}
