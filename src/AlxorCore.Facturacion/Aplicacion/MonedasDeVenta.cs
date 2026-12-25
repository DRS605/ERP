using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>
/// En qué moneda va un documento de venta y a qué cambio (véase <see cref="MonedasDeDocumento"/>). Si no se dice, en la de los documentos de los que sale o, si no
/// sale de ninguno, en la del cliente al que se factura.
/// </summary>
public sealed class MonedasDeVenta
{
    private readonly MonedasDeDocumento _monedas;

    public MonedasDeVenta(IConversorDivisa conversor, IAvisosPeticion avisos) => _monedas = new MonedasDeDocumento(conversor, avisos);

    /// <param name="pagador">Aquel al que se factura. Null si ya no existe.</param>
    /// <param name="fecha">El día del documento o, en una factura, el de la operación: es el cambio que hay que aplicar (art. 79.Once LIVA).</param>
    /// <param name="actual">La que tiene el documento que se cambia y de qué día es. Null si es nuevo.</param>
    /// <param name="vienen">Los documentos de los que sale: sus precios ya están en su moneda, y el que sale va en la misma.</param>
    internal Task<Resultado<MonedaDocumento>> ResolverAsync(DocumentoConCabecera documento, Guid empresaId, MonedaPedida pedida, ClienteDto? pagador, DateOnly fecha,
        (MonedaDocumento Moneda, DateOnly Fecha)? actual, IReadOnlyCollection<IDocumentoConMoneda> vienen, CancellationToken ct) =>
        _monedas.ResolverAsync(new DocumentoEnMoneda(documento.Codigo, documento.Uno), empresaId, pedida, pagador?.Divisa, fecha, actual, vienen, ct);

    /// <inheritdoc cref="MonedasDeDocumento.ParaCalcularAsync"/>
    public Task<Resultado<MonedaDocumento>> ParaCalcularAsync(Guid empresaId, string? divisa, decimal? porEuro, DateOnly fecha, CancellationToken ct = default) =>
        _monedas.ParaCalcularAsync(empresaId, divisa, porEuro, fecha, ct);
}
