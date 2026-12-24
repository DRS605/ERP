using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>Los documentos por los que pasa una venta, en su orden.</summary>
public enum DocumentoVenta
{
    Presupuesto = 0,
    Pedido = 1,
    Albaran = 2,
    CartaPorte = 3,
    Factura = 4,
    Reclamacion = 5,
    Devolucion = 6,
    Rectificativa = 7,
}

/// <summary>Un documento de la historia de una venta.</summary>
/// <param name="Estado">El suyo; si va a medias, lo dice (<c>ServidoParcial</c>, <c>EntregadoParcial</c>…).</param>
/// <param name="Base">Lo que suma en su moneda, sin IVA. Null en la carta de porte, que no lleva importes, y en la reclamación, que no cambia lo que se vendió.</param>
/// <param name="Referencia">Con lo que lo identifica el cliente.</param>
/// <param name="Origenes">De qué documentos de esta misma historia sale.</param>
public sealed record DocumentoDeTraza(DocumentoVenta Tipo, Guid Id, string Numero, DateOnly Fecha, string Estado, decimal? Base, string? Referencia, IReadOnlyList<Guid> Origenes)
{
    /// <summary>En qué moneda está.</summary>
    public string Divisa { get; init; } = DivisasConocidas.Euro;
}

public interface IConsultaTrazaVentas
{
    /// <summary>
    /// De dónde viene un documento y en qué ha acabado, él incluido, por su orden. No se sale de su historia: de un albarán con lo de dos pedidos se dan los dos,
    /// pero no los demás albaranes de cada uno. Vacío si el documento no existe.
    /// </summary>
    Task<IReadOnlyList<DocumentoDeTraza>> DeAsync(Guid empresaId, DocumentoVenta tipo, Guid id, CancellationToken ct = default);
}

/// <summary>La historia de una venta, desde cualquiera de sus documentos.</summary>
public sealed class ObtenerTrazaVenta
{
    private readonly IConsultaTrazaVentas _traza;

    public ObtenerTrazaVenta(IConsultaTrazaVentas traza) => _traza = traza;

    public async Task<Resultado<IReadOnlyList<DocumentoDeTraza>>> EjecutarAsync(Guid empresaId, DocumentoVenta tipo, Guid id, CancellationToken ct = default) =>
        await _traza.DeAsync(empresaId, tipo, id, ct).ConfigureAwait(false) is { Count: > 0 } documentos
            ? Resultado.Ok(documentos)
            : Resultado.Fallo<IReadOnlyList<DocumentoDeTraza>>(Error.NoEncontrado("traza.sin_documento", "Ese documento no existe."));
}
