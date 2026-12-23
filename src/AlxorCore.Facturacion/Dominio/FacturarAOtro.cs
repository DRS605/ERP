namespace AlxorCore.Facturacion.Dominio;

/// <summary>Un presupuesto, un pedido o un albarán: lo recibe un cliente y se le factura a él o a otro, su central por ejemplo.</summary>
public interface IDocumentoConPagador
{
    Guid ClienteId { get; }

    string ClienteNombre { get; }

    /// <summary>El otro cliente al que se factura. Null = al que lo recibe.</summary>
    Guid? FacturarAId { get; }

    string? FacturarANombre { get; }

    /// <summary>A quién se factura: al otro cliente o, si no lo hay, al que lo recibe.</summary>
    Guid PagadorId { get; }

    string PagadorNombre { get; }
}

internal static class OtroPagador
{
    public const int LongitudMaximaNombre = 200;

    /// <summary>Lo que se guarda en el documento: nada si se factura al que lo recibe.</summary>
    public static (Guid? Id, string? Nombre) De(Guid clienteId, Guid? pagadorId, string? nombre) =>
        pagadorId is not { } otro || otro == Guid.Empty || otro == clienteId ? (null, null)
        : ((Guid?)otro, nombre is { Length: > LongitudMaximaNombre } largo ? largo[..LongitudMaximaNombre] : nombre);
}
