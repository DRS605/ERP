namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>
/// Caso de uso: sugiere los artículos que un cliente suele comprar, aprendidos del histórico de
/// facturas emitidas. Pensado para proponer líneas (con su último precio de venta) al emitir una
/// factura o un presupuesto a ese cliente.
/// </summary>
public sealed class SugerirArticulosDeCliente
{
    private readonly IConsultaSugerenciasVenta _consulta;

    public SugerirArticulosDeCliente(IConsultaSugerenciasVenta consulta) => _consulta = consulta;

    public Task<IReadOnlyList<SugerenciaVentaDto>> EjecutarAsync(Guid empresaId, Guid clienteId, int limite, CancellationToken ct = default) =>
        _consulta.ArticulosFrecuentesDeClienteAsync(empresaId, clienteId, Math.Clamp(limite, 1, 50), ct);
}
