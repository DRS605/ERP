using System.Globalization;

namespace AlxorCore.Organizacion.Dominio;

/// <summary>Un tipo de documento que se numera: con qué serie nace la empresa y cómo se lee su número.</summary>
/// <param name="Prefijo">El de la serie con la que nace la empresa.</param>
/// <param name="NombreSerie">«Facturas».</param>
/// <param name="Cifras">Las que tiene el número, con ceros delante.</param>
public sealed record DocumentoDeSerie(TipoDocumento Tipo, string Prefijo, string NombreSerie, int Cifras)
{
    /// <summary>Si se pueden numerar sin nada delante: los que no son factura.</summary>
    public bool PuedeIrSinPrefijo { get; init; }

    /// <summary>Si es de lo que se compra: su serie puede ser la de un proveedor. En los demás, la de un cliente.</summary>
    public bool DeCompra { get; init; }

    /// <summary>Si va a nombre de un cliente o de un proveedor. La carta de porte, no.</summary>
    public bool TieneTercero { get; init; } = true;

    /// <summary>Los nombra en una frase: «facturas».</summary>
    public string EnPlural => char.ToLowerInvariant(NombreSerie[0]) + NombreSerie[1..];

    /// <summary>Quién lleva la cuenta de sus números. Facturas, tickets y rectificativas se guardan juntos, así que un prefijo solo puede ser de unos.</summary>
    public TipoDocumento Contador => Tipo is TipoDocumento.Ticket or TipoDocumento.Rectificativa ? TipoDocumento.Factura : Tipo;

    public string Numero(string prefijo, int ejercicio, long numero) =>
        prefijo is { Length: > 0 } || Tipo == TipoDocumento.CartaPorte
            ? $"{prefijo}{ejercicio}/{numero.ToString($"D{Cifras}", CultureInfo.InvariantCulture)}"
            : numero.ToString(CultureInfo.InvariantCulture);
}

/// <summary>Los documentos que se numeran con una serie.</summary>
public static class DocumentosDeSerie
{
    public static IReadOnlyList<DocumentoDeSerie> Todos { get; } =
    [
        new(TipoDocumento.Factura, "FA", "Facturas", 6),
        new(TipoDocumento.Rectificativa, "R", "Facturas rectificativas", 6),
        new(TipoDocumento.Ticket, "T", "Tickets", 6),
        new(TipoDocumento.Presupuesto, "P", "Presupuestos", 6),
        new(TipoDocumento.PedidoVenta, "PV", "Pedidos de venta", 5) { PuedeIrSinPrefijo = true },
        new(TipoDocumento.AlbaranVenta, "AV", "Albaranes de venta", 5) { PuedeIrSinPrefijo = true },
        new(TipoDocumento.DevolucionVenta, "DV", "Devoluciones de clientes", 5),
        new(TipoDocumento.ReclamacionVenta, "RC", "Reclamaciones de clientes", 5),
        new(TipoDocumento.CartaPorte, "CP", "Cartas de porte", 5) { PuedeIrSinPrefijo = true, TieneTercero = false },
        new(TipoDocumento.SolicitudCompra, "SC", "Solicitudes de compra", 5) { DeCompra = true, TieneTercero = false },
        new(TipoDocumento.PeticionOferta, "PO", "Peticiones de oferta", 5) { DeCompra = true, TieneTercero = false },
        new(TipoDocumento.PedidoCompra, "PC", "Pedidos de compra", 5) { PuedeIrSinPrefijo = true, DeCompra = true },
        new(TipoDocumento.AlbaranCompra, "AC", "Albaranes de compra", 5) { PuedeIrSinPrefijo = true, DeCompra = true },
        new(TipoDocumento.DevolucionCompra, "DP", "Devoluciones a proveedor", 5) { DeCompra = true },
        new(TipoDocumento.FacturaCompra, "FC", "Facturas de compra", 5) { DeCompra = true },
        new(TipoDocumento.ReciboCompensacion, "RC", "Recibos de compensación", 6) { DeCompra = true },
        new(TipoDocumento.Autofactura, "AF", "Autofacturas", 6) { DeCompra = true },
        new(TipoDocumento.AutofacturaRectificativa, "AFR", "Autofacturas rectificativas", 6) { DeCompra = true },
        new(TipoDocumento.Cobro, "CB", "Cobros", 6),
        new(TipoDocumento.Pago, "PG", "Pagos", 6) { DeCompra = true },
        new(TipoDocumento.MovimientoTesoreria, "MT", "Movimientos de tesorería", 5) { TieneTercero = false },
    ];

    public static DocumentoDeSerie De(TipoDocumento tipo) => Todos.Single(d => d.Tipo == tipo);

    /// <summary>El prefijo de las que tiene la empresa desde el primer día.</summary>
    public static string PrefijoDe(TipoDocumento tipo) => De(tipo).Prefijo;

    /// <summary>La serie que se lee en un número: «FA» en «FA2026/000012». Vacío si se numeró sin nada delante.</summary>
    public static string PrefijoDeNumero(string? numeroCompleto)
    {
        const int cifrasDelAnio = 4;
        var barra = (numeroCompleto ?? string.Empty).LastIndexOf('/');
        return barra > cifrasDelAnio ? numeroCompleto![..(barra - cifrasDelAnio)] : string.Empty;
    }
}
